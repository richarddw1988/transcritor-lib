using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Transcritor.Arquivo;
using Transcritor.Arquivo.Midia;
using Transcritor.Arquivo.Separacao;
using Transcritor.Core;
using Transcritor.Core.Contratos;
using Transcritor.Core.Erros;
using Transcritor.Core.Modelos;

namespace Transcritor.Dublagem;

/// <summary>
/// Dubla uma mídia a partir do JSON da lib (ver docs/dublagem.md): revisa a tradução, gera a voz natural de cada
/// fala, reescreve mais curta (pelo modelo) a que não cabe, encaixa no tempo (<see cref="EncaixeTempo"/>), tira a voz
/// original do fundo (Demucs) e grava a mídia com a faixa dublada. Uma etapa por vez na GPU: cada serviço sai dela
/// antes do próximo entrar.
/// </summary>
internal sealed partial class Dublador(
    IVozDublagem voz,
    IConversorMidia conversor,
    FfmpegDublagem ffmpeg,
    IOptions<OpcoesDublagem> opcoes,
    IOptions<OpcoesArquivo> opcoesArquivo,
    ITradutor? tradutor = null,
    IAdaptadorDublagem? adaptador = null,
    ISeparadorFundo? separador = null,
    IImpressaoVoz? impressao = null,
    IConversorTimbre? conversorTimbre = null,
    IEstimadorAcustica? estimadorAcustica = null,
    IDetectorRisada? detectorRisada = null,
    IAnalisadorIntencao? intencao = null,
    IMotorTranscricao? transcricao = null) : IDublador
{
    /// <summary>
    /// O detector de risada: o dado ou, sem ele, o embutido na lib quando já passou na meta (limiar abaixo de 1 em
    /// risada.bin; o exportado com limiar 1 fica só preparado, sem achar risada nenhuma).
    /// </summary>
    private IDetectorRisada? Detector => detectorRisada ?? (DetectorRisada.Padrao.Limiar < 1 ? DetectorRisada.Padrao : null);

    /// <summary>Taxa da voz gerada (OmniVoice: 24 kHz).</summary>
    internal const int TaxaVoz = 24000;

    /// <summary>Taxa do áudio original lido para achar a boca e medir a intensidade (PCM cru, ~350 MB em 6 h).</summary>
    internal const int TaxaOriginal = 8000;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly OpcoesDublagem _opcoes = opcoes.Value;

    public async Task<ResultadoDublagem> DublarAsync(
        PedidoDublagem pedido, IProgress<ProgressoProcessamento>? progresso, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var falado = Idiomas.Normalizar(pedido.Transcricao.Arquivo.Idioma);
        var destino = Idiomas.Normalizar(pedido.Destino);
        if (falado == destino)
        {
            throw new TranscritorException($"A mídia já está em '{destino}': a dublagem é para o outro idioma.");
        }

        var info = await conversor.ObterInfoAsync(pedido.Midia, cancellationToken).ConfigureAwait(false);
        var faixa = Faixa(info, falado);
        var saida = pedido.Saida ?? NomeSaida(pedido.Midia, destino);
        var pasta = Path.Combine(Path.GetTempPath(), "transcritor-dublagem-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        try
        {
            // Pergunta que o Whisper deixou com ponto e a legenda marca com "?" vira pergunta antes de traduzir.
            var transcricao = pedido.Transcricao with
            {
                Frases = await PerguntasPelaLegendaAsync(pedido.Midia, info, falado, pedido.Transcricao.Frases, pasta, cancellationToken).ConfigureAwait(false),
            };
            transcricao = transcricao with
            {
                Frases = await NomesPelaLegendaAsync(pedido.Midia, info, falado, destino, transcricao.Frases, pasta, cancellationToken).ConfigureAwait(false),
            };
            var pcm = Path.Combine(pasta, "original.pcm");
            await ffmpeg.ExtrairPcmAsync(pedido.Midia, faixa, TaxaOriginal, Central(info, faixa), pcm, cancellationToken).ConfigureAwait(false);
            BocaOriginal boca;
            await using (var arquivoPcm = File.OpenRead(pcm))
            {
                boca = BocaOriginal.DePcm(arquivoPcm, TaxaOriginal);
            }

            transcricao = transcricao with { Frases = NoSomDelas(transcricao.Frases, boca) };
            var frases = await TraduzirFaltantesAsync(transcricao, destino, progresso, cancellationToken).ConfigureAwait(false);
            var pelaLegenda = await TraducaoDaLegendaAsync(pedido.Midia, info, destino, frases, pasta, cancellationToken).ConfigureAwait(false);
            (frases, var daLegenda, var trocas, var juntas) = pelaLegenda;
            var unidades = await RevisarAsync(frases, falado, destino, cancellationToken, daLegenda, trocas, juntas).ConfigureAwait(false);
            await DescarregarAsync(tradutor, cancellationToken).ConfigureAwait(false);

            // Canto (legenda com ♪) fica na voz original, como na dublagem profissional; só com o fundo separado, que é
            // o que deixa o som original fora das falas dubladas.
            var cantadas = _opcoes.ManterCanto && _opcoes.ManterSomSemFala && ManterFundo(info, faixa)
                ? await CantadasAsync(pedido.Midia, info, falado, frases, pasta, cancellationToken).ConfigureAwait(false)
                : [];
            if (_opcoes.ManterMurmurio && _opcoes.ManterSomSemFala && ManterFundo(info, faixa))
            {
                // O murmúrio sem palavra fica com o som do ator, como o canto (ManterMurmurio).
                cantadas.UnionWith(Enumerable.Range(0, frases.Count).Where(i => RevisaoTraducao.SoMurmurio(frases[i].Texto)));
            }

            unidades.RemoveAll(u => u.Frases.Count > 0 && u.Frases.All(cantadas.Contains));
            for (var i = 0; i < unidades.Count && destino == Idiomas.Portugues; i++)
            {
                var u = unidades[i];
                unidades[i] = u with { Texto = RevisaoTraducao.PeloOriginal(u.Original, u.DaLegenda ? u.Texto : RevisaoTraducao.Hesitacao(u.Original, u.Texto)) };
            }

            await IntencoesAsync(unidades, falado, cancellationToken).ConfigureAwait(false);
            var naturais = new List<NaturalAjuste>();
            await ColoquialAsync(unidades, falado, destino, progresso, cancellationToken, naturais).ConfigureAwait(false);
            await NaturalizarAsync(unidades, falado, destino, naturais, cancellationToken).ConfigureAwait(false);
            for (var i = 1; i < unidades.Count && destino == Idiomas.Portugues; i++)
            {
                var (antes, u) = (unidades[i - 1], unidades[i]);
                if (u.DaLegenda)
                {
                    continue;
                }

                unidades[i] = u with { Texto = RevisaoTraducao.RespostaCurta(antes.Original, u.Original, u.Texto) };

                // A palavra repetida que o modelo do jeito falado traduziu de novo sozinha ("Come! comer.", Derry 8:43) volta a ser a mesma.
                if (u.Inicio - antes.Fim < TraducaoLegenda.PausaPalavraRepetida
                    && RevisaoTraducao.PalavraRepetida(antes.Original, antes.Texto, u.Original, unidades[i].Texto) is { } igual)
                {
                    unidades[i] = unidades[i] with { Texto = igual };
                }
            }

            unidades = await DividirLongasAsync(unidades, falado, destino, progresso, cancellationToken, boca).ConfigureAwait(false);
            await DescarregarAsync(adaptador, cancellationToken).ConfigureAwait(false);
            if (!_opcoes.AjustarPelaVoz)
            {
                AjustarInicioPelaPalavra(unidades);
            }

            if (_opcoes.AjustarPelaVoz || _opcoes.AjustarFimPelaVoz)
            {
                AjustarPelaVoz(unidades, boca, _opcoes.AjustarPelaVoz, _opcoes.AjustarFimPelaVoz, _opcoes.AtrasoComeco);
            }

            var faladas = frases.Where((_, i) => !cantadas.Contains(i)).ToList();
            var palavras = faladas.SelectMany(f => f.Palavras).Select(p => (p.Inicio, p.Fim)).ToList();
            var falasFundo = faladas.Select(f => (f.Inicio, f.Fim)).Concat(unidades.Select(u => (u.Inicio, u.Fim)))
                .Concat(await ComecosPelaLegendaAsync(pedido.Midia, info, falado, faladas, pasta, cancellationToken).ConfigureAwait(false)).ToList();
            var cenas = _opcoes.VolumePorCena ? Cenas([.. unidades.Select(u => (u.Inicio, u.Fim))]) : [];
            // Risada do ator fora das falas: com a emoção ligada, sai do fundo e volta gerada na voz dublada (RisadasAsync).
            var procurarRisadas = _opcoes.Emocao && _opcoes.ManterSomSemFala && Detector is not null;
            var (partesFundo, espectroVoz, nivelVozOriginal, niveisCenas, medidasFalas, risadasOriginais) = ManterFundo(info, faixa)
                ? await SepararFundoAsync(
                    pedido.Midia, faixa, info.Duracao, palavras, falasFundo, pasta, progresso, cancellationToken, cenas,
                    _opcoes.TimbrePorPersonagem || _opcoes.VolumePorPersonagem || procurarRisadas || MedirSussurro ? [.. unidades.Select(u => (u.Inicio, u.Fim))] : null,
                    procurarRisadas ? [.. cantadas.Select(i => (frases[i].Inicio, frases[i].Fim))] : null).ConfigureAwait(false)
                : ([], null, null, null, null, []);

            var modo = ModoEfetivo(info, faixa);
            var falantes = modo == ModoVoz.PorFalante && pedido.ReferenciaVoz is null
                ? await FalantesAsync(pedido.Midia, info, faixa, falado, unidades, pasta, progresso, cancellationToken, SemCanto(pedido.MesmosPersonagens, cantadas.Select(i => (frases[i].Inicio, frases[i].Fim)).ToList())).ConfigureAwait(false)
                : null;
            if (_opcoes.Emocao && adaptador is not null)
            {
                await DescarregarAsync(voz, cancellationToken).ConfigureAwait(false);
                await EmocoesAsync(unidades, pcm, medidasFalas, falantes?.Rotulos, cancellationToken).ConfigureAwait(false);
                await DescarregarAsync(adaptador, cancellationToken).ConfigureAwait(false);
            }

            var referencias = falantes is not null
                ? await ReferenciasPorFalanteAsync(falantes.Value.Lista, falantes.Value.Rotulos, destino, cancellationToken).ConfigureAwait(false)
                : await ReferenciasAsync(pedido, unidades, faixa, destino, modo, pasta, cancellationToken).ConfigureAwait(false);
            ConcordarGeneros(unidades, falantes);
            AplicarCorrecoes(unidades, pedido.Correcoes);
            if (_opcoes.CurvaAtor)
            {
                await CurvasAtorAsync(pcm, unidades, frases, falantes?.Rotulos, _opcoes.QualidadeAtor, _opcoes.NivelAtor, cancellationToken).ConfigureAwait(false);
            }

            var vozes = new byte[unidades.Count][];
            await GerarNaturaisAsync(unidades, referencias, vozes, destino, progresso, 0, cancellationToken).ConfigureAwait(false);

            var encurtar = Encurtaveis(unidades, vozes, info.Duracao);
            var adaptacoes = new SortedDictionary<int, AdaptacaoAjuste>();
            // A fala encurtada pelas sílabas por segundo pode durar menos que a boca: não é alongada ao mesmo tempo.
            var alongar = Alongaveis(unidades, vozes, info.Duracao, adaptacoes, [.. encurtar]);
            if (encurtar.Count + alongar.Count > 0)
            {
                await DescarregarAsync(voz, cancellationToken).ConfigureAwait(false);
                await EncurtarAsync(unidades, encurtar, falado, destino, progresso, cancellationToken, adaptacoes).ConfigureAwait(false);
                await AlongarAsync(unidades, alongar, falado, destino, progresso, cancellationToken, adaptacoes).ConfigureAwait(false);
                await DescarregarAsync(adaptador, cancellationToken).ConfigureAwait(false);
                ConcordarGeneros(unidades, falantes);
                var adaptadas = encurtar.Concat(alongar).Order().ToList();
                var completas = adaptadas.ToDictionary(i => i, i => vozes[i]);
                await GerarNaturaisAsync(unidades, referencias, vozes, destino, progresso, 1, cancellationToken, adaptadas).ConfigureAwait(false);

                // Fica a versão cuja duração chega mais perto do tempo da boca: a curta às vezes sai curta demais, e a
                // longa, longa demais.
                foreach (var i in adaptadas)
                {
                    // A curta é comparada no tempo que a completa pode usar sem ser encurtada; a alongada, no da boca.
                    var curtaNaBoca = unidades[i].Encurtada && Curta(unidades[i]);
                    var tempo = unidades[i].Encurtada && !curtaNaBoca ? TempoSemEncurtar(unidades, i, info.Duracao) : Boca(unidades, i, info.Duracao);
                    // A completa que caberia acelerando, mas sairia atropelada (sílabas por segundo), conta como passando do limite.
                    var razaoCompleta = VozGerada.DuracaoAudivel(completas[i]) / tempo;
                    if (unidades[i].Encurtada)
                    {
                        var limite = curtaNaBoca ? _opcoes.AceleracaoMaxima : _opcoes.AceleracaoLimite;
                        razaoCompleta = Math.Max(razaoCompleta, limite * ExcessoDeSilabas(
                            unidades[i].Completa ?? unidades[i].Texto, VozGerada.DuracaoAudivel(completas[i]), tempo, _opcoes.SilabasPorSegundoMaximas,
                            _opcoes.DesaceleracaoMaxima));
                    }

                    var usar = UsarCurta(razaoCompleta, VozGerada.DuracaoAudivel(vozes[i]) / tempo, _opcoes,
                        curtaNaBoca ? _opcoes.AceleracaoMaxima : null);
                    if (adaptacoes.TryGetValue(i, out var registroCurta) && unidades[i].Encurtada)
                    {
                        adaptacoes[i] = registroCurta with
                        {
                            RazaoAlongada = Math.Round(VozGerada.DuracaoAudivel(vozes[i]) / tempo, 3),
                            Decisao = usar ? "encurtada" : "voltou à completa (a curta não chegou mais perto do tempo)",
                        };
                    }

                    if (adaptacoes.TryGetValue(i, out var registro) && unidades[i].Alongada)
                    {
                        adaptacoes[i] = registro with
                        {
                            RazaoAlongada = Math.Round(VozGerada.DuracaoAudivel(vozes[i]) / tempo, 3),
                            Decisao = usar ? "alongada" : "voltou à completa (a alongada muda mais o ritmo)",
                        };
                    }

                    if (!usar)
                    {
                        vozes[i] = completas[i];
                        unidades[i] = unidades[i] with { Texto = unidades[i].Completa ?? unidades[i].Texto, Encurtada = false, Alongada = false };
                    }
                }
            }

            await OuvirCurtasAsync(unidades, referencias, vozes, destino, pasta, cancellationToken).ConfigureAwait(false);
            var risadas = await RisadasAsync(risadasOriginais, unidades, referencias, falantes?.Rotulos, medidasFalas, vozes, destino, cancellationToken)
                .ConfigureAwait(false);
            var proximaRisada = 0;
            for (var i = 0; i + 1 < unidades.Count; i++)
            {
                if (unidades[i + 1].Inicio - unidades[i].Fim < TraducaoLegenda.PausaColada)
                {
                    vozes[i] = VozGerada.EncurtarChiadoFinal(vozes[i]);
                }
            }

            EncaixarNaBoca(unidades, vozes, boca);
            IReadOnlyList<Encaixe> Encaixar() => EncaixeTempo.Calcular(
                unidades.Select((u, i) => new ItemEncaixe(u.Inicio, u.Fim, VozGerada.DuracaoAudivel(vozes[i]))
                {
                    Falante = falantes?.Rotulos[i],
                    Silabas = CriterioAvaliacao.Silabas(u.Texto),
                }).ToList(), info.Duracao, _opcoes);
            var encaixes = Encaixar();
            if (destino == Idiomas.Portugues && falantes is { } quem
                && await InterromperAsync(unidades, vozes, encaixes, quem.Rotulos, referencias, destino, cancellationToken).ConfigureAwait(false))
            {
                encaixes = Encaixar();
            }

            progresso?.Report(new(EtapaProcessamento.MontandoTrilha, 0));
            double?[]? niveis = null;
            if (_opcoes.SeguirIntensidade)
            {
                niveis = await NiveisOriginaisAsync(pcm, unidades, cancellationToken).ConfigureAwait(false);
                if (Central(info, faixa))
                {
                    // Fala fora do canal central (a TV da cena, alguém fora de quadro) quase não aparece nele, e a voz
                    // dublada dela saía 10 a 12 dB mais baixa: vale também o nível na faixa inteira misturada.
                    var mistura = Path.Combine(pasta, "mistura.pcm");
                    await ffmpeg.ExtrairPcmAsync(pedido.Midia, faixa, TaxaOriginal, false, mistura, cancellationToken).ConfigureAwait(false);
                    niveis = NivelComMistura(niveis, await NiveisOriginaisAsync(mistura, unidades, cancellationToken).ConfigureAwait(false));
                }
            }

            var medianaOriginal = niveis is null ? 0 : VozGerada.Mediana(niveis);
            var medianaDublada = VozGerada.Mediana(vozes.Select(VozGerada.Nivel));
            var deslocamentos = _opcoes.SeguirTom
                ? await DeslocamentosTomAsync(pcm, unidades, vozes, falantes?.Rotulos, cancellationToken).ConfigureAwait(false)
                : new double?[unidades.Count];
            var mudarTom = _opcoes.SeguirTom;
            // Quem fala por telefone ou computador: o estimador de acústica mede o aparelho na mistura original de cada fala.
            var aparelhos = falantes is { } comRotulosAparelho && estimadorAcustica is not null
                ? await AparelhosAsync(pedido.Midia, faixa, Central(info, faixa), unidades, comRotulosAparelho.Rotulos, pasta, cancellationToken)
                    .ConfigureAwait(false)
                : new Dictionary<int, (double Baixo, double Alto)>();
            var ganhosTimbre = _opcoes.TimbrePorPersonagem && medidasFalas is not null && falantes is { } comRotulos
                ? TimbresPorPersonagem(medidasFalas.Espectros, vozes, unidades, comRotulos.Rotulos)
                : new Dictionary<int, double[]>();
            foreach (var r in aparelhos.Keys)
            {
                // O filtro do aparelho já faz o som do personagem: a equalização dele somaria duas vezes.
                ganhosTimbre.Remove(r);
            }

            var timbres = ganhosTimbre.ToDictionary(p => p.Key, p => Timbre.Filtro(p.Value));
            var volumes = _opcoes.VolumePorPersonagem && medidasFalas is not null && falantes is { } comRotulosVolume
                ? VolumesPorPersonagem(
                    medidasFalas.Niveis, [.. vozes.Select(v => VozGerada.Nivel(v))], [.. unidades.Select(u => u.Fim - u.Inicio)], comRotulosVolume.Rotulos)
                : new Dictionary<int, double>();
            var trilha = Path.Combine(pasta, "voz.wav");
            var falas = new List<FalaDublada>(unidades.Count);
            using (var t = new TrilhaVoz(trilha, TaxaVoz))
            {
                for (var i = 0; i < unidades.Count; i++)
                {
                    var u = unidades[i];
                    var e = encaixes[i];
                    for (; proximaRisada < risadas.Count && risadas[proximaRisada].Inicio < e.Inicio; proximaRisada++)
                    {
                        var r = risadas[proximaRisada];
                        t.Acrescentar(r.Wav, r.Inicio, TrilhaVoz.Duracao(r.Wav) + TrilhaVoz.Fade);
                    }

                    var wav = vozes[i];
                    if (e.Aceleracao > EncaixeTempo.Tolerancia || e.Aceleracao < 1 / EncaixeTempo.Tolerancia || e.Cortada)
                    {
                        wav = await ffmpeg.MudarRitmoAsync(wav, e.Aceleracao, pasta, cancellationToken).ConfigureAwait(false);
                    }

                    var tom = 0.0;
                    if (mudarTom && deslocamentos[i] is { } d && d != 0)
                    {
                        try
                        {
                            wav = await ffmpeg.MudarTomAsync(wav, d, pasta, cancellationToken).ConfigureAwait(false);
                            tom = d;
                        }
                        catch (TranscritorException)
                        {
                            // ffmpeg sem o filtro rubberband: segue sem mexer no tom.
                            mudarTom = false;
                        }
                    }

                    if (falantes is { } fa && aparelhos.TryGetValue(fa.Rotulos[i], out var cortes) && FiltroAparelho(cortes.Baixo, cortes.Alto) is { } filtroAparelho)
                    {
                        wav = await ffmpeg.FiltrarAsync(wav, filtroAparelho, pasta, cancellationToken).ConfigureAwait(false);
                    }
                    else if (falantes is { } fr && timbres.TryGetValue(fr.Rotulos[i], out var filtroPersonagem))
                    {
                        wav = await ffmpeg.FiltrarAsync(wav, filtroPersonagem, pasta, cancellationToken).ConfigureAwait(false);
                    }

                    var ganho = niveis is null
                        ? 0
                        : VozGerada.GanhoIntensidade(
                            niveis[i], medianaOriginal, VozGerada.Nivel(wav), medianaDublada, _opcoes.VariacaoIntensidade, _opcoes.ProporcaoIntensidade);
                    if (falantes is { } fv && volumes.TryGetValue(fv.Rotulos[i], out var ganhoPersonagem))
                    {
                        ganho += ganhoPersonagem;
                    }
                    // O encaixe é da parte que se ouve: a voz entra antes pelo ataque e a cauda fica depois do fim (as
                    // pontas quase mudas podem se misturar com as das falas vizinhas).
                    var (ataque, cauda) = VozGerada.Bordas(wav);
                    t.Acrescentar(
                        VozGerada.Ganho(wav, ganho), Math.Max(0, e.Inicio - ataque), e.Duracao + ataque + (e.Cortada ? 0 : cauda));
                    falas.Add(new FalaDublada(
                        u.Frases, u.Original, u.Texto, Math.Round(e.Inicio, 3), Math.Round(e.Inicio + e.Duracao, 3),
                        Math.Round(e.Aceleracao, 3), Math.Round(e.Inicio - u.Inicio, 3), u.Encurtada, e.Cortada, u.Revisao)
                    {
                        Parte = u.Parte,
                        Falante = falantes?.Rotulos[i],
                        Ganho = Math.Round(ganho, 1),
                        Alongada = u.Alongada,
                        Tom = tom,
                        Voz = falantes is { } fl ? fl.Lista[fl.Rotulos[i]].Atributos : null,
                        Emocao = u.Emocao,
                        Intencao = u.Intencao?.Tipo,
                        ChanceNaoLiteral = u.Intencao?.ChanceNaoLiteral,
                        DaLegenda = u.DaLegenda && !u.Encurtada && !u.Alongada,
                    });
                    progresso?.Report(new(EtapaProcessamento.GerandoVoz, Math.Round((i + 1) * 100.0 / unidades.Count, 1)));
                }

                for (; proximaRisada < risadas.Count; proximaRisada++)
                {
                    var r = risadas[proximaRisada];
                    t.Acrescentar(r.Wav, r.Inicio, TrilhaVoz.Duracao(r.Wav) + TrilhaVoz.Fade);
                }

                t.Fechar(info.Duracao);
            }

            var porCima = falantes is { } deQuem && _opcoes.FalasPorCima
                ? await PorCimaAsync(pelaLegenda.PorCima, unidades, vozes, deQuem.Rotulos, volumes, referencias, destino, pasta, cancellationToken).ConfigureAwait(false)
                : [];
            await DescarregarAsync(voz, cancellationToken).ConfigureAwait(false);
            progresso?.Report(new(EtapaProcessamento.MontandoTrilha, 50));
            var ajustesCenas = new List<AjusteCena>();
            if (niveisCenas is not null && cenas.Count > 1)
            {
                var bytesTrilha = await File.ReadAllBytesAsync(trilha, cancellationToken).ConfigureAwait(false);
                var (amostrasCena, taxaCena) = VozGerada.Amostras(bytesTrilha);
                var dubladas = cenas.Select(c =>
                {
                    var q = new List<double>();
                    VozGerada.QuadrosNosTrechos(amostrasCena, taxaCena, 0, falas.Where(f => f.Inicio < c.Fim && f.Fim > c.Inicio).Select(f => (f.Inicio, f.Fim)), q);
                    return VozGerada.NivelDosQuadros(q);
                }).ToArray();
                var ganhos = GanhosPorCena(niveisCenas, dubladas, VariacaoCenaMaxima);
                ajustesCenas.AddRange(cenas.Select((c, k) => new AjusteCena(Math.Round(c.Inicio, 2), Math.Round(c.Fim, 2), ganhos[k])));
                var trechos = cenas.Select((c, k) => (c.Inicio - BordaCena, c.Fim + BordaCena, ganhos[k])).Where(t => Math.Abs(t.Item3) >= 0.1).ToList();
                if (trechos.Count > 0)
                {
                    await File.WriteAllBytesAsync(trilha, VozGerada.GanhoNosTrechos(bytesTrilha, trechos), cancellationToken).ConfigureAwait(false);
                }
            }

            var filtroVoz = _opcoes.IgualarTimbre && Central(info, faixa)
                ? await FiltroTimbreAsync(pcm, espectroVoz, trilha, unidades, falas, cancellationToken).ConfigureAwait(false)
                : null;
            double? volumeVoz = null;
            if (nivelVozOriginal is not null && partesFundo.Count > 0)
            {
                // O filtro de timbre conserva a energia: o nível medido na trilha vale depois dele.
                var (amostrasTrilha, taxaTrilha) = VozGerada.Amostras(await File.ReadAllBytesAsync(trilha, cancellationToken).ConfigureAwait(false));
                var quadros = new List<double>();
                VozGerada.QuadrosNosTrechos(amostrasTrilha, taxaTrilha, 0, falas.Select(f => (f.Inicio, f.Fim)), quadros);
                volumeVoz = VozGerada.GanhoVolumeVoz(nivelVozOriginal, VozGerada.NivelDosQuadros(quadros), _opcoes.VolumeVozAcimaDaOriginal);
            }

            string? soVoz = null;
            if (pedido.GuardarVoz)
            {
                // A trilha antes do filtro de timbre e da sala: a avaliação mede a voz como o modelo gerou e o encaixe deixou. E
                // antes das falas por cima: com duas vozes juntas, ela acusaria a fala que está certa.
                soVoz = saida + ".voz.wav";
                File.Copy(trilha, soVoz, overwrite: true);
            }

            if (porCima.Count > 0)
            {
                var (amostrasVoz, taxaVoz) = VozGerada.Amostras(await File.ReadAllBytesAsync(trilha, cancellationToken).ConfigureAwait(false));
                foreach (var p in porCima)
                {
                    VozGerada.Somar(amostrasVoz, VozGerada.Amostras(p.Wav).Amostras, (int)(p.Ajuste.Inicio * taxaVoz));
                }

                await File.WriteAllBytesAsync(trilha, VozGerada.Escrever(amostrasVoz, taxaVoz), cancellationToken).ConfigureAwait(false);
            }

            string? sala = null;
            if (_opcoes.SalaNaVoz && partesFundo.Count > 0)
            {
                sala = Path.Combine(pasta, "sala.wav");
                await File.WriteAllBytesAsync(sala, Sala.Resposta(TaxaVoz, _opcoes.ReverberacaoSala, _opcoes.NivelSala, _opcoes.CorteCaudaSala, _opcoes.ReflexoesSala), cancellationToken).ConfigureAwait(false);
            }

            await ffmpeg.MixarAsync(
                pedido.Midia, faixa, partesFundo, _opcoes.VolumeOriginal, trilha, destino, saida, cancellationToken, _opcoes.AbaixarFundoNaFala,
                filtroVoz, volumeVoz, sala).ConfigureAwait(false);
            var relatorio = saida + ".dublagem.json";
            await File.WriteAllTextAsync(relatorio, JsonSerializer.Serialize(falas, Json), cancellationToken).ConfigureAwait(false);
            if (ganhosTimbre.Count + volumes.Count + aparelhos.Count + ajustesCenas.Count + risadas.Count + adaptacoes.Count + porCima.Count > 0)
            {
                // Para conferir na escuta e na medida o que cada personagem e cada cena recebeu.
                var personagens = ganhosTimbre.Keys.Union(volumes.Keys).Union(aparelhos.Keys).Order().ToDictionary(
                    r => r.ToString(CultureInfo.InvariantCulture),
                    r => new AjustePersonagem(ganhosTimbre.GetValueOrDefault(r), volumes.TryGetValue(r, out var v) ? v : null)
                    {
                        Aparelho = aparelhos.TryGetValue(r, out var c) ? new AparelhoPersonagem(Math.Round(c.Baixo), Math.Round(c.Alto)) : null,
                    });
                await File.WriteAllTextAsync(
                    saida + ".ajustes.json",
                    JsonSerializer.Serialize(
                        new Ajustes(personagens, ajustesCenas)
                        {
                            Risadas = risadas.Count > 0 ? [.. risadas.Select(r => r.Ajuste)] : null,
                            PorCima = porCima.Count > 0 ? [.. porCima.Select(p => p.Ajuste)] : null,
                            Adaptacoes = adaptacoes.Count > 0 ? [.. adaptacoes.Values] : null,
                            Naturais = naturais.Count > 0 ? [.. naturais.OrderBy(n => n.Inicio)] : null,
                        },
                        Json),
                    cancellationToken).ConfigureAwait(false);
            }
            progresso?.Report(new(EtapaProcessamento.Concluido, 100));
            return new ResultadoDublagem(saida, relatorio, falas) { Voz = soVoz };
        }
        finally
        {
            try
            {
                Directory.Delete(pasta, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>
    /// Aplica as correções do avaliador (<see cref="DubladorAvaliado"/>) às falas com a mesma 1ª frase e parte: emoção
    /// ("neutral" tira a etiqueta), semente nova e sem adaptar o tamanho. Correção de fala que não existe mais é ignorada.
    /// </summary>
    internal static void AplicarCorrecoes(List<Unidade> unidades, IReadOnlyList<CorrecaoFala>? correcoes)
    {
        if (correcoes is not { Count: > 0 })
        {
            return;
        }

        var porFala = correcoes.GroupBy(c => (c.Frase, c.Parte)).ToDictionary(g => g.Key, g => g.Last());
        for (var i = 0; i < unidades.Count; i++)
        {
            var u = unidades[i];
            if (u.Frases.Count == 0 || !porFala.TryGetValue((u.Frases[0], u.Parte), out var c))
            {
                continue;
            }

            unidades[i] = u with
            {
                Emocao = c.Emocao is null ? u.Emocao : c.Emocao == "neutral" ? null : c.Emocao,
                Semente = c.Semente ?? u.Semente,
                SemAdaptar = u.SemAdaptar || c.SemAdaptar,
            };
        }
    }

    /// <summary>
    /// Equalização que deixa a voz dublada com o timbre da original (<see cref="Timbre"/>): espectro da voz original
    /// (<paramref name="espectroVoz"/>, a mistura menos o fundo separado; sem ele, as falas no canal central a 8 kHz, que
    /// têm música e efeitos junto) contra o da trilha dublada. Nulo se faltar fala em uma das duas.
    /// </summary>
    private static async Task<string?> FiltroTimbreAsync(
        string pcmOriginal, double[]? espectroVoz, string trilha, IReadOnlyList<Unidade> unidades, IReadOnlyList<FalaDublada> falas,
        CancellationToken cancellationToken)
    {
        var (dublada, taxa) = VozGerada.Amostras(await File.ReadAllBytesAsync(trilha, cancellationToken).ConfigureAwait(false));
        var eOriginal = espectroVoz;
        if (eOriginal is null)
        {
            var bytes = await File.ReadAllBytesAsync(pcmOriginal, cancellationToken).ConfigureAwait(false);
            var original = new short[bytes.Length / 2];
            Buffer.BlockCopy(bytes, 0, original, 0, original.Length * 2);
            eOriginal = Timbre.Espectro(original, TaxaOriginal, unidades.Select(u => (u.Inicio, u.Fim)));
        }

        var eDublada = Timbre.Espectro(dublada, taxa, falas.Select(f => (f.Inicio, f.Fim)));
        return eOriginal is null || eDublada is null ? null : Timbre.Filtro(Timbre.Correcao(eOriginal, eDublada));
    }

    /// <summary>
    /// Deslocamento de tom de cada fala (<see cref="Entonacao.Deslocamentos"/>): tom da original no áudio da boca (canal
    /// central a 8 kHz; no Malcolm, correlação 0,89 com o da voz separada) e da voz gerada, por personagem.
    /// </summary>
    private async Task<double?[]> DeslocamentosTomAsync(
        string pcmOriginal, List<Unidade> unidades, byte[][] vozes, int[]? rotulos, CancellationToken cancellationToken)
    {
        var originais = await TonsOriginaisAsync(pcmOriginal, unidades, cancellationToken).ConfigureAwait(false);
        var dubladas = vozes.Select(v =>
        {
            var (amostras, taxa) = VozGerada.Amostras(v);
            return Entonacao.Tom(amostras, taxa);
        }).ToList();
        return Entonacao.Deslocamentos(
            originais, dubladas, rotulos ?? new int[unidades.Count], _opcoes.ProporcaoTom, _opcoes.DeslocamentoTomMaximo);
    }

    /// <summary>
    /// Etiqueta de emoção de cada fala (<see cref="EmocaoFalas"/>) pelo adaptador, com o volume e o tom da original no
    /// canal central em relação ao normal do personagem. O sussurro é medido na voz separada do fundo
    /// (<paramref name="separadas"/>) ou, sem ela, no canal central. Pedido que falhar deixa as falas dele sem etiqueta (neutras).
    /// </summary>
    private async Task EmocoesAsync(
        List<Unidade> unidades, string pcmOriginal, MedidasFalas? separadas, int[]? rotulos, CancellationToken cancellationToken)
    {
        var niveis = await NiveisOriginaisAsync(pcmOriginal, unidades, cancellationToken).ConfigureAwait(false);
        var tons = await TonsOriginaisAsync(pcmOriginal, unidades, cancellationToken).ConfigureAwait(false);
        var comTom = !MedirSussurro
            ? null
            : separadas?.ComTom ?? await MedirOriginaisAsync(pcmOriginal, unidades, Entonacao.FracaoComTom, cancellationToken).ConfigureAwait(false);
        var personagens = rotulos ?? new int[unidades.Count];
        var ar = comTom is null
            ? null
            : EmocaoFalas.AcimaDoNormal(
                separadas?.Ar ?? await MedirOriginaisAsync(pcmOriginal, unidades, Entonacao.Ar, cancellationToken).ConfigureAwait(false),
                personagens);
        var medidas = EmocaoFalas.Medidas(
            unidades.Select(u => u.Texto).ToList(), niveis, tons, unidades.Select(u => u.Fim - u.Inicio).ToList(), personagens);
        foreach (var (inicio, pedido) in EmocaoFalas.Pedidos(medidas))
        {
            var etiquetas = await adaptador!.EmocoesAsync(pedido, cancellationToken).ConfigureAwait(false);
            for (var k = 0; k < pedido.Falas.Count; k++)
            {
                var etiqueta = k < etiquetas?.Count ? etiquetas[k] : null;
                var sussurra = comTom is not null && EmocaoFalas.Sussurra(
                    comTom[inicio + k], ar![inicio + k], unidades[inicio + k].Fim - unidades[inicio + k].Inicio,
                    medidas[inicio + k].VolumeDb, separadas?.ComTom is not null);
                var emocao = _opcoes.EntregaDoAtor
                    ? EmocaoFalas.EntregaDoAtor(etiqueta, pedido.Falas[k], sussurra)
                    : EmocaoFalas.ConferirEntrega(etiqueta, pedido.Falas[k]);
                var sussurrada = _opcoes.SussurroDoAtor && sussurra;
                if (sussurrada)
                {
                    emocao = (emocao ?? new EmocaoFala("neutral", "normal")) with { Entrega = "whisper" };
                }

                unidades[inicio + k] = unidades[inicio + k] with { Emocao = EmocaoFalas.Etiqueta(emocao), Sussurrada = sussurrada };
            }
        }
    }

    /// <summary>Alguma opção pede saber que fala o ator sussurra.</summary>
    private bool MedirSussurro => _opcoes.Emocao && (_opcoes.EntregaDoAtor || _opcoes.SussurroDoAtor);

    /// <summary>
    /// Fração com tom e ar (<see cref="EmocaoFalas.Sussurra"/>) de um trecho da voz separada, na taxa do canal central, em
    /// que a regra foi calibrada. Nulos no trecho fora do áudio ou sem voz.
    /// </summary>
    internal static (double? ComTom, double? Ar) SussurroNoTrecho(short[] voz, int taxa, double inicio, double fim)
    {
        var de = Math.Clamp((int)(inicio * taxa), 0, voz.Length);
        var ate = Math.Clamp((int)(fim * taxa), de, voz.Length);
        var trecho = DetectorRisada.Reamostrar(voz.AsSpan(de, ate - de), taxa, TaxaOriginal);
        // Quase silêncio (pico abaixo de −60 dB): o separador não achou voz ali, e ruído de arredondamento não tem tom.
        if (trecho.All(v => Math.Abs(v) < 0.001f))
        {
            return (null, null);
        }

        var amostras = Array.ConvertAll(trecho, v => (short)Math.Clamp(v * 32767, short.MinValue, short.MaxValue));
        return (Entonacao.FracaoComTom(amostras, TaxaOriginal), Entonacao.Ar(amostras, TaxaOriginal));
    }

    /// <summary>Tom (<see cref="Entonacao.Tom"/>, até o grito agudo) de cada fala no PCM da original.</summary>
    private static Task<double?[]> TonsOriginaisAsync(string pcmOriginal, List<Unidade> unidades, CancellationToken cancellationToken) =>
        MedirOriginaisAsync(pcmOriginal, unidades, (amostras, taxa) => Entonacao.Tom(amostras, taxa, ateGrito: true), cancellationToken);

    private delegate double? MedidaVoz(ReadOnlySpan<short> amostras, int taxa);

    /// <summary>Uma medida da voz de cada fala no PCM da original; nula na fala fora do áudio.</summary>
    private static async Task<double?[]> MedirOriginaisAsync(
        string pcmOriginal, List<Unidade> unidades, MedidaVoz medir, CancellationToken cancellationToken)
    {
        var originais = new double?[unidades.Count];
        await using (var arquivo = File.OpenRead(pcmOriginal))
        {
            for (var i = 0; i < unidades.Count; i++)
            {
                var de = (long)(Math.Max(0, unidades[i].Inicio) * TaxaOriginal) * 2;
                var tamanho = (int)(Math.Max(0, unidades[i].Fim - unidades[i].Inicio) * TaxaOriginal) * 2;
                if (tamanho <= 0 || de >= arquivo.Length)
                {
                    continue;
                }

                var bytes = new byte[Math.Min(tamanho, arquivo.Length - de)];
                arquivo.Position = de;
                await arquivo.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
                var amostras = new short[bytes.Length / 2];
                Buffer.BlockCopy(bytes, 0, amostras, 0, amostras.Length * 2);
                originais[i] = medir(amostras, TaxaOriginal);
            }
        }

        return originais;
    }

    /// <summary>
    /// Fala cuja voz não preenche o tempo da boca nem no ritmo mais lento (<see cref="OpcoesDublagem.DesaceleracaoMaxima"/>)
    /// e cuja boca tem pausa no meio começa no trecho de boca que a voz cobre melhor (<see cref="InicioNaBoca"/>).
    /// </summary>
    private void EncaixarNaBoca(List<Unidade> unidades, byte[][] vozes, BocaOriginal boca)
    {
        for (var i = 0; i < unidades.Count; i++)
        {
            var u = unidades[i];
            var lenta = VozGerada.DuracaoAudivel(vozes[i]) / _opcoes.DesaceleracaoMaxima;
            if (lenta <= 0 || lenta >= u.Fim - u.Inicio)
            {
                continue;
            }

            // Aqui não se corta a fala, só se escolhe onde a voz começa: vale pausa colada na ponta (em 2:51 a fala começa
            // em 171,34 s, ajustada pela voz, e sobram só 0,23 s de "Do" antes da hesitação).
            var pausas = boca.Pausas(u.Inicio, u.Fim, PausaHesitacao, ladoMinimo: 0.1);

            // Primeiro, a pausa da boca na própria voz, se ela tem uma pausa no mesmo ponto da fala (1:29 do Malcolm:
            // "Mas, ei, | tudo em mim mudou."); a voz com a pausa tem de caber na boca sem passar de AceleracaoMaxima
            // (em 1:29, 1,41 s de voz e 0,48 s de pausa para 2,02 s de boca).
            // Só com pontuação no meio da tradução ("Mas, ei, tudo…"): sem ela a pausa da voz é só entre palavras, e a
            // da boca pode ser uma respiração (0:35 do Malcolm, "…dentro da mamãe e tirar esse bebê.").
            if (pausas.Count > 0 && TemPontuacaoNoMeio(u.Texto))
            {
                var maior = pausas.MaxBy(p => p.Fim - p.Inicio);
                var duracaoPausa = maior.Fim - maior.Inicio;
                var falaBoca = u.Fim - u.Inicio - duracaoPausa;
                if (VozGerada.DuracaoAudivel(vozes[i]) + duracaoPausa <= ((u.Fim - u.Inicio) * _opcoes.AceleracaoMaxima) + 1e-9
                    && VozGerada.ComPausa(vozes[i], falaBoca, maior.Inicio - u.Inicio, duracaoPausa) is { } comPausa)
                {
                    vozes[i] = comPausa;
                    continue;
                }
            }

            var inicio = InicioNaBoca(u.Inicio, u.Fim, pausas, lenta);
            if (inicio > u.Inicio)
            {
                unidades[i] = u with { Inicio = inicio };
            }
        }
    }

    /// <summary>Vírgula, ponto e vírgula, dois-pontos, reticências ou fim de frase antes do fim do texto.</summary>
    internal static bool TemPontuacaoNoMeio(string texto)
    {
        var t = texto.TrimEnd().TrimEnd('.', '!', '?', '…', '"', '\'', '”');
        return t.IndexOfAny([',', ';', ':', '…', '.', '!', '?']) >= 0;
    }

    /// <summary>Pausa mínima da boca (segundos) que conta como hesitação ao encaixar uma voz curta.</summary>
    internal const double PausaHesitacao = 0.3;

    /// <summary>Quanto de boca a mais (segundos) a voz precisa cobrir para mudar de lugar.</summary>
    internal const double GanhoEncaixe = 0.2;

    /// <summary>
    /// Começo da voz curta (<paramref name="duracao"/> segundos, já no ritmo mais lento) entre os começos dos trechos de
    /// boca aberta da fala: o que deixa mais boca aberta coberta pela voz, se cobrir ao menos <see cref="GanhoEncaixe"/>
    /// a mais que o começo da fala. Em 2:51 do Malcolm, "Do... them want to come?" tem "Do" (171,14–171,6 s), 0,7 s de
    /// hesitação e "them want to come?" (172,3–173,33 s); "Eles querem vir?" (1,17 s no mais lento) começava no "Do" e
    /// caía inteira na pausa, e a boca seguia falando sem voz: o usuário ouvia "ele fica mudo um tempo".
    /// </summary>
    internal static double InicioNaBoca(double inicio, double fim, IReadOnlyList<(double Inicio, double Fim)> pausas, double duracao)
    {
        if (pausas.Count == 0 || duracao >= fim - inicio)
        {
            return inicio;
        }

        var trechos = new List<(double Inicio, double Fim)>();
        var de = inicio;
        foreach (var (pi, pf) in pausas.OrderBy(p => p.Inicio))
        {
            trechos.Add((de, pi));
            de = pf;
        }

        trechos.Add((de, fim));
        double Coberta(double c) => trechos.Sum(t => Math.Max(0, Math.Min(c + duracao, t.Fim) - Math.Max(c, t.Inicio)));
        var melhor = trechos.Select(t => t.Inicio).Where(c => c < fim).MaxBy(Coberta);
        return Coberta(melhor) >= Coberta(inicio) + GanhoEncaixe ? melhor : inicio;
    }

    /// <summary>Pausa (segundos) a partir da qual começa outra cena ao passar a tradução para o jeito falado.</summary>
    internal const double PausaCena = 4;

    /// <summary>Mais falas que isto numa cena vão num pedido seguinte (o modelo se perde na contagem em listas longas).</summary>
    internal const int FalasPorCena = 12;

    /// <summary>
    /// Menor e maior razão de tamanho (caracteres) entre a fala no jeito falado e a tradução: tem de caber na boca. Com
    /// 0,55, "E alguém realmente pediu para ter mais disso." virou "E alguém pediu mais disso." (0,58), perdeu o
    /// "actually" e deixou a boca sem voz na metade da fala.
    /// </summary>
    internal const double FaladaMinima = 0.65;

    /// <inheritdoc cref="FaladaMinima"/>
    internal const double FaladaMaxima = 1.35;

    /// <summary>Cenas: falas seguidas, cortadas em pausa de <see cref="PausaCena"/> s ou mais e a cada <see cref="FalasPorCena"/>.</summary>
    internal static List<List<int>> Cenas(IReadOnlyList<Unidade> unidades)
    {
        var cenas = new List<List<int>>();
        for (var i = 0; i < unidades.Count; i++)
        {
            if (cenas.Count == 0 || cenas[^1].Count >= FalasPorCena || unidades[i].Inicio - unidades[cenas[^1][^1]].Fim >= PausaCena)
            {
                cenas.Add([]);
            }

            cenas[^1].Add(i);
        }

        return cenas;
    }

    /// <summary>Intenção que muda o pedido do jeito falado: ironia, sarcasmo, deboche ou provocação (acima do corte).</summary>
    internal static bool NaoLiteral(IntencaoTexto? intencao) =>
        intencao?.Tipo is { } t && t is not (IntencaoPragmatica.Literal or IntencaoPragmatica.Indeterminado);

    /// <summary>
    /// Lê a intenção de cada fala pelo texto original e a conversa em volta (<see cref="IAnalisadorIntencao"/>, ligada por
    /// <c>OpcoesTraducao.AnalisarIntencao</c>; o modelo foi treinado com falas em inglês) e tira o modelo da GPU antes do
    /// modelo do jeito falado entrar.
    /// </summary>
    private async Task IntencoesAsync(List<Unidade> unidades, string origem, CancellationToken cancellationToken)
    {
        if (intencao is not { Ativo: true } || origem != Idiomas.Ingles || unidades.Count == 0)
        {
            return;
        }

        try
        {
            for (var i = 0; i < unidades.Count; i++)
            {
                var r = await intencao.AnalisarAsync(PedidoDasUnidades(unidades, i, PedidoIntencao.ContextoPadraoSegundos), cancellationToken).ConfigureAwait(false);
                unidades[i] = unidades[i] with { Intencao = r };
            }
        }
        finally
        {
            await DescarregarAsync(intencao, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Pedido da intenção da fala <paramref name="i"/>: as falas que tocam a janela de contexto antes e depois dela.</summary>
    internal static PedidoIntencao PedidoDasUnidades(IReadOnlyList<Unidade> unidades, int i, double contexto)
    {
        var alvo = unidades[i];
        var conversa = new List<FalaConversa>();
        var posicao = 0;
        for (var k = 0; k < unidades.Count; k++)
        {
            var u = unidades[k];
            if (k != i && (u.Fim < alvo.Inicio - contexto || u.Inicio > alvo.Fim + contexto))
            {
                continue;
            }

            if (k == i)
            {
                posicao = conversa.Count;
            }

            conversa.Add(new FalaConversa(u.Inicio, u.Original));
        }

        return new PedidoIntencao(conversa, posicao);
    }

    /// <summary>
    /// Passa a tradução de cada cena para o jeito falado (<see cref="OpcoesDublagem.Coloquial"/>); cada fala só muda se
    /// passar em <see cref="AceitarFalada"/>.
    /// </summary>
    internal async Task ColoquialAsync(
        List<Unidade> unidades, string origem, string destino, IProgress<ProgressoProcessamento>? progresso, CancellationToken cancellationToken,
        List<NaturalAjuste>? naturais = null)
    {
        if (!_opcoes.Coloquial || adaptador is null || destino != Idiomas.Portugues)
        {
            return;
        }

        var cenas = Cenas(unidades);
        for (var c = 0; c < cenas.Count; c++)
        {
            var cena = cenas[c];
            if (cena.All(i => unidades[i].DaLegenda))
            {
                continue;
            }

            var originais = cena.Select(i => unidades[i].Original).ToList();
            var traducoes = cena.Select(i => unidades[i].Texto).ToList();
            var falas = await adaptador.FalarAsync(new PedidoFalado(originais, traducoes, origem, destino), cancellationToken).ConfigureAwait(false);
            string Final(int k, IReadOnlyList<string>? lista)
            {
                var u = unidades[cena[k]];
                var falada = lista is null ? u.Texto : AjustarFalada(u.Texto, RevisaoTraducao.ParaFala(lista[k]));
                return AceitarFalada(u.Original, u.Texto, falada) ? falada : u.Texto;
            }

            var finais = Enumerable.Range(0, cena.Count).Select(k => Final(k, falas)).ToList();

            // Cena com fala não literal: 2º pedido com a intenção, que só vale para essas falas (as literais ficam como no
            // 1º, que é o pedido de sempre) e só quando o juiz do sentido não recusar (medido: sem ele, 24 de 243 falas
            // perdiam o sentido).
            if (cena.Any(i => NaoLiteral(unidades[i].Intencao)))
            {
                var intencoes = cena.Select(i => NaoLiteral(unidades[i].Intencao) ? unidades[i].Intencao : null).ToList();
                var comIntencao = await adaptador.FalarAsync(
                    new PedidoFalado(originais, traducoes, origem, destino, intencoes), cancellationToken).ConfigureAwait(false);
                for (var k = 0; comIntencao is not null && k < cena.Count; k++)
                {
                    var nova = Final(k, comIntencao);
                    if (intencoes[k] is not null && nova != finais[k]
                        && await adaptador.ConferirSentidoAsync(new PedidoSentido(originais[k], nova, origem, destino), cancellationToken).ConfigureAwait(false) is not false)
                    {
                        finais[k] = nova;
                    }
                }
            }

            for (var k = 0; k < cena.Count; k++)
            {
                // O jeito falado às vezes quebra o que estava certo ("Mitig, o que eram aquelas coisas?" → "Mitig, que era
                // aquelas coisas?"): se a tradução ganha dele na comparação, ela volta. A fala com intenção fica.
                var u = unidades[cena[k]];
                if (u.DaLegenda)
                {
                    continue;
                }

                if (_opcoes.RevisarNaturalidade && finais[k] != u.Texto && !NaoLiteral(u.Intencao)
                    && await adaptador.PreferirAsync(new PedidoPreferir(u.Original, finais[k], u.Texto, destino), cancellationToken).ConfigureAwait(false)
                        < 1 - PreferenciaClara)
                {
                    naturais?.Add(new NaturalAjuste(Math.Round(u.Inicio, 3), finais[k], u.Texto, "voltou à tradução"));
                    finais[k] = u.Texto;
                }

                // O jeito falado às vezes desfaz o conserto.
                unidades[cena[k]] = u with { Texto = destino == Idiomas.Portugues ? RevisaoTraducao.EstarFalado(RevisaoTraducao.FalaEscrita(RevisaoTraducao.PeloOriginal(u.Original, finais[k]), u.Original)) : finais[k] };
            }

            progresso?.Report(new(EtapaProcessamento.AdaptandoTraducao, Math.Round((c + 1) * 100.0 / cenas.Count, 1)));
        }
    }

    /// <summary>Chance a partir da qual uma versão ganha da outra nas duas ordens da comparação (equivalentes dão 0,5).</summary>
    internal const double PreferenciaClara = 0.9;

    /// <summary>
    /// Reescreve a fala completa que não soa como um brasileiro falaria (<see cref="OpcoesDublagem.RevisarNaturalidade"/>):
    /// reescrita mínima, com as vizinhas à vista → regras (<see cref="AceitarNatural"/>) → ganha da atual na comparação →
    /// mesmo sentido. Sem nota para escolher as falas: a nota do modelo muda só com os espaços do pedido. Medido em 135 falas (docs/modelos.md): "Nós os dois, então." → "Nós dois, então.",
    /// "Então, que é que ele quer?" → "Então, o que ele quer?".
    /// </summary>
    internal async Task NaturalizarAsync(
        List<Unidade> unidades, string origem, string destino, List<NaturalAjuste> naturais, CancellationToken cancellationToken)
    {
        if (!_opcoes.RevisarNaturalidade || adaptador is null || destino != Idiomas.Portugues)
        {
            return;
        }

        for (var i = 0; i < unidades.Count; i++)
        {
            var u = unidades[i];
            if (u.DaLegenda || NaoLiteral(u.Intencao) || RevisaoTraducao.Palavras(u.Texto).Count < 2)
            {
                continue;
            }

            List<FalaVizinha> Vizinhas(int de, int ate) =>
                [.. Enumerable.Range(de, Math.Max(0, ate - de)).Select(k => new FalaVizinha(unidades[k].Original, unidades[k].Texto))];
            var pedido = new PedidoNatural(
                u.Original, u.Texto, destino, MaximoNatural(u.Original, u.Texto), Vizinhas(Math.Max(0, i - VizinhasCurta), i),
                Vizinhas(i + 1, Math.Min(unidades.Count, i + 1 + VizinhasCurta)));
            if (await adaptador.NaturalizarAsync(pedido, cancellationToken).ConfigureAwait(false) is not { } resposta)
            {
                continue;
            }

            var nova = AjustarFalada(u.Texto, RevisaoTraducao.ParaFala(resposta));
            if (nova == u.Texto.Trim())
            {
                continue;
            }

            var decisao = !AceitarNatural(u.Original, u.Texto, nova) ? "regras"
                : await adaptador.PreferirAsync(new PedidoPreferir(u.Original, nova, u.Texto, destino), cancellationToken).ConfigureAwait(false)
                    is not > PreferenciaClara ? "não ganhou da atual"
                : await adaptador.MesmoSentidoAsync(new PedidoConferirCurta(u.Original, u.Texto, nova, origem, destino), cancellationToken)
                    .ConfigureAwait(false) == false ? "sentido mudou"
                : (await IdeiasPerdidasAsync(adaptador, new PedidoConferirCurta(u.Original, u.Texto, nova, origem, destino), cancellationToken)
                    .ConfigureAwait(false)).Count > 0 ? "perdeu ideia"
                : "reescrita";
            naturais.Add(new NaturalAjuste(Math.Round(u.Inicio, 3), u.Texto, nova, decisao));
            if (decisao == "reescrita")
            {
                unidades[i] = u with { Texto = nova };
            }
        }
    }

    /// <summary>Chance de ter perdido uma ideia a partir da qual a versão nova é recusada (<see cref="IdeiasPerdidasAsync"/>).</summary>
    internal const double ChancePerdeuIdeia = 0.9;

    /// <summary>
    /// Palavras cuja ideia a versão nova (curta ou reescrita) deixou de dizer: faltam palavras de conteúdo
    /// (<see cref="RevisaoTraducao.IdeiasPerdidas"/>) e o modelo confirma que a fala perdeu algo. Vazia se não perdeu.
    /// As duas juntas, em 251 pares do Derry, do Superman e do Malcolm: 21 das 33 ruins pegas e 9 das 178 boas recusadas;
    /// em 61 pares novos, 8 de 13 e 3 de 48 (docs/modelos.md).
    /// </summary>
    internal static async Task<IReadOnlyList<string>> IdeiasPerdidasAsync(
        IAdaptadorDublagem adaptador, PedidoConferirCurta pedido, CancellationToken cancellationToken)
    {
        var perdidas = RevisaoTraducao.IdeiasPerdidas(pedido.Traducao, pedido.Curta);
        return perdidas.Count > 0 && await adaptador.PerdeuIdeiaAsync(pedido, cancellationToken).ConfigureAwait(false) is > ChancePerdeuIdeia ? perdidas : [];
    }

    /// <summary>Tamanho máximo da reescrita natural: o da tradução ou o do original, o que for maior (tem de caber na boca).</summary>
    internal static int MaximoNatural(string original, string traducao) => Math.Max(original.Trim().Length, traducao.Trim().Length);

    /// <summary>
    /// A reescrita natural só entra se couber em <see cref="MaximoNatural"/>, sem loop, número novo, nota entre parênteses,
    /// abreviação ou muleta nova, com os nomes e termos da tradução e sem trocar negação ou pessoa.
    /// </summary>
    internal static bool AceitarNatural(string original, string traducao, string nova) =>
        RevisaoTraducao.PeloOriginal(original, nova) == nova && !RevisaoTraducao.TemTratamentoAbreviado(nova) &&
        !string.IsNullOrWhiteSpace(nova)
        && nova.Trim().Length <= MaximoNatural(original, traducao)
        && nova.Trim().Length >= FaladaMinima * traducao.Trim().Length
        && RevisaoTraducao.MuletasNovas(traducao, nova).Count == 0
        && !RevisaoTraducao.TemNumeroNovo(traducao, nova)
        && !RevisaoTraducao.TemRepeticao(nova)
        && !RevisaoTraducao.TemAbreviacao(nova)
        && !NotaNova(traducao, nova)
        && RevisaoTraducao.TermosFaltando(original, traducao, nova).Count == 0
        && RevisaoTraducao.SentidoTrocado(traducao, nova).Count == 0
        && RevisaoTraducao.Problema(original, nova, null) is not RevisaoTraducao.RespostaModelo;

    /// <summary>
    /// Acertos na fala do jeito falado: "pra a"/"pra o" viram "pra"/"pro" (o modelo escreveu "tocar pra a realeza"), e o
    /// pedaço de frase continua pedaço (sem ponto no fim nem maiúscula no começo se a tradução não tinha: "Apenas" virou
    /// "Só."). "Que que você" volta a "O que você" quando a tradução diz "o que": a sílaba repetida soa como tropeço na voz gerada.
    /// </summary>
    internal static string AjustarFalada(string traducao, string falada)
    {
        var t = PraArtigo().Replace(falada, m => m.Groups[1].Value + m.Groups[2].Value.ToLowerInvariant() + m.Groups[3].Value);
        if (OQue().IsMatch(traducao))
        {
            t = QueQue().Replace(t, m => char.IsUpper(m.Value[0]) ? "O que" : "o que");
        }

        static bool Fecha(string s) => s.TrimEnd().TrimEnd('"', '\'', '”', '’') is { Length: > 0 } f && ".!?…".Contains(f[^1], StringComparison.Ordinal);
        if (!Fecha(traducao))
        {
            t = t.TrimEnd().TrimEnd('.', '!', '?', '…');
        }

        if (traducao.TrimStart() is { Length: > 0 } inicio && char.IsLower(inicio[0]) && t.TrimStart() is { Length: > 0 } novo && char.IsUpper(novo[0]))
        {
            t = char.ToLowerInvariant(novo[0]) + novo[1..];
        }

        return t.Trim();
    }

    [GeneratedRegex(@"\bo que\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OQue();

    /// <summary>"Que que" sem o "o" antes ("o que que" fica).</summary>
    [GeneratedRegex(@"(?<!\bo )\bque que\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QueQue();

    /// <summary>"pra a", "pra o", "pra as", "pra os" (grupo 1: "pra"/"Pra" sem o "a" final; 2: o artigo; 3: o espaço depois).</summary>
    [GeneratedRegex(@"\b([Pp]r)a (a|as|o|os)(\s)", RegexOptions.CultureInvariant)]
    private static partial Regex PraArtigo();

    /// <summary>
    /// A fala no jeito falado só entra se mudou, tiver de <see cref="FaladaMinima"/> a <see cref="FaladaMaxima"/> do tamanho
    /// da tradução, nenhuma muleta nova (o modelo punha "né", "viu" e "é mesmo" mesmo proibido), nenhum número novo, todos
    /// os termos técnicos, sem loop e sem resposta do modelo no lugar.
    /// </summary>
    internal static bool AceitarFalada(string original, string traducao, string falada)
    {
        if (string.IsNullOrWhiteSpace(falada) || falada.Trim() == traducao.Trim())
        {
            return false;
        }

        var razao = falada.Trim().Length / (double)Math.Max(1, traducao.Trim().Length);
        return razao is >= FaladaMinima and <= FaladaMaxima
            && RevisaoTraducao.MuletasNovas(traducao, falada).Count == 0
            && !RevisaoTraducao.TemNumeroNovo(traducao, falada)
            && !RevisaoTraducao.TemRepeticao(falada)
            && RevisaoTraducao.TermosFaltando(original, traducao, falada).Count == 0
            && !NotaNova(traducao, falada)
            && RevisaoTraducao.Problema(original, falada, null) is not RevisaoTraducao.RespostaModelo;
    }

    /// <summary>
    /// Nota entre parênteses ou colchetes que a tradução não tinha (o modelo escreveu "Pai, você é mó ferramenta.
    /// (ironia)" quando recebeu a intenção); o "(a)" do gênero não conta.
    /// </summary>
    internal static bool NotaNova(string traducao, string falada) =>
        NotaEntreParenteses().Matches(falada).Any(m => !traducao.Contains(m.Value, StringComparison.OrdinalIgnoreCase));

    /// <summary>"(ironia)", "[risos]": parênteses ou colchetes com mais de uma letra dentro.</summary>
    [GeneratedRegex(@"[(\[][^)\]]{2,}[)\]]", RegexOptions.CultureInvariant)]
    private static partial Regex NotaEntreParenteses();

    /// <summary>Até quantos segundos da fala a fala vizinha de outro personagem conta como de quem ouve.</summary>
    internal const double JanelaOuvinte = 8;

    /// <summary>
    /// Gênero de quem fala e de quem ouve em cada fala (<see cref="RevisaoTraducao.Generos"/>). Quem ouve é o personagem da
    /// fala seguinte de outro personagem (a resposta), ou da anterior, a até <see cref="JanelaOuvinte"/> s. Sem
    /// personagens, a forma masculina.
    /// </summary>
    internal static void ConcordarGeneros(List<Unidade> unidades, (int[] Rotulos, IReadOnlyList<Falante> Lista)? falantes)
    {
        for (var i = 0; i < unidades.Count; i++)
        {
            var u = unidades[i];
            var ouvinte = false;
            bool? falante = null;
            if (falantes is { } f)
            {
                var r = f.Rotulos;
                falante = f.Lista[r[i]].Feminino;
                var j = Enumerable.Range(i + 1, unidades.Count - i - 1).TakeWhile(k => unidades[k].Inicio - u.Fim <= JanelaOuvinte)
                    .FirstOrDefault(k => r[k] != r[i], -1);
                if (j < 0)
                {
                    j = Enumerable.Range(0, i).Reverse().TakeWhile(k => u.Inicio - unidades[k].Fim <= JanelaOuvinte).FirstOrDefault(k => r[k] != r[i], -1);
                }

                ouvinte = j >= 0 && f.Lista[r[j]].Feminino;
            }

            var texto = RevisaoTraducao.Sozinha(u.Original, RevisaoTraducao.Generos(u.Texto, ouvinte, falante), ouvinte, falante);
            if (texto != u.Texto)
            {
                unidades[i] = u with { Texto = texto };
            }
        }
    }

    /// <summary>Modo de voz desta mídia: <see cref="ModoVoz.Automatica"/> vira por personagem só em faixa 5.1/7.1.</summary>
    internal ModoVoz ModoEfetivo(InfoMidia info, int faixa) => _opcoes.Voz switch
    {
        ModoVoz.Automatica => Central(info, faixa) && impressao is not null ? ModoVoz.PorFalante : ModoVoz.Desenhada,
        ModoVoz.PorFalante when impressao is null => ModoVoz.Desenhada,
        var modo => modo,
    };

    private static bool Central(InfoMidia info, int faixa) =>
        info.LayoutsFaixas is { } layouts && faixa < layouts.Count && CanaisAudio.TemCanalCentral(layouts[faixa]);

    /// <summary>Impressão da voz de cada fala (canal central nos filmes) e o agrupamento por personagem.</summary>
    private async Task<(int[] Rotulos, IReadOnlyList<Falante> Lista)?> FalantesAsync(
        string midia, InfoMidia info, int faixa, string falado, List<Unidade> unidades, string pasta, IProgress<ProgressoProcessamento>? progresso,
        CancellationToken cancellationToken, IReadOnlyList<MesmoPersonagem>? mesmosPersonagens = null)
    {
        var central = Central(info, faixa);
        progresso?.Report(new(EtapaProcessamento.SeparandoFalantes, 0));
        var temporario = Path.Combine(pasta, "falante.wav");

        // As partes de uma frase dividida são da mesma pessoa: a impressão é da frase inteira e todas herdam o
        // personagem dela (por parte, no Malcolm, partes curtas caíam em personagens de 2 falas e a voz mudava no meio).
        var frases = unidades.Select((u, i) => (Chave: string.Join(',', u.Frases) + "#" + u.Pedaco, I: i)).GroupBy(x => x.Chave)
            .Select(g => g.Select(x => x.I).ToList()).ToList();
        var impressoes = new List<Impressao>(frases.Count);
        var duracoes = new List<double>(frases.Count);
        var trechos = frases.Select(f => TrechoDaImpressao(unidades, f)).ToList();
        var guardarVoz = _opcoes.ConverterTimbre != ModoConversaoTimbre.Desligada;
        var vozes = new Dictionary<int, byte[]>();
        for (var k = 0; k < frases.Count; k++)
        {
            var (inicio, fim) = trechos[k];
            var wav = await ffmpeg.RecortarAsync(
                    midia, faixa, Math.Max(0, inicio - FolgaImpressao), Math.Max(0.3, fim - inicio + (2 * FolgaImpressao)), 16000, 1, temporario, cancellationToken, central)
                .ConfigureAwait(false);
            if (guardarVoz && fim - inicio is >= VozAtorMinima and <= VozAtorMaxima)
            {
                vozes[k] = wav;
            }

            var r = await impressao!.ImpressaoAsync(wav, cancellationToken).ConfigureAwait(false);
            impressoes.Add(new Impressao([.. r.Vetor], r.F0, inicio, r.Genero, r.Idade));
            foreach (var i in frases[k])
            {
                unidades[i] = unidades[i] with { FaixaTomAtor = r.FaixaTom };
            }

            duracoes.Add(DuracaoParaAgrupar([.. frases[k].SelectMany(i => unidades[i].Palavras)], inicio, fim));
            progresso?.Report(new(EtapaProcessamento.SeparandoFalantes, Math.Round((k + 1) * 100.0 / frases.Count, 1)));
        }

        var textos = frases.Select((f, k) => (trechos[k].Inicio, trechos[k].Fim, string.Join(' ', f.Select(i => unidades[i].Original)))).ToList();
        var mesmaPessoa = await MesmaPessoaAsync(midia, info, falado, textos, pasta, cancellationToken).ConfigureAwait(false);
        var (porFrase, agrupados) = Falantes.Agrupar(
            impressoes, duracoes, mesmaPessoa, Falantes.Ligacoes(trechos, mesmosPersonagens),
            [.. Enumerable.Range(0, frases.Count).Where(k => unidades[frases[k][0]].OutraPessoa && SegueAnterior(k))],
            [.. Enumerable.Range(0, frases.Count).Where(k => unidades[frases[k][0]].MesmaPessoa && SegueAnterior(k))]);
        bool SegueAnterior(int k) => k > 0 && unidades[frases[k - 1][^1]].Frases[^1] == unidades[frases[k][0]].Frases[0] - 1;
        // Referência da conversão de timbre: a fala mais longa de cada personagem entre 3 e 10 s da voz original.
        IReadOnlyList<Falante> lista = guardarVoz
            ? [.. agrupados.Select(f => f with
            {
                VozAtor = vozes.Where(v => porFrase[v.Key] == f.Numero).OrderByDescending(v => duracoes[v.Key]).Select(v => v.Value).FirstOrDefault(),
            })]
            : agrupados;
        var rotulos = new int[unidades.Count];
        for (var k = 0; k < frases.Count; k++)
        {
            foreach (var i in frases[k])
            {
                rotulos[i] = porFrase[k];
            }
        }

        return (rotulos, lista);
    }

    /// <summary>
    /// Trecho em que a impressão de voz de uma frase é medida: o das palavras dela no reconhecimento
    /// (sem palavras, o da fala), recortado com <see cref="FolgaImpressao"/> de cada lado. O começo e o fim ajustados pela voz deixavam fala
    /// curta com 0,2 s ("Trauma averted.", da Kelly, em 2:35 do Malcolm), e a semelhança com os personagens virava ruído; o
    /// trecho da fala somado ao das palavras, usado até 2026-12-16, pegava silêncio e a voz vizinha. Pares de falas curtas
    /// com a voz certa (mesma pessoa ou não, pela voz da dublagem profissional; docs/modelos.md): Derry 0,73 → 0,80, Malcolm
    /// 0,88 → 0,93.
    /// </summary>
    internal static (double Inicio, double Fim) TrechoDaImpressao(IReadOnlyList<Unidade> unidades, IReadOnlyList<int> frase)
    {
        var palavras = frase.SelectMany(i => unidades[i].Palavras).ToList();
        var inicio = frase.Min(i => unidades[i].Inicio);
        var fim = frase.Max(i => unidades[i].Fim);
        return palavras.Count == 0 ? (inicio, fim) : (palavras.Min(p => p.Inicio), palavras.Max(p => p.Fim));
    }

    /// <summary>
    /// Tempo da fala para o agrupamento por personagem: a palavra solta da frente, com ponto e pausa depois ("Right. |
    /// Come on then.", que a legenda junta numa fala), não conta. Separadas, as duas eram curtas e iam para o personagem mais
    /// parecido; juntas, passavam de <see cref="Falantes.DuracaoMinima"/>, entravam no agrupamento e criavam uma sexta mulher
    /// no Derry, que levou 5 falas de outras (2026-12-17). Nas transcrições dos títulos de teste, 3 de 3.597 frases mudam ("Sit down. | Meat to get cold.").
    /// </summary>
    internal static double DuracaoParaAgrupar(IReadOnlyList<Palavra> palavras, double inicio, double fim)
    {
        for (var k = 0; k < Math.Min(2, palavras.Count - 1); k++)
        {
            if (palavras[k].Texto.TrimEnd() is { Length: > 0 } t && ".!?".Contains(t[^1], StringComparison.Ordinal) && !t.EndsWith("..", StringComparison.Ordinal))
            {
                return palavras[k + 1].Inicio - palavras[k].Fim >= PausaPalavraSolta ? fim - palavras[k + 1].Inicio : fim - inicio;
            }
        }

        return fim - inicio;
    }

    /// <summary>Pausa (segundos) depois da palavra solta da frente para ela não contar em <see cref="DuracaoParaAgrupar"/>.</summary>
    internal const double PausaPalavraSolta = 0.2;

    /// <summary>Folga (segundos) de cada lado do trecho ao recortar o áudio da impressão de voz.</summary>
    internal const double FolgaImpressao = 0.1;

    /// <summary>
    /// Frases cantadas pela legenda embutida no idioma falado (<see cref="Cantadas"/>); vazio sem legenda ou com
    /// <see cref="OpcoesArquivo.UsarLegenda"/> desligado.
    /// </summary>
    private async Task<HashSet<int>> CantadasAsync(
        string midia, InfoMidia info, string falado, IReadOnlyList<Frase> frases, string pasta, CancellationToken cancellationToken)
    {
        if (!opcoesArquivo.Value.UsarLegenda || LacunasLegenda.Escolher(info.Legendas, falado) is not { } legenda)
        {
            return [];
        }

        var srt = Path.Combine(pasta, "canto.srt");
        return await conversor.ExtrairLegendaAsync(midia, legenda.Indice, srt, cancellationToken).ConfigureAwait(false)
            ? Cantadas(frases.Select(f => (f.Inicio, f.Fim)).ToList(), Core.Legendas.LegendaSrt.Ler(await File.ReadAllTextAsync(srt, cancellationToken).ConfigureAwait(false)))
            : [];
    }

    /// <summary>
    /// Frases com o ponto final trocado por "?" onde a legenda embutida no idioma falado marca pergunta
    /// (<see cref="PerguntasPelaLegenda"/>); as mesmas frases sem legenda ou com <see cref="OpcoesArquivo.UsarLegenda"/> desligado.
    /// </summary>
    private async Task<IReadOnlyList<Frase>> PerguntasPelaLegendaAsync(
        string midia, InfoMidia info, string falado, IReadOnlyList<Frase> frases, string pasta, CancellationToken cancellationToken)
    {
        if (!opcoesArquivo.Value.UsarLegenda || LacunasLegenda.Escolher(info.Legendas, falado) is not { } legenda)
        {
            return frases;
        }

        var srt = Path.Combine(pasta, "perguntas.srt");
        return await conversor.ExtrairLegendaAsync(midia, legenda.Indice, srt, cancellationToken).ConfigureAwait(false)
            ? PerguntasPelaLegenda(frases, Core.Legendas.LegendaSrt.Ler(await File.ReadAllTextAsync(srt, cancellationToken).ConfigureAwait(false)))
            : frases;
    }

    /// <summary>
    /// Frases com os nomes escritos como na legenda embutida no idioma da dublagem (<see cref="NomesLegenda"/>); as mesmas sem
    /// ela, com legenda no idioma falado (que já acertou os nomes na transcrição) ou com
    /// <see cref="OpcoesArquivo.UsarLegenda"/> desligado.
    /// </summary>
    private async Task<IReadOnlyList<Frase>> NomesPelaLegendaAsync(
        string midia, InfoMidia info, string falado, string destino, IReadOnlyList<Frase> frases, string pasta, CancellationToken cancellationToken)
    {
        if (!opcoesArquivo.Value.UsarLegenda || LacunasLegenda.Escolher(info.Legendas, falado) is not null
            || LacunasLegenda.Escolher(info.Legendas, destino) is not { } legenda)
        {
            return frases;
        }

        var srt = Path.Combine(pasta, "nomes.srt");
        if (!await conversor.ExtrairLegendaAsync(midia, legenda.Indice, srt, cancellationToken).ConfigureAwait(false))
        {
            return frases;
        }

        var itens = Core.Legendas.LegendaSrt.Ler(await File.ReadAllTextAsync(srt, cancellationToken).ConfigureAwait(false));
        return NomesLegenda.Trocar(frases, NomesLegenda.Achar(itens, frases));
    }

    /// <summary>
    /// Frases com a tradução da legenda embutida no idioma da dublagem (<see cref="TraducaoLegenda"/>) e os índices delas; as
    /// mesmas sem legenda, com <see cref="OpcoesDublagem.TraducaoDaLegenda"/> ou <see cref="OpcoesArquivo.UsarLegenda"/> desligado.
    /// </summary>
    private async Task<TraducaoLegenda.Resultado> TraducaoDaLegendaAsync(
        string midia, InfoMidia info, string destino, IReadOnlyList<Frase> frases, string pasta, CancellationToken cancellationToken)
    {
        if (!_opcoes.TraducaoDaLegenda || !opcoesArquivo.Value.UsarLegenda || LacunasLegenda.Escolher(info.Legendas, destino) is not { } legenda)
        {
            return TraducaoLegenda.Resultado.Sem(frases);
        }

        var srt = Path.Combine(pasta, "traducao.srt");
        return await conversor.ExtrairLegendaAsync(midia, legenda.Indice, srt, cancellationToken).ConfigureAwait(false)
            ? TraducaoLegenda.Aplicar(Core.Legendas.LegendaSrt.Ler(await File.ReadAllTextAsync(srt, cancellationToken).ConfigureAwait(false)), frases)
            : TraducaoLegenda.Resultado.Sem(frases);
    }

    /// <summary>Maior fala (palavras) procurada fora do tempo do Whisper (<see cref="NoSomDelas"/>).</summary>
    internal const int PalavrasSoltas = 2;

    /// <summary>
    /// Frases de até <see cref="PalavrasSoltas"/> palavras que o Whisper marcou no silêncio, postas no som delas
    /// (<see cref="BocaOriginal.SomAntes"/>). Com o tempo errado, a voz dublada entrava depois da boca, o original
    /// ficava audível antes dela (fora das falas volta o som original) e o volume e o sussurro do ator eram medidos no
    /// silêncio.
    /// </summary>
    internal static IReadOnlyList<Frase> NoSomDelas(IReadOnlyList<Frase> frases, BocaOriginal boca)
    {
        var saida = frases.ToList();
        for (var i = 0; i < saida.Count; i++)
        {
            var f = saida[i];
            if (f.Palavras.Count is 0 or > PalavrasSoltas
                || boca.SomAntes(f.Inicio, f.Fim, i > 0 ? saida[i - 1].Fim : 0) is not { } som)
            {
                continue;
            }

            var escala = (som.Fim - som.Inicio) / Math.Max(0.01, f.Fim - f.Inicio);
            double No(double t) => Math.Round(Math.Clamp(som.Inicio + ((t - f.Inicio) * escala), som.Inicio, som.Fim), 3);
            saida[i] = f with { Inicio = som.Inicio, Fim = som.Fim, Palavras = [.. f.Palavras.Select(p => p with { Inicio = No(p.Inicio), Fim = No(p.Fim) })] };
        }

        return saida;
    }

    private async Task<IReadOnlyList<(double Inicio, double Fim)>> ComecosPelaLegendaAsync(
        string midia, InfoMidia info, string falado, IReadOnlyList<Frase> frases, string pasta, CancellationToken cancellationToken)
    {
        if (!_opcoes.ManterSomSemFala || !opcoesArquivo.Value.UsarLegenda || LacunasLegenda.Escolher(info.Legendas, falado) is not { } legenda)
        {
            return [];
        }

        var srt = Path.Combine(pasta, "comecos.srt");
        return await conversor.ExtrairLegendaAsync(midia, legenda.Indice, srt, cancellationToken).ConfigureAwait(false)
            ? ComecosPelaLegenda(frases, Core.Legendas.LegendaSrt.Ler(await File.ReadAllTextAsync(srt, cancellationToken).ConfigureAwait(false)))
            : [];
    }

    /// <summary>Até quanto antes da 1ª palavra a entrada da legenda vale como começo da fala (segundos).</summary>
    internal const double LegendaAntesDaFala = 1.5;

    /// <summary>Folga (segundos) depois da palavra anterior em que a entrada da legenda ainda não vale.</summary>
    internal const double FolgaPalavraAnterior = 0.3;

    /// <summary>
    /// Trechos entre a entrada da legenda e a 1ª palavra da fala dela: ali o ator já pode estar falando (o Whisper marca
    /// tarde), e o som original inteiro voltava antes da voz dublada ("Guys!" antes de "Pessoal!"). Entram como fala só no
    /// fundo (<see cref="LimpezaFundo"/>). Conta a legenda que começa pela palavra (uma das duas primeiras).
    /// </summary>
    internal static IReadOnlyList<(double Inicio, double Fim)> ComecosPelaLegenda(
        IReadOnlyList<Frase> frases, IReadOnlyList<Core.Legendas.ItemLegenda> legenda)
    {
        var palavras = frases.SelectMany(f => f.Palavras).OrderBy(p => p.Inicio).ToList();
        var trechos = new List<(double, double)>();
        foreach (var item in legenda)
        {
            var primeiras = PalavrasPergunta(Core.Legendas.LegendaSrt.TextoFalado(item)).Take(2).ToList();
            var k = palavras.FindIndex(p => (p.Inicio + p.Fim) / 2 >= item.Inicio && p.Inicio <= item.Fim
                && PalavrasPergunta(p.Texto).Intersect(primeiras, StringComparer.Ordinal).Any());
            if (k < 0)
            {
                continue;
            }

            var inicio = Math.Max(item.Inicio, palavras[k].Inicio - LegendaAntesDaFala);
            inicio = k > 0 ? Math.Max(inicio, palavras[k - 1].Fim + FolgaPalavraAnterior) : inicio;
            if (inicio < palavras[k].Inicio - LimpezaFundo.MargemFalaAntes)
            {
                trechos.Add((inicio, palavras[k].Inicio));
            }
        }

        return trechos;
    }

    /// <summary>Folga (segundos) entre o tempo da frase e o da legenda para a legenda contar como dela.</summary>
    internal const double FolgaPergunta = 0.5;

    /// <summary>
    /// Pergunta sem "?" na transcrição: a frase que termina em ponto (ou sem pontuação) vira pergunta quando uma frase da
    /// legenda perto dela (<see cref="FolgaPergunta"/>) termina em "?" com as mesmas duas últimas palavras; a tradução já
    /// feita ganha o "?" no lugar do ponto (em português a pergunta de sim ou não tem as mesmas palavras da afirmação).
    /// No Malcolm S01E01, 0:21: o Whisper escreveu "You've been stealing money from the church.", a legenda tem "?" e o
    /// ator sobe 6 semitons no fim; a dublagem saiu afirmação. Nos 10 min de teste, é a única frase que muda. Ouvir a
    /// pergunta pelo áudio não serviu (AUC 0,47–0,65 nos títulos de fora; docs/treino.md, "Pergunta pelo áudio").
    /// </summary>
    internal static IReadOnlyList<Frase> PerguntasPelaLegenda(IReadOnlyList<Frase> frases, IReadOnlyList<Core.Legendas.ItemLegenda> legenda)
    {
        var perguntas = legenda
            .SelectMany(l => System.Text.RegularExpressions.Regex.Matches(Core.Legendas.LegendaSrt.TextoFalado(l), @"[^.?!]+[.?!]+")
                .Where(m => m.Value.TrimEnd().EndsWith('?'))
                .Select(m => (l.Inicio, l.Fim, Palavras: PalavrasPergunta(m.Value))))
            .Where(p => p.Palavras.Count > 0)
            .ToList();
        if (perguntas.Count == 0)
        {
            return frases;
        }

        return frases.Select(f =>
        {
            var texto = f.Texto.TrimEnd();
            var palavras = PalavrasPergunta(texto);
            if (palavras.Count == 0 || texto.EndsWith('?') || texto.EndsWith('!') || texto.EndsWith("...", StringComparison.Ordinal)
                || !perguntas.Any(p => f.Inicio < p.Fim + FolgaPergunta && f.Fim > p.Inicio - FolgaPergunta
                    && Math.Min(2, Math.Min(p.Palavras.Count, palavras.Count)) is var k
                    && p.Palavras.Skip(p.Palavras.Count - k).SequenceEqual(palavras.Skip(palavras.Count - k), StringComparer.Ordinal)))
            {
                return f;
            }

            var ultimas = f.Palavras.Count == 0 ? f.Palavras : [.. f.Palavras.Take(f.Palavras.Count - 1), f.Palavras[^1] with { Texto = ComPergunta(f.Palavras[^1].Texto) }];
            return f with { Texto = ComPergunta(texto), Traducao = f.Traducao is { } t && !t.TrimEnd().EndsWith('!') ? ComPergunta(t.TrimEnd()) : f.Traducao, Palavras = ultimas };
        }).ToList();
    }

    private static string ComPergunta(string texto) => texto.TrimEnd().TrimEnd('.') + "?";

    private static List<string> PalavrasPergunta(string texto) =>
        [.. System.Text.RegularExpressions.Regex.Matches(texto.Replace('’', '\'').ToLowerInvariant(), @"[\p{L}0-9']+").Select(m => m.Value)];

    /// <summary>Pausa (segundos) entre falas que separa duas cenas para o volume por cena.</summary>
    internal const double PausaCenaVolume = 3;

    /// <summary>Maior correção do volume de uma cena em relação ao do filme (dB).</summary>
    internal const double VariacaoCenaMaxima = 6;

    /// <summary>Folga (segundos) em volta da cena em que a correção vale (cobre o ataque e a cauda das falas).</summary>
    internal const double BordaCena = 0.5;

    /// <summary>
    /// Maior duração (segundos) de uma cena para o volume por cena. Na v28 do Malcolm, 2:01–3:26 (família, videochamada e
    /// Kelly, sem pausa de 3 s) virou uma cena só: a família ficou 10 dB abaixo do original e a chamada seguiu 7 dB acima.
    /// </summary>
    internal const double CenaVolumeMaxima = 30;

    /// <summary>Menor pausa (segundos) em que uma cena longa demais é cortada.</summary>
    internal const double PausaCorteCena = 1;

    /// <summary>
    /// Cenas: falas seguidas sem pausa de <see cref="PausaCenaVolume"/> s ou mais, como (início, fim). Cena com mais de
    /// <see cref="CenaVolumeMaxima"/> s é cortada na maior pausa dela (de <see cref="PausaCorteCena"/> s ou mais), até
    /// caber ou não ter mais pausa assim.
    /// </summary>
    internal static List<(double Inicio, double Fim)> Cenas(IReadOnlyList<(double Inicio, double Fim)> falas)
    {
        var grupos = new List<List<(double Inicio, double Fim)>>();
        foreach (var fala in falas.OrderBy(f => f.Inicio))
        {
            if (grupos.Count > 0 && fala.Inicio - grupos[^1].Max(f => f.Fim) < PausaCenaVolume)
            {
                grupos[^1].Add(fala);
            }
            else
            {
                grupos.Add([fala]);
            }
        }

        var cenas = new List<(double Inicio, double Fim)>();
        void Dividir(List<(double Inicio, double Fim)> g)
        {
            var (inicio, fim) = (g[0].Inicio, g.Max(f => f.Fim));
            var (corte, maiorPausa, fimAte) = (-1, 0.0, g[0].Fim);
            for (var k = 1; fim - inicio > CenaVolumeMaxima && k < g.Count; k++)
            {
                if (g[k].Inicio - fimAte > maiorPausa)
                {
                    (corte, maiorPausa) = (k, g[k].Inicio - fimAte);
                }

                fimAte = Math.Max(fimAte, g[k].Fim);
            }

            if (corte < 0 || maiorPausa < PausaCorteCena)
            {
                cenas.Add((inicio, fim));
                return;
            }

            Dividir(g[..corte]);
            Dividir(g[corte..]);
        }

        grupos.ForEach(Dividir);
        return cenas;
    }

    /// <summary>
    /// Correção do volume de cada cena (dB): quanto a voz original da cena está acima ou abaixo do resto do filme a mais
    /// que a dublada (diferença original − dublada menos a mediana dessas diferenças), até ±<paramref name="maximo"/>; 0
    /// sem medida. O volume do filme todo continua com <see cref="OpcoesDublagem.VolumeDaVozOriginal"/>. Na v27 do
    /// Malcolm a dublada ficava de 1,5 a 7 dB acima do ator conforme a cena (Kelly +6,7, videochamada +7,1, Malcolm em
    /// casa +1,5): o volume único é a média do filme e sobra nas cenas quietas e de perto.
    /// </summary>
    internal static double[] GanhosPorCena(IReadOnlyList<double?> original, IReadOnlyList<double?> dublada, double maximo)
    {
        var diferencas = original.Zip(dublada, (o, d) => o is { } a && d is { } b ? a - b : (double?)null).ToArray();
        var conhecidas = diferencas.OfType<double>().Order().ToArray();
        if (conhecidas.Length == 0)
        {
            return new double[original.Count];
        }

        var mediana = conhecidas[conhecidas.Length / 2];
        return [.. diferencas.Select(d => d is { } x ? Math.Round(Math.Clamp(x - mediana, -maximo, maximo), 1) : 0)];
    }

    /// <summary>
    /// Corte de graves (Hz) acima do qual a fala soa por um aparelho (telefone, computador). Com este limite e
    /// <see cref="CorteAltoAparelho"/>, o estimador de acústica v1, na mistura original do Malcolm S01E01, marcou as 5 falas do
    /// homem da videochamada e 1 de 110 falas dos outros personagens (docs/modelos.md, "Estimador de acústica").
    /// </summary>
    internal const double CorteBaixoAparelho = 150;

    /// <summary>Corte de agudos (Hz) abaixo do qual a fala soa por um aparelho. Ver <see cref="CorteBaixoAparelho"/>.</summary>
    internal const double CorteAltoAparelho = 9000;

    /// <summary>
    /// Falas medidas (de <see cref="DuracaoMinimaAcustica"/> s ou mais) que um personagem precisa ter para ganhar o filtro
    /// de aparelho: com uma fala só, um falso alarme mudaria a voz dele no filme todo.
    /// </summary>
    internal const int FalasMinimasAparelho = 2;

    /// <summary>Menor fala (segundos) medida pelo estimador de acústica: ele foi treinado e validado com 1 a 4 s.</summary>
    internal const double DuracaoMinimaAcustica = 1.0;

    /// <summary>Quanto da fala vai ao estimador: até 4 s e mais 0,3 s depois (a cauda), como no treino.</summary>
    internal const double DuracaoMaximaAcustica = 4.0;

    /// <summary>
    /// Aparelho de cada personagem pela mistura original das falas dele (<see cref="IEstimadorAcustica"/>); vazio se o
    /// serviço não tem o estimador. Ver <see cref="Aparelhos"/>.
    /// </summary>
    private async Task<Dictionary<int, (double Baixo, double Alto)>> AparelhosAsync(
        string midia, int faixa, bool central, List<Unidade> unidades, int[] rotulos, string pasta, CancellationToken cancellationToken)
    {
        var medidas = new List<(int Rotulo, AcusticaFala Medida)>();
        var temporario = Path.Combine(pasta, "acustica.wav");
        for (var i = 0; i < unidades.Count; i++)
        {
            var u = unidades[i];
            if (u.Fim - u.Inicio < DuracaoMinimaAcustica)
            {
                continue;
            }

            var dur = Math.Min(u.Fim - u.Inicio, DuracaoMaximaAcustica) + 0.3;
            var wav = await ffmpeg.RecortarAsync(midia, faixa, u.Inicio, dur, TaxaVoz, 1, temporario, cancellationToken, central).ConfigureAwait(false);
            if (await estimadorAcustica!.EstimarAsync(wav, cancellationToken).ConfigureAwait(false) is not { } medida)
            {
                return []; // serviço sem o estimador: segue sem filtro de aparelho
            }

            medidas.Add((rotulos[i], medida));
        }

        return Aparelhos(medidas);
    }

    /// <summary>
    /// Personagens que falam por um aparelho: a maioria das falas medidas dele (e pelo menos <see cref="FalasMinimasAparelho"/>)
    /// tem corte de graves acima de <see cref="CorteBaixoAparelho"/> ou de agudos abaixo de <see cref="CorteAltoAparelho"/>.
    /// Os cortes do personagem são a mediana dos estimados nas falas marcadas.
    /// </summary>
    internal static Dictionary<int, (double Baixo, double Alto)> Aparelhos(IReadOnlyList<(int Rotulo, AcusticaFala Medida)> medidas)
    {
        var res = new Dictionary<int, (double Baixo, double Alto)>();
        foreach (var grupo in medidas.GroupBy(m => m.Rotulo))
        {
            var todas = grupo.Select(m => m.Medida).ToList();
            var marcadas = todas.Where(m => m.CorteBaixo > CorteBaixoAparelho || m.CorteAlto < CorteAltoAparelho).ToList();
            if (todas.Count >= FalasMinimasAparelho && marcadas.Count * 2 > todas.Count)
            {
                res[grupo.Key] = (Mediana(marcadas.Select(m => m.CorteBaixo)), Mediana(marcadas.Select(m => m.CorteAlto)));
            }
        }

        return res;

        static double Mediana(IEnumerable<double> valores)
        {
            var v = valores.Order().ToList();
            return v.Count % 2 == 1 ? v[v.Count / 2] : (v[(v.Count / 2) - 1] + v[v.Count / 2]) / 2;
        }
    }

    /// <summary>
    /// Filtro do ffmpeg com os cortes do aparelho: passa-altas de 2ª ordem e passa-baixas de 4ª ordem (duas seções de 2ª),
    /// como os cortes do canal com que o estimador foi treinado (scripts/treino/acustica/canal.py). Só o corte que passa do
    /// limite entra; nulo se nenhum passa.
    /// </summary>
    internal static string? FiltroAparelho(double baixo, double alto)
    {
        var partes = new List<string>();
        if (baixo > CorteBaixoAparelho)
        {
            partes.Add(FormattableString.Invariant($"highpass=f={Math.Round(baixo)}:poles=2"));
        }

        if (alto < CorteAltoAparelho)
        {
            var f = Math.Round(alto).ToString(CultureInfo.InvariantCulture);
            partes.Add($"lowpass=f={f}:poles=2,lowpass=f={f}:poles=2");
        }

        return partes.Count == 0 ? null : string.Join(',', partes);
    }

    /// <summary>
    /// Tira os <see cref="MesmoPersonagem"/> que apontam para canto mantido (<see cref="OpcoesDublagem.ManterCanto"/>): a
    /// fala não é dublada e não tem personagem. Na v26, "7:23=0:07" (o Hal cantando) parava a dublagem com "nenhuma fala
    /// perto".
    /// </summary>
    internal static IReadOnlyList<MesmoPersonagem>? SemCanto(IReadOnlyList<MesmoPersonagem>? pedidos, IReadOnlyList<(double Inicio, double Fim)> canto)
    {
        bool Cantado(double t) => canto.Any(c => t >= c.Inicio - MargemCanto && t <= c.Fim + MargemCanto);
        return pedidos?.Where(p => !Cantado(p.Fala) && !Cantado(p.Com)).ToList();
    }

    /// <summary>Folga (segundos) em volta da frase cantada para um momento apontado contar como dela.</summary>
    internal const double MargemCanto = 0.5;

    /// <summary>Fração mínima da frase dentro de legenda de canto para ela não ser dublada.</summary>
    internal const double FracaoCanto = 0.5;

    /// <summary>
    /// Frases (índices) com pelo menos <see cref="FracaoCanto"/> do tempo dentro de legendas de canto (linha com ♪ ou #).
    /// No Malcolm S01E01, o Hal cantando de 5:57 a 7:25 e a abertura ("Life is unfair") eram dublados ("sua intimidade
    /// me leva ao paraíso" 6 vezes, "PEGUE SEU PAU"); a dublagem profissional deixa o canto original (envelope da voz pt
    /// igual ao do inglês, r 0,94 contra 0,32–0,45 nos diálogos), e o usuário ouviu que canto não deveria ser traduzido.
    /// "GET YOUR STICK" (7:22,6) não está na legenda: é o Whisper ouvindo por cima da legenda ♪ de 7:22,48–7:25,15.
    /// </summary>
    internal static HashSet<int> Cantadas(IReadOnlyList<(double Inicio, double Fim)> frases, IReadOnlyList<Core.Legendas.ItemLegenda> legenda)
    {
        var canto = legenda.Where(l => l.Linhas.Any(t => t.Contains('♪', StringComparison.Ordinal) || t.Contains('#', StringComparison.Ordinal)))
            .Select(l => (l.Inicio, l.Fim)).ToList();
        var cantadas = new HashSet<int>();
        for (var i = 0; i < frases.Count && canto.Count > 0; i++)
        {
            var (inicio, fim) = frases[i];
            var dentro = canto.Sum(c => Math.Max(0, Math.Min(fim, c.Fim) - Math.Max(inicio, c.Inicio)));
            var meio = (inicio + fim) / 2;
            if (fim > inicio ? dentro >= FracaoCanto * (fim - inicio) : canto.Any(c => meio >= c.Inicio && meio <= c.Fim))
            {
                cantadas.Add(i);
            }
        }

        return cantadas;
    }

    /// <summary>
    /// Fala longa da mesma pessoa de cada fala curta, pela legenda embutida no idioma falado
    /// (<see cref="Falantes.MesmaPessoaPelaLegenda"/>); nulo sem legenda ou com <see cref="OpcoesArquivo.UsarLegenda"/> desligado.
    /// </summary>
    private async Task<int[]?> MesmaPessoaAsync(
        string midia, InfoMidia info, string falado, IReadOnlyList<(double Inicio, double Fim, string Texto)> frases, string pasta,
        CancellationToken cancellationToken)
    {
        if (!opcoesArquivo.Value.UsarLegenda || LacunasLegenda.Escolher(info.Legendas, falado) is not { } legenda)
        {
            return null;
        }

        var srt = Path.Combine(pasta, "falantes.srt");
        return await conversor.ExtrairLegendaAsync(midia, legenda.Indice, srt, cancellationToken).ConfigureAwait(false)
            ? Falantes.MesmaPessoaPelaLegenda(frases, Core.Legendas.LegendaSrt.Ler(await File.ReadAllTextAsync(srt, cancellationToken).ConfigureAwait(false)))
            : null;
    }

    /// <summary>
    /// Uma voz por personagem, criada pela instrução com o gênero e a idade dele e uma semente própria: a amostra dele é
    /// gerada uma vez e clonada nas falas dele (como no modo <see cref="ModoVoz.Desenhada"/>).
    /// </summary>
    private async Task<Func<int, Referencia?>> ReferenciasPorFalanteAsync(
        IReadOnlyList<Falante> lista, int[] rotulos, string destino, CancellationToken cancellationToken)
    {
        var sotaque = Sotaque(destino);
        var texto = AmostraVoz(destino);
        var porFalante = new Referencia[lista.Count];
        foreach (var f in lista)
        {
            var alvo = _opcoes.TomDoOriginal && impressao is not null ? f.TomMediano : null;
            var atributos = _opcoes.IdadeNaVoz && f.FaixaIdade is { } faixa ? $"{f.Atributos}, {faixa}" : f.Atributos;
            var (melhor, instrucaoMelhor, sementeMelhor, distancia) =
                await DesenharAsync(texto, destino, atributos, alvo, f.Numero, f.Feminino, null, cancellationToken).ConfigureAwait(false);

            // Voz do ator: mais amostras na instrução escolhida, com outras sementes; fica a de idade estimada mais perto
            // da dele (o OmniVoice quase ignora a faixa de idade na instrução: "elderly" saiu com 38 anos medidos e
            // "male" com 29) e, sem idade, a de impressão (ECAPA) mais perto da voz original, sem perder o gênero nem se
            // afastar mais do tom. Não clona o ator (clonar levava o sotaque americano para o português).
            if (_opcoes.AmostrasPorTimbre > 1 && impressao is not null && f.Vetor is { Length: > 0 } ator && melhor.Length > 0)
            {
                var tomMelhor = Math.Max(ToleranciaTom, distancia);
                var primeira = await impressao.ImpressaoAsync(melhor, cancellationToken).ConfigureAwait(false);
                var notaTimbre = NotaVozAtor(primeira, ator, f.Idade);
                for (var k = 1; k < _opcoes.AmostrasPorTimbre; k++)
                {
                    var semente = sementeMelhor + (k * SaltoSementeTimbre);
                    var amostra = await FalarAsync(texto, destino, null, null, cancellationToken, instrucaoMelhor, semente: semente).ConfigureAwait(false);
                    if (amostra.Length == 0)
                    {
                        continue;
                    }

                    var conferida = await impressao.ImpressaoAsync(amostra, cancellationToken).ConfigureAwait(false);
                    var d = alvo is { } t && conferida.F0 is { } tom && tom > 0 ? Math.Abs(12 * Math.Log2(t / tom)) : 0;
                    var n = NotaVozAtor(conferida, ator, f.Idade);
                    if (AmostraCerta(conferida, f.Feminino) && d <= tomMelhor && n > notaTimbre)
                    {
                        (melhor, sementeMelhor, notaTimbre) = (amostra, semente, n);
                    }
                }
            }

            if (_opcoes.ConverterTimbre == ModoConversaoTimbre.Amostra && f.VozAtor is { } atorAmostra && melhor.Length > 0)
            {
                melhor = await ConversorTimbre().ConverterTimbreAsync(melhor, atorAmostra, _opcoes.ForcaTimbre, cancellationToken).ConfigureAwait(false);
            }

            porFalante[f.Numero] = new Referencia(melhor, texto, sotaque)
            {
                InstrucaoReserva = instrucaoMelhor, SementeReserva = sementeMelhor,
                VozAtor = _opcoes.ConverterTimbre == ModoConversaoTimbre.Falas ? f.VozAtor : null,
            };
        }

        return i => porFalante[rotulos[i]];
    }

    /// <summary>
    /// Voz criada pela instrução. O OmniVoice às vezes cria voz do outro gênero (com "female", 1 de 17 sementes saiu a
    /// 126 Hz): o gênero da amostra é conferido e, se não bater, outra semente. Com o tom a seguir
    /// (<paramref name="alvo"/>, Hz), o nível de tom da instrução sobe ou desce até a amostra ficar a menos de
    /// <see cref="ToleranciaTom"/> semitom dele; fica a mais próxima.
    /// </summary>
    private async Task<(byte[] Wav, string Instrucao, int Semente, double Distancia)> DesenharAsync(
        string texto, string destino, string atributos, double? alvo, int numero, bool feminina, string? entrega, CancellationToken cancellationToken)
    {
        string Com(string a) => EmocaoFalas.Instrucao(ComSotaque(a, Sotaque(destino)), entrega)!;
        var nivel = NivelTomInicial;
        var (melhor, instrucaoMelhor, sementeMelhor, distancia) = (Array.Empty<byte>(), Com(atributos), numero, double.MaxValue);
        for (var tentativa = 0; tentativa < (alvo is null ? TentativasAmostra : TentativasTom); tentativa++)
        {
            var instrucao = Com(alvo is null ? atributos : $"{atributos}, {NiveisTom[nivel]}");
            var semente = numero + (tentativa * 1000);
            var amostra = await FalarAsync(texto, destino, null, null, cancellationToken, instrucao, semente: semente).ConfigureAwait(false);
            var conferida = impressao is null ? null : await impressao.ImpressaoAsync(amostra, cancellationToken).ConfigureAwait(false);
            var certa = AmostraCerta(conferida, feminina);
            var d = alvo is { } t && conferida?.F0 is { } tom && tom > 0 ? 12 * Math.Log2(t / tom) : 0;
            var nota = (certa ? 0 : 100) + Math.Abs(d);
            if (melhor.Length == 0 || nota < distancia)
            {
                (melhor, instrucaoMelhor, sementeMelhor, distancia) = (amostra, instrucao, semente, nota);
            }

            if (certa && (alvo is null || Math.Abs(d) <= ToleranciaTom))
            {
                break;
            }

            if (certa && alvo is not null)
            {
                var proximo = Math.Clamp(nivel + Math.Sign(d), 0, NiveisTom.Length - 1);
                if (proximo == nivel)
                {
                    break;
                }

                nivel = proximo;
            }
        }

        return (melhor, instrucaoMelhor, sementeMelhor, distancia);
    }

    /// <summary>Mantém o fundo separado? <see cref="ModoFundo.Filmes"/>: só faixa com canal central (5.1/7.1).</summary>
    internal bool ManterFundo(InfoMidia info, int faixa) => _opcoes.Fundo switch
    {
        ModoFundo.Sempre => true,
        ModoFundo.Nunca => false,
        _ => info.LayoutsFaixas is { } layouts && faixa < layouts.Count && CanaisAudio.TemCanalCentral(layouts[faixa]),
    };

    /// <summary>Saída padrão: ao lado da original, "nome.dublado.pt.mkv" (mkv fica mkv; outro vídeo vira mp4; áudio, m4a).</summary>
    internal static string NomeSaida(string midia, string destino)
    {
        var ext = Path.GetExtension(midia).ToLowerInvariant();
        var nova = ext switch
        {
            ".mkv" => ".mkv",
            ".mp3" or ".wav" or ".m4a" or ".flac" or ".ogg" or ".opus" or ".aac" or ".wma" => ".m4a",
            _ => ".mp4",
        };
        return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(midia))!, $"{Path.GetFileNameWithoutExtension(midia)}.dublado.{destino}{nova}");
    }

    /// <summary>Faixa de áudio do idioma falado (filme dublado tem "por" e "eng"); sem marcação, a primeira.</summary>
    internal static int Faixa(InfoMidia info, string idioma)
    {
        if (info.IdiomasFaixas is { Count: > 1 } idiomas)
        {
            for (var i = 0; i < idiomas.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(idiomas[i]) && Idiomas.Normalizar(idiomas[i]) == idioma)
                {
                    return i;
                }
            }
        }

        return 0;
    }

    /// <summary>
    /// Junta e revisa as frases (<see cref="RevisaoTraducao"/>): tradução que copiou a seguinte vira uma fala só com as
    /// duas; com outro problema, é traduzida de novo sem as vizinhas.
    /// </summary>
    internal async Task<List<Unidade>> RevisarAsync(
        IReadOnlyList<Frase> frases, string origem, string destino, CancellationToken cancellationToken, IReadOnlySet<int>? daLegenda = null,
        IReadOnlySet<int>? trocas = null, IReadOnlySet<int>? juntas = null)
    {
        var unidades = new List<Unidade>();
        for (var i = 0; i < frases.Count; i++)
        {
            var f = frases[i];
            if (daLegenda?.Contains(i) == true)
            {
                unidades.Add(new Unidade([i], f.Inicio, f.Fim, f.Texto, RevisaoTraducao.ParaFala(
                    _opcoes.Coloquial && destino == Idiomas.Portugues ? RevisaoTraducao.LegendaFalada(f.Traducao!, f.Texto) : f.Traducao!), null) { Palavras = f.Palavras, DaLegenda = true });
                continue;
            }

            if (i > 0 && RevisaoTraducao.RepeticaoInventada(frases[i - 1], f))
            {
                continue;
            }

            var seguinte = i + 1 < frases.Count ? frases[i + 1].Traducao : null;
            var problema = RevisaoTraducao.Problema(f.Texto, f.Traducao, seguinte);
            if (problema == RevisaoTraducao.CopiouSeguinte)
            {
                var s = frases[i + 1];
                unidades.Add(new Unidade([i, i + 1], f.Inicio, s.Fim, $"{f.Texto} {s.Texto}", RevisaoTraducao.ParaFala(f.Traducao!), problema)
                {
                    Palavras = [.. f.Palavras, .. s.Palavras],
                });
                i++;
                continue;
            }

            var texto = f.Traducao ?? string.Empty;
            if (problema is not null && tradutor is not null && !string.IsNullOrWhiteSpace(f.Texto))
            {
                var nova = await tradutor.TraduzirFraseAsync(new PedidoTraducaoFrase(f.Texto, origem, destino, [], []), cancellationToken)
                    .ConfigureAwait(false);
                if (RevisaoTraducao.Problema(f.Texto, nova, null) is null || problema == RevisaoTraducao.Vazia)
                {
                    texto = nova;
                }
                else if (problema == RevisaoTraducao.RespostaModelo)
                {
                    texto = string.Empty; // sem tradução a fala fica sem dublagem, melhor que a voz ler a resposta do modelo
                }
            }

            var pedacos = await TraduzirPorPedacosAsync(i, f, texto, origem, destino, problema, cancellationToken).ConfigureAwait(false);
            if (pedacos is not null)
            {
                unidades.AddRange(pedacos);
            }
            else if (!string.IsNullOrWhiteSpace(texto))
            {
                unidades.Add(new Unidade([i], f.Inicio, f.Fim, f.Texto, RevisaoTraducao.ParaFala(texto), problema) { Palavras = f.Palavras });
            }
        }

        return trocas is not { Count: > 0 } && juntas is not { Count: > 0 } ? unidades : [.. unidades.Select(u => u with
        {
            OutraPessoa = trocas?.Contains(u.Frases[0]) == true && u.Pedaco <= 1,
            MesmaPessoa = juntas?.Contains(u.Frases[0]) == true && u.Pedaco <= 1,
        })];
    }

    /// <summary>
    /// Tradução com menos que esta fração das letras do original, numa frase longa, perdeu conteúdo (no caso medido, 0,1;
    /// uma tradução normal entre inglês e português fica perto de 1).
    /// </summary>
    internal const double TraducaoCurta = 0.4;

    /// <summary>
    /// Frase mais longa que <see cref="OpcoesDublagem.DividirFrasesAcima"/> cuja tradução saiu com menos de
    /// <see cref="TraducaoCurta"/> do tamanho (o reconhecimento juntou várias falas sem pontuação e o tradutor só traduziu o começo: no Malcolm, 22 s de
    /// conversa viraram 2,8 s de voz e 19 s de boca mexendo sem som): é cortada em pedaços nas pausas
    /// (<see cref="DivisaoFrase.Oracoes"/>) e cada pedaço é traduzido sozinho. Nulo = fica como está.
    /// </summary>
    private async Task<List<Unidade>?> TraduzirPorPedacosAsync(
        int indice, Frase f, string texto, string origem, string destino, string? problema, CancellationToken cancellationToken)
    {
        if (tradutor is null || _opcoes.DividirFrasesAcima <= 0 || f.Fim - f.Inicio <= _opcoes.DividirFrasesAcima
            || texto.Count(char.IsLetterOrDigit) >= TraducaoCurta * f.Texto.Count(char.IsLetterOrDigit))
        {
            return null;
        }

        var pedacos = DivisaoFrase.Oracoes(f.Palavras, _opcoes.DividirFrasesAcima);
        if (pedacos.Count < 2)
        {
            return null;
        }

        var unidades = new List<Unidade>(pedacos.Count);
        for (var k = 0; k < pedacos.Count; k++)
        {
            var (de, ate) = pedacos[k];
            var palavras = f.Palavras.Skip(de).Take(ate - de + 1).ToList();
            var original = string.Join(' ', palavras.Select(p => p.Texto.Trim()));
            var traducao = await tradutor.TraduzirFraseAsync(new PedidoTraducaoFrase(original, origem, destino, [], []), cancellationToken)
                .ConfigureAwait(false);
            if (RevisaoTraducao.Problema(original, traducao, null) is null or RevisaoTraducao.Tamanho)
            {
                unidades.Add(new Unidade([indice], palavras[0].Inicio, palavras[^1].Fim, original, RevisaoTraducao.ParaFala(traducao), problema ?? RevisaoTraducao.Tamanho)
                {
                    Palavras = palavras,
                    Pedaco = k + 1,
                });
            }
        }

        return unidades;
    }

    /// <summary>
    /// Frase mais longa que <see cref="OpcoesDublagem.DividirFrasesAcima"/> vira várias falas, cortadas nas vírgulas e
    /// pausas do original (<see cref="DivisaoFrase"/>), com a tradução cortada nas mesmas partes pelo modelo. Se o modelo
    /// reescrever em vez de só cortar, a frase fica inteira.
    /// </summary>
    internal async Task<List<Unidade>> DividirLongasAsync(
        List<Unidade> unidades, string origem, string destino, IProgress<ProgressoProcessamento>? progresso, CancellationToken cancellationToken,
        BocaOriginal? boca = null)
    {
        if (adaptador is null)
        {
            return unidades;
        }

        // Primeiro onde a boca para (também na frase longa: no Malcolm, uma frase de 13 s cortada só nas vírgulas tinha
        // 0,8 s de boca parada no meio de uma parte, e a voz falava por cima); depois, a parte que ainda passa de
        // DividirFrasesAcima é cortada nas vírgulas e, sem elas, entre palavras.
        IReadOnlyList<DivisaoFrase.ParteFrase> PartesDe(Unidade u)
        {
            if (u.Palavras.Count == 0)
            {
                return [];
            }

            IReadOnlyList<DivisaoFrase.ParteFrase> partes = boca is not null && _opcoes.DividirNasPausas > 0
                ? DivisaoFrase.JuntarPausasCurtas(
                    u.Palavras, DivisaoFrase.NasPausas(u.Palavras, boca.Pausas(u.Inicio, u.Fim, _opcoes.DividirNasPausas)), _opcoes.DividirFrasesAcima)
                : [new DivisaoFrase.ParteFrase(0, u.Palavras.Count - 1, null, null)];
            if (_opcoes.DividirFrasesAcima <= 0)
            {
                return partes;
            }

            var saidaPartes = new List<DivisaoFrase.ParteFrase>(partes.Count);
            foreach (var p in partes)
            {
                var inicio = p.Inicio ?? u.Palavras[p.De].Inicio;
                var fim = p.Fim ?? u.Palavras[p.Ate].Fim;
                if (fim - inicio <= _opcoes.DividirFrasesAcima || p.Ate == p.De)
                {
                    saidaPartes.Add(p);
                    continue;
                }

                var palavras = u.Palavras.Skip(p.De).Take(p.Ate - p.De + 1).ToList();
                var dentro = DivisaoFrase.Forcar(
                    palavras, DivisaoFrase.Partes(palavras, _opcoes.TamanhoParte), _opcoes.TamanhoParte, _opcoes.DividirFrasesAcima);
                for (var k = 0; k < dentro.Count; k++)
                {
                    saidaPartes.Add(new DivisaoFrase.ParteFrase(
                        p.De + dentro[k].De, p.De + dentro[k].Ate, k == 0 ? p.Inicio : null, k == dentro.Count - 1 ? p.Fim : null));
                }
            }

            return saidaPartes;
        }

        var saida = new List<Unidade>(unidades.Count);
        var listas = unidades.Select(PartesDe).ToList();
        var longas = listas.Count(p => p.Count > 1);
        var feitas = 0;
        for (var n = 0; n < unidades.Count; n++)
        {
            var u = unidades[n];
            var partes = listas[n];
            if (partes.Count < 2)
            {
                saida.Add(u);
                continue;
            }

            progresso?.Report(new(EtapaProcessamento.AdaptandoTraducao, Math.Round(++feitas * 100.0 / longas, 1)));
            var originais = partes.Select(p => string.Join(' ', u.Palavras.Skip(p.De).Take(p.Ate - p.De + 1).Select(w => w.Texto.Trim())))
                .ToList();
            // Corte na pontuação do original vai na pontuação da tradução, sem modelo; sem ela, o modelo escolhe onde cortar.
            var naPontuacao = DivisaoFrase.NaPontuacao(originais, u.Texto);
            var traduzidas = naPontuacao ?? await adaptador.DividirAsync(new PedidoDividir(originais, u.Texto, origem, destino), cancellationToken)
                .ConfigureAwait(false);
            // O modelo reescreveu em vez de cortar, ou deu a uma parte texto demais ou de menos para o tempo de boca
            // dela: a tradução é repartida na proporção do tempo de cada parte.
            var tempos = partes.Select(p => Math.Max(0.2, (p.Fim ?? u.Palavras[p.Ate].Fim) - (p.Inicio ?? u.Palavras[p.De].Inicio))).ToList();
            if (naPontuacao is null && (traduzidas is null || traduzidas.Count != partes.Count || !DivisaoFrase.MesmasPalavras(u.Texto, traduzidas)
                || !DivisaoFrase.Proporcionada(traduzidas, tempos)))
            {
                traduzidas = DivisaoFrase.Proporcional(u.Texto, tempos);
            }

            if (traduzidas is null)
            {
                saida.Add(u);
                continue;
            }

            traduzidas = DivisaoFrase.SemLigacaoNoFim(traduzidas);

            for (var k = 0; k < partes.Count; k++)
            {
                var (de, ate, inicioPausa, fimPausa) = partes[k];
                var inicio = inicioPausa ?? u.Palavras[de].Inicio;
                saida.Add(u with
                {
                    Inicio = inicio,
                    Fim = Math.Max(inicio + 0.2, fimPausa ?? u.Palavras[ate].Fim),
                    InicioNaPausa = inicioPausa is not null,
                    Original = originais[k],
                    Texto = traduzidas[k].Trim(),
                    Palavras = u.Palavras.Skip(de).Take(ate - de + 1).ToList(),
                    Parte = k + 1,
                });
            }
        }

        return saida;
    }

    private async Task<IReadOnlyList<Frase>> TraduzirFaltantesAsync(
        ResultadoTranscricao transcricao, string destino, IProgress<ProgressoProcessamento>? progresso, CancellationToken cancellationToken)
    {
        if (transcricao.Frases.All(f => !string.IsNullOrWhiteSpace(f.Traducao)))
        {
            return transcricao.Frases;
        }

        var t = tradutor ?? throw new InvalidOperationException(
            "A transcrição não tem tradução e nenhum ITradutor foi registrado. Chame services.AddTranscritorTraducao().");
        progresso?.Report(new(EtapaProcessamento.Traduzindo, 0));
        var traducoes = await t.TraduzirFrasesAsync(
            transcricao.Frases.Select(f => f.Texto).ToList(), transcricao.Arquivo.Idioma, destino,
            new Progress<double>(p => progresso?.Report(new(EtapaProcessamento.Traduzindo, p))), cancellationToken).ConfigureAwait(false);
        return transcricao.Frases.Select((f, i) => string.IsNullOrWhiteSpace(f.Traducao) ? f with { Traducao = traducoes[i] } : f).ToList();
    }

    /// <summary>Menor pedaço que vai sozinho ao separador (segundos); sobra menor que isso entra no pedaço anterior.</summary>
    internal const double ParteFundoMinima = 5;

    /// <summary>
    /// Pedaços do áudio para o separador (início e tamanho, segundos). A sobra curta no fim entra no pedaço anterior: um
    /// vídeo de 600,099 s com pedaços de 600 s deixava um pedaço de 0,099 s, e o separador falhava nele (erro 500).
    /// </summary>
    internal static IReadOnlyList<(double Inicio, double Tamanho)> PartesFundo(double duracao, double parte)
    {
        var partes = new List<(double, double)>();
        for (double inicio = 0; inicio < duracao; inicio += parte)
        {
            var resto = duracao - inicio;
            if (resto < ParteFundoMinima && partes.Count > 0)
            {
                partes[^1] = (partes[^1].Item1, partes[^1].Item2 + resto);
                break;
            }

            partes.Add((inicio, resto < parte + ParteFundoMinima ? resto : parte));
            if (resto < parte + ParteFundoMinima)
            {
                break;
            }
        }

        return partes;
    }

    /// <summary>
    /// Fundo sem a voz (Demucs), em partes, e o espectro da voz original (<see cref="Timbre"/>): a mistura menos o fundo,
    /// nas palavras, sem outra passada do separador. Com <see cref="OpcoesDublagem.ManterSomSemFala"/>, fora das
    /// <paramref name="falas"/> (originais e dubladas) a parte volta a ser a mistura original (<see cref="LimpezaFundo"/>).
    /// </summary>
    private async Task<(IReadOnlyList<string> Partes, double[]? EspectroVoz, double? NivelVoz, double?[]? NiveisCenas, MedidasFalas? Falas, List<RisadaOriginal> Risadas)> SepararFundoAsync(
        string midia, int faixa, double duracao, IReadOnlyList<(double Inicio, double Fim)> palavras,
        IReadOnlyList<(double Inicio, double Fim)> falas, string pasta,
        IProgress<ProgressoProcessamento>? progresso, CancellationToken cancellationToken, List<(double Inicio, double Fim)>? cenas = null,
        List<(double Inicio, double Fim)>? falasDubladas = null, List<(double Inicio, double Fim)>? cantadas = null)
    {
        var risadas = new List<RisadaOriginal>();
        if (separador is null)
        {
            return ([], null, null, null, null, risadas);
        }

        // Com cantadas (não nulo) a dublagem procura as risadas do ator fora das falas (ver DublarAsync).
        var detector = cantadas is not null && falasDubladas is { Count: > 0 } ? Detector : null;

        var espectrosFalas = falasDubladas is null ? null : new double[]?[falasDubladas.Count];
        var quadrosFalas = (falasDubladas ?? []).Select(_ => new List<double>()).ToArray();
        var comTom = falasDubladas is null || !MedirSussurro ? null : new double?[falasDubladas.Count];
        var ar = comTom is null ? null : new double?[comTom.Length];

        var espectros = new List<double[]>();
        var quadrosVoz = new List<double>();
        var quadrosCenas = (cenas ?? []).Select(_ => new List<double>()).ToArray();
        progresso?.Report(new(EtapaProcessamento.SeparandoFundo, 0));
        var parte = opcoesArquivo.Value.SegundosPorParteSeparacao > 0 ? opcoesArquivo.Value.SegundosPorParteSeparacao : 600;
        var partes = new List<string>();
        foreach (var (inicio, tamanho) in PartesFundo(duracao, parte))
        {
            var wav = await ffmpeg.RecortarAsync(midia, faixa, inicio, tamanho, 44100, 2, Path.Combine(pasta, "parte.wav"), cancellationToken)
                .ConfigureAwait(false);
            var arquivo = Path.Combine(pasta, $"fundo{partes.Count:D4}.wav");
            var fundo = await separador.SepararFundoAsync(wav, cancellationToken).ConfigureAwait(false);
            var falasDoFundo = falas;
            if (_opcoes.IgualarTimbre || _opcoes.VolumeDaVozOriginal || espectrosFalas is not null || detector is not null)
            {
                var (vozOriginal, taxaVoz) = Timbre.Diferenca(wav, fundo);
                if (detector is not null)
                {
                    var achadas = RisadasNaParte(detector, vozOriginal, taxaVoz, inicio, falas, falasDubladas!, cantadas!);
                    risadas.AddRange(achadas);
                    falasDoFundo = [.. falas, .. achadas.Select(r => (r.Inicio, r.Fim))];
                }

                var naParte = palavras.Where(p => p.Fim > inicio && p.Inicio < inicio + tamanho).ToList();
                if (_opcoes.IgualarTimbre && Timbre.Espectro(vozOriginal, taxaVoz, naParte.Select(p => (p.Inicio - inicio, p.Fim - inicio))) is { } espectro)
                {
                    espectros.Add(espectro);
                }

                // Cada fala é medida na parte em que começa, só nas palavras dela.
                for (var k = 0; espectrosFalas is not null && k < espectrosFalas.Length; k++)
                {
                    var f = falasDubladas![k];
                    if (f.Inicio >= inicio && f.Inicio < inicio + tamanho)
                    {
                        var daFala = naParte.Where(p => p.Inicio < f.Fim && p.Fim > f.Inicio).ToList();
                        espectrosFalas[k] = Timbre.Espectro(vozOriginal, taxaVoz, daFala.Select(p => (p.Inicio - inicio, p.Fim - inicio)));
                        VozGerada.QuadrosNosTrechos(vozOriginal, taxaVoz, inicio, daFala, quadrosFalas[k]);
                        if (comTom is not null)
                        {
                            (comTom[k], ar![k]) = SussurroNoTrecho(vozOriginal, taxaVoz, f.Inicio - inicio, f.Fim - inicio);
                        }
                    }
                }

                if (_opcoes.VolumeDaVozOriginal)
                {
                    VozGerada.QuadrosNosTrechos(vozOriginal, taxaVoz, inicio, naParte, quadrosVoz);
                    for (var k = 0; k < quadrosCenas.Length; k++)
                    {
                        var c = cenas![k];
                        VozGerada.QuadrosNosTrechos(vozOriginal, taxaVoz, inicio, naParte.Where(p => p.Inicio < c.Fim && p.Fim > c.Inicio), quadrosCenas[k]);
                    }
                }
            }

            if (_opcoes.ReduzirFundoNasPalavras > 0 || _opcoes.PisoFundo is not null || _opcoes.ManterSomSemFala)
            {
                fundo = _opcoes.ManterSomSemFala
                    ? LimpezaFundo.Limpar(fundo, inicio, palavras, _opcoes.ReduzirFundoNasPalavras, _opcoes.PisoFundo, wav, falasDoFundo)
                    : LimpezaFundo.Limpar(fundo, inicio, palavras, _opcoes.ReduzirFundoNasPalavras, _opcoes.PisoFundo);
            }

            await File.WriteAllBytesAsync(arquivo, fundo, cancellationToken).ConfigureAwait(false);
            partes.Add(arquivo);
            progresso?.Report(new(EtapaProcessamento.SeparandoFundo, Math.Min(100, Math.Round((inicio + tamanho) / duracao * 100, 1))));
        }

        await DescarregarAsync(separador, cancellationToken).ConfigureAwait(false);
        return (partes, Timbre.Media(espectros), VozGerada.NivelDosQuadros(quadrosVoz),
            quadrosCenas.Length > 0 ? [.. quadrosCenas.Select(VozGerada.NivelDosQuadros)] : null,
            espectrosFalas is null ? null : new MedidasFalas(espectrosFalas, [.. quadrosFalas.Select(VozGerada.NivelDosQuadros)], comTom, ar), risadas);
    }

    /// <summary>Risada do ator achada na voz separada, fora das falas: o trecho, o som dele e o nível (dB).</summary>
    internal sealed record RisadaOriginal(double Inicio, double Fim, byte[] Wav, double? Nivel, double Probabilidade);

    /// <summary>Risada pronta para a trilha da voz.</summary>
    internal sealed record RisadaGerada(double Inicio, byte[] Wav, RisadaAjuste Ajuste);

    /// <summary>
    /// Risada na trilha (<c>ajustes.json</c>): onde, de qual personagem, a probabilidade do detector, as medidas da do ator
    /// e da escolhida, a semente (nula: ficou a do ator, porque nenhuma gerada saiu) e o ganho aplicado.
    /// </summary>
    internal sealed record RisadaAjuste(
        double Inicio, double Fim, int? Falante, double Probabilidade, Risada.Medida? Original, Risada.Medida? Escolhida, int? Semente, double Ganho);

    /// <summary>
    /// Quadros de voz separada a menos que isto (dB) abaixo da mediana da voz nas falas dubladas da parte não contam como
    /// som de voz. No Malcolm (1:22,6 e 1:39,5) as risadas ficam de 4 a 20 dB abaixo da fala dele.
    /// </summary>
    internal const double SomDeVozAbaixoDb = 20;

    /// <summary>
    /// Som de voz só conta perto de uma fala dublada (segundos), onde se sabe de quem é: as risadas do Malcolm começam 0,1 a
    /// 0,2 s depois da fala; longe das falas o que sobra na voz separada é música e efeito.
    /// </summary>
    internal const double SomDeVozDistancia = 1.5;

    /// <summary>
    /// Duração mínima e máxima (s) de um som de voz: menos é estalo; mais, canto ou fala sem transcrição. Nos 10 min do
    /// Malcolm as risadas têm 0,3 a 1 s; os trechos de 2,1 a 2,7 s fora das falas eram fala de fundo e música.
    /// </summary>
    internal const double SomDeVozMinimo = 0.25, SomDeVozMaximo = 2.0;

    /// <summary>
    /// Trechos de som de voz sem palavra (risada, grito, suspiro) na voz separada de uma parte: quadros de 20 ms acima de
    /// <see cref="SomDeVozAbaixoDb"/> dB abaixo da mediana da voz nas falas dubladas da parte, fora de todas as falas e das
    /// frases cantadas, juntando pausas de até 0,15 s, de <see cref="SomDeVozMinimo"/> a <see cref="SomDeVozMaximo"/> s e a até
    /// <see cref="SomDeVozDistancia"/> s de uma fala dublada. São os candidatos que o detector de risada ouve.
    /// </summary>
    internal static List<(double Inicio, double Fim)> SonsDeVoz(
        ReadOnlySpan<short> voz, int taxa, double inicioParte, IReadOnlyList<(double Inicio, double Fim)> falas,
        IReadOnlyList<(double Inicio, double Fim)> falasDubladas, IReadOnlyList<(double Inicio, double Fim)> cantadas)
    {
        var h = Math.Max(1, (int)(0.02 * taxa));
        var n = voz.Length / h;
        var db = new double[n];
        for (var q = 0; q < n; q++)
        {
            double s = 0;
            for (var k = 0; k < h; k++)
            {
                double a = voz[(q * h) + k];
                s += a * a;
            }

            db[q] = 10 * Math.Log10((s / h / (32768.0 * 32768.0)) + 1e-12);
        }

        double T(int q) => inicioParte + (q * 0.02);
        var nasFalas = Enumerable.Range(0, n).Where(q => falasDubladas.Any(f => T(q) >= f.Inicio && T(q) < f.Fim)).Select(q => db[q]).Order().ToList();
        if (nasFalas.Count < 10)
        {
            return [];
        }

        // Mediana dos quadros com voz (a metade mais forte) nas falas: as pausas dentro delas não puxam para baixo.
        var limiar = nasFalas[nasFalas.Count * 3 / 4] - SomDeVozAbaixoDb;
        bool Livre(double t) => !falas.Any(f => t >= f.Inicio - 0.1 && t < f.Fim + 0.1) && !cantadas.Any(c => t >= c.Inicio && t < c.Fim);
        var trechos = new List<(double Inicio, double Fim)>();
        for (var q = 0; q < n; q++)
        {
            if (db[q] < limiar || !Livre(T(q)))
            {
                continue;
            }

            if (trechos.Count > 0 && T(q) - trechos[^1].Fim <= 0.15)
            {
                trechos[^1] = (trechos[^1].Inicio, T(q) + 0.02);
            }
            else
            {
                trechos.Add((T(q), T(q) + 0.02));
            }
        }

        return [.. trechos.Where(t => t.Fim - t.Inicio >= SomDeVozMinimo && t.Fim - t.Inicio <= SomDeVozMaximo
            && falasDubladas.Any(f => t.Inicio - f.Fim <= SomDeVozDistancia && f.Inicio - t.Fim <= SomDeVozDistancia))];
    }

    /// <summary>Os sons de voz da parte (<see cref="SonsDeVoz"/>) que o detector diz que são risada, com o som e o nível de cada um.</summary>
    internal static List<RisadaOriginal> RisadasNaParte(
        IDetectorRisada detector, short[] voz, int taxa, double inicioParte, IReadOnlyList<(double Inicio, double Fim)> falas,
        IReadOnlyList<(double Inicio, double Fim)> falasDubladas, IReadOnlyList<(double Inicio, double Fim)> cantadas)
    {
        var saida = new List<RisadaOriginal>();
        foreach (var (a, b) in SonsDeVoz(voz, taxa, inicioParte, falas, falasDubladas, cantadas))
        {
            var p = detector.Probabilidade(voz, taxa, a - inicioParte, b - inicioParte);
            if (p < detector.Limiar)
            {
                continue;
            }

            var de = (int)((a - inicioParte) * taxa);
            var trecho = voz.AsSpan(de, Math.Min(voz.Length - de, (int)((b - a) * taxa)));
            saida.Add(new RisadaOriginal(a, b, VozGerada.Escrever(trecho, taxa), VozGerada.Nivel(trecho, taxa), p));
        }

        return saida;
    }

    /// <summary>
    /// Cada risada do ator (<see cref="RisadasNaParte"/>) gerada na voz dublada do personagem da fala dublada mais perto:
    /// "[laughter]" clonando a amostra dele, com a duração ativa medida na risada do ator (<see cref="Risada.Medir"/>), em
    /// <see cref="Risada.Sementes"/> sementes, e fica a mais parecida com a do ator (<see cref="Risada.Distancia"/>: duração,
    /// "ha", parte com tom; o timbre não diz nada numa risada). Entra onde o ator ri, no nível que a risada tinha em relação
    /// às falas originais (a mesma diferença sobre a mediana das falas dubladas), com bordas suaves. Se nenhuma geração sair,
    /// fica a risada do ator, no mesmo nível. Escuta do usuário (2026-12-02, Malcolm E01 1:22 e 1:39): "ficaram ótimas".
    /// </summary>
    internal async Task<List<RisadaGerada>> RisadasAsync(
        List<RisadaOriginal> originais, List<Unidade> unidades, Func<int, Referencia?> referencias, int[]? rotulos, MedidasFalas? medidas,
        byte[][] vozes, string destino, CancellationToken cancellationToken)
    {
        var saida = new List<RisadaGerada>();
        if (originais.Count == 0 || unidades.Count == 0)
        {
            return saida;
        }

        var medianaOriginal = medidas is null ? (double?)null : VozGerada.Mediana(medidas.Niveis);
        var medianaDublada = VozGerada.Mediana(vozes.Select(VozGerada.Nivel));
        foreach (var risada in originais.OrderBy(r => r.Inicio))
        {
            var j = Enumerable.Range(0, unidades.Count)
                .MinBy(i => Math.Max(0, Math.Max(unidades[i].Inicio - risada.Fim, risada.Inicio - unidades[i].Fim)));
            var (amostras, taxa) = VozGerada.Amostras(risada.Wav);
            var original = Risada.Medir(amostras, taxa);
            byte[]? melhor = null;
            Risada.Medida? escolhida = null;
            int? semente = null;
            var menor = double.MaxValue;
            if (original is not null && (FalaDeReferencia(unidades, vozes, rotulos, j, risada.Inicio) ?? referencias(j)) is { Wav.Length: > 0 } referencia)
            {
                for (var s = 0; s < Risada.Sementes; s++)
                {
                    byte[] wav;
                    try
                    {
                        wav = VozGerada.Aparar(await voz.FalarAsync(
                            new PedidoVoz("[laughter]", destino, referencia.Wav, referencia.Texto, Math.Max(Risada.DuracaoMinima, original.Duracao), Sotaque(destino), s),
                            cancellationToken).ConfigureAwait(false));
                    }
                    catch (TranscritorException)
                    {
                        break; // serviço sem a voz: fica a risada do ator
                    }

                    var (g, tg) = VozGerada.Amostras(wav);
                    if (g.Length == 0 || Risada.Medir(g, tg) is not { } m)
                    {
                        continue;
                    }

                    var d = Risada.Distancia(m, original);
                    if (d < menor)
                    {
                        (melhor, escolhida, semente, menor) = (wav, m, s, d);
                    }
                }
            }

            // A risada do ator fica quando nenhuma gerada sai; na taxa da trilha, como as falas.
            var som = melhor ?? VozGerada.Escrever([.. DetectorRisada.Reamostrar(amostras, taxa, TaxaVoz).Select(v => (short)Math.Clamp(v * 32768, short.MinValue, short.MaxValue))], TaxaVoz);
            var alvo = risada.Nivel is { } nivel && medianaOriginal is { } mo ? medianaDublada + (nivel - mo) : medianaDublada - 10;
            var ganho = Math.Min(VozGerada.GanhoMaximo, alvo - (VozGerada.Nivel(som) ?? alvo));
            var pronta = VozGerada.BordasSuaves(VozGerada.Ganho(som, ganho), 0.03);
            saida.Add(new RisadaGerada(
                risada.Inicio, pronta,
                new RisadaAjuste(
                    Math.Round(risada.Inicio, 2), Math.Round(risada.Fim, 2), rotulos?[j], Math.Round(risada.Probabilidade, 3), Arredondar(original),
                    Arredondar(escolhida), semente, Math.Round(ganho, 1))));
        }

        return saida;

        static Risada.Medida? Arredondar(Risada.Medida? m) => m is null ? null : m with { Duracao = Math.Round(m.Duracao, 2), TomParte = Math.Round(m.TomParte, 2) };
    }

    /// <summary>Duração (s) da fala dublada que serve de referência à risada: menos não dá timbre, mais é amostra longa demais.</summary>
    internal const double ReferenciaRisadaMinima = 1.5, ReferenciaRisadaMaxima = 6;

    /// <summary>
    /// A fala dublada do mesmo personagem da fala <paramref name="j"/> (com rótulos; sem eles, qualquer uma) que começa mais
    /// perto da risada, com <see cref="ReferenciaRisadaMinima"/> a <see cref="ReferenciaRisadaMaxima"/> s, já gerada: a
    /// risada clonada da voz falando sai soprada como a do ator; clonada da amostra do personagem saía "cantada" (v33b do
    /// Malcolm: 67–90% com tom, contra 19–54% no ator e 36–48% nos trechos aprovados, que usavam a fala dublada). Nula sem
    /// nenhuma.
    /// </summary>
    internal static Referencia? FalaDeReferencia(List<Unidade> unidades, byte[][] vozes, int[]? rotulos, int j, double inicioRisada)
    {
        var k = Enumerable.Range(0, unidades.Count)
            .Where(i => (rotulos is null || rotulos[i] == rotulos[j]) && vozes[i] is { Length: > 0 }
                && TrilhaVoz.Duracao(vozes[i]) is >= ReferenciaRisadaMinima and <= ReferenciaRisadaMaxima)
            .Select(i => (int?)i)
            .MinBy(i => Math.Abs(unidades[i!.Value].Inicio - inicioRisada));
        return k is { } i ? new Referencia(vozes[i], unidades[i].Texto) : null;
    }

    /// <summary>
    /// Medidas da voz original separada em cada fala dublada: espectro (<see cref="Timbre.Espectro"/>), nível (dB) e, para
    /// achar o sussurro do ator, fração com tom e ar (<see cref="SussurroNoTrecho"/>; nulos sem as opções que o usam).
    /// </summary>
    internal sealed record MedidasFalas(double[]?[] Espectros, double?[] Niveis, double?[]? ComTom = null, double?[]? Ar = null);

    /// <summary>O que cada personagem recebeu: ganho por banda do timbre (dB, nulo sem) e de volume (dB, nulo sem).</summary>
    internal sealed record AjustePersonagem(double[]? Timbre, double? Volume)
    {
        /// <summary>Cortes do aparelho (telefone, computador) aplicados na voz dele; nulo sem aparelho.</summary>
        public AparelhoPersonagem? Aparelho { get; init; }
    }

    /// <summary>Cortes (Hz) do filtro de aparelho de um personagem: a mediana dos estimados nas falas dele.</summary>
    internal sealed record AparelhoPersonagem(double CorteBaixo, double CorteAlto);

    /// <summary>Ganho de volume (dB) que uma cena recebeu (<see cref="OpcoesDublagem.VolumePorCena"/>).</summary>
    internal sealed record AjusteCena(double Inicio, double Fim, double Ganho);

    /// <summary>O que a dublagem ajustou por personagem e por cena (<c>&lt;saída&gt;.ajustes.json</c>).</summary>
    internal sealed record Ajustes(Dictionary<string, AjustePersonagem> Personagens, List<AjusteCena> Cenas)
    {
        /// <summary>Risadas do ator geradas na voz dublada (<see cref="RisadasAsync"/>); nulo sem nenhuma.</summary>
        public List<RisadaAjuste>? Risadas { get; init; }

        /// <summary>Falas ditas por cima de outra (<see cref="OpcoesDublagem.FalasPorCima"/>); nulo sem nenhuma.</summary>
        public List<PorCimaAjuste>? PorCima { get; init; }

        /// <summary>Falas cuja voz acaba antes da boca e o que o alongamento decidiu em cada uma; nulo sem nenhuma.</summary>
        public List<AdaptacaoAjuste>? Adaptacoes { get; init; }

        /// <summary>O que a revisão de naturalidade mudou ou tentou (<see cref="OpcoesDublagem.RevisarNaturalidade"/>); nulo sem nada.</summary>
        public List<NaturalAjuste>? Naturais { get; init; }
    }

    /// <summary>Fala que a revisão de naturalidade olhou de perto: o texto de antes, o proposto e o que foi decidido.</summary>
    internal sealed record NaturalAjuste(double Inicio, string De, string Para, string Decisao);

    /// <summary>
    /// Fala cuja voz natural acaba antes da boca (<c>ajustes.json</c>): a razão voz ÷ boca, o que o alongamento decidiu e
    /// por quê, as versões longas pedidas (com a recusa de cada uma) e a razão da alongada. Na v34 do Malcolm a Kelly
    /// (2:54) acabava 0,6 s antes da boca e o relatório não dizia se o alongamento tinha sido tentado.
    /// </summary>
    internal sealed record AdaptacaoAjuste(double Inicio, double Fim, string Texto, double Razao, string Decisao)
    {
        /// <summary>Versões longas devolvidas pelo modelo, na ordem, com "aceita" ou o motivo da recusa.</summary>
        public List<string>? Tentativas { get; init; }

        /// <summary>Voz alongada ÷ boca; nula sem alongada.</summary>
        public double? RazaoAlongada { get; init; }

        /// <summary>Por que a fala foi mandada encurtar (nulo quando não foi).</summary>
        public GatilhoEncurtar? Gatilho { get; init; }
    }

    /// <summary>
    /// Por que a completa foi mandada encurtar, para conferir depois sem refazer a conta (na escuta do Derry, 2026-12-12,
    /// não dava para saber se foi a velocidade ou as sílabas por segundo).
    /// </summary>
    /// <param name="Motivo">"velocidade" (passa de <see cref="OpcoesDublagem.AceleracaoLimite"/>, ou da máxima na fala curta) ou "sílabas" (passa de <see cref="OpcoesDublagem.SilabasPorSegundoMaximas"/>).</param>
    /// <param name="Duracao">Duração natural da voz da completa (s).</param>
    /// <param name="Tempo">Tempo disponível (s).</param>
    /// <param name="Aceleracao">Duração ÷ tempo.</param>
    /// <param name="SilabasPorSegundo">Sílabas por segundo da completa encaixada.</param>
    internal sealed record GatilhoEncurtar(string Motivo, double Duracao, double Tempo, double Aceleracao, double SilabasPorSegundo);

    /// <summary>Maior correção de volume de um personagem em relação ao filme (dB).</summary>
    internal const double VolumePersonagemMaximo = 6;

    /// <summary>
    /// Ganho de volume de cada personagem (<see cref="OpcoesDublagem.VolumePorPersonagem"/>): a mediana da diferença
    /// original − dublada nas falas dele menos a mediana do filme, até ±<see cref="VolumePersonagemMaximo"/> dB, só com
    /// <see cref="Timbre.VozMinimaPersonagem"/> s de fala medida. Na v28c, com o volume por cena, o homem da videochamada
    /// seguia 7 dB acima do original e a família 8 dB abaixo, na mesma cena (as falas se alternam sem pausa de 1 s).
    /// </summary>
    internal static Dictionary<int, double> VolumesPorPersonagem(double?[] originais, double?[] dubladas, double[] duracoes, int[] rotulos)
    {
        var diferencas = originais.Zip(dubladas, (o, d) => o is { } a && d is { } b ? a - b : (double?)null).ToArray();
        var medidas = Enumerable.Range(0, rotulos.Length).Where(i => diferencas[i] is not null).ToList();
        if (medidas.Count == 0)
        {
            return new Dictionary<int, double>();
        }

        var filme = VozGerada.Mediana(medidas.Select(i => diferencas[i]));
        return medidas.GroupBy(i => rotulos[i])
            .Where(g => g.Sum(i => duracoes[i]) >= Timbre.VozMinimaPersonagem)
            .Select(g => (g.Key, Ganho: Math.Round(Math.Clamp(VozGerada.Mediana(g.Select(i => diferencas[i])) - filme, -VolumePersonagemMaximo, VolumePersonagemMaximo), 1)))
            .Where(p => Math.Abs(p.Ganho) >= 0.5)
            .ToDictionary(p => p.Key, p => p.Ganho);
    }

    /// <summary>
    /// Filtro de cada personagem (<see cref="OpcoesDublagem.TimbrePorPersonagem"/>, <see cref="Timbre.PorPersonagem"/>): a voz
    /// original separada de cada fala contra a voz gerada dela, antes do ritmo e do tom. A equalização do filme
    /// (<see cref="OpcoesDublagem.IgualarTimbre"/>) mede a trilha depois disto e corrige só o que sobrar na média.
    /// </summary>
    internal static Dictionary<int, double[]> TimbresPorPersonagem(double[]?[] espectrosOriginais, byte[][] vozes, List<Unidade> unidades, int[] rotulos)
    {
        var dubladas = vozes.Select(v =>
        {
            var (amostras, taxa) = VozGerada.Amostras(v);
            return Timbre.Espectro(amostras, taxa, [(0, amostras.Length / (double)taxa)]);
        }).ToArray();
        return Timbre.PorPersonagem(espectrosOriginais, dubladas, [.. unidades.Select(u => u.Fim - u.Inicio)], rotulos);
    }

    /// <summary>Referência de voz de cada fala (WAV 24 kHz mono e o que se diz nela).</summary>
    private async Task<Func<int, Referencia?>> ReferenciasAsync(
        PedidoDublagem pedido, List<Unidade> unidades, int faixa, string destino, ModoVoz modo, string pasta, CancellationToken cancellationToken)
    {
        if (pedido.ReferenciaVoz is not null)
        {
            var fixa = new Referencia(await File.ReadAllBytesAsync(pedido.ReferenciaVoz, cancellationToken).ConfigureAwait(false), pedido.TextoReferencia);
            return _ => fixa;
        }

        var temporario = Path.Combine(pasta, "ref.wav");
        if (modo == ModoVoz.Instrucao)
        {
            var soInstrucao = new Referencia([], null, InstrucaoVoz(destino));
            return _ => soInstrucao;
        }

        if (modo == ModoVoz.Desenhada)
        {
            var texto = AmostraVoz(destino);
            var amostra = await FalarAsync(texto, destino, null, null, cancellationToken, InstrucaoVoz(destino)).ConfigureAwait(false);
            var desenhada = new Referencia(amostra, texto, SotaqueDe(InstrucaoVoz(destino)));
            return _ => desenhada;
        }

        if (modo == ModoVoz.PorFrase)
        {
            var porFrase = new Referencia[unidades.Count];
            for (var i = 0; i < unidades.Count; i++)
            {
                var u = unidades[i];
                porFrase[i] = new Referencia(
                    await ffmpeg.RecortarAsync(pedido.Midia, faixa, u.Inicio, Math.Min(10, u.Fim - u.Inicio), TaxaVoz, 1, temporario, cancellationToken)
                        .ConfigureAwait(false),
                    u.Fim - u.Inicio <= 10 ? u.Original : null);
            }

            return i => porFrase[i];
        }

        var escolhida = EscolherReferencia(pedido.Transcricao.Frases);
        if (escolhida is null)
        {
            return _ => null;
        }

        var unica = new Referencia(
            await ffmpeg.RecortarAsync(pedido.Midia, faixa, escolhida.Inicio, escolhida.Fim - escolhida.Inicio, TaxaVoz, 1, temporario, cancellationToken)
                .ConfigureAwait(false),
            escolhida.Texto);
        return _ => unica;
    }

    /// <summary>
    /// Trecho para clonar a voz (modo <see cref="ModoVoz.Fixa"/>): a frase de 4 a 10 s com maior confiança média das
    /// palavras (o OmniVoice recomenda 3 a 10 s); sem nenhuma assim, a mais longa até 10 s com 2 s ou mais.
    /// </summary>
    internal static Frase? EscolherReferencia(IReadOnlyList<Frase> frases)
    {
        static double Confianca(Frase f) =>
            f.Palavras.Count == 0 ? 0 : f.Palavras.Average(p => p.Confianca ?? 0.5);

        return frases.Where(f => f.Fim - f.Inicio is >= 4 and <= 10).OrderByDescending(Confianca).FirstOrDefault()
            ?? frases.Where(f => f.Fim - f.Inicio is >= 2 and <= 10).OrderByDescending(f => f.Fim - f.Inicio).FirstOrDefault();
    }

    /// <summary>
    /// A emoção e a curva do ator só acompanham a fala clonada: o adaptador foi treinado com uma referência da mesma voz.
    /// </summary>
    private static (string? Instrucao, CurvaAtuacao? Curva) Atuacao(Unidade u, Referencia? referencia) => referencia is { Wav.Length: > 0 }
        ? (u.Emocao is { } emocao ? EmocaoFalas.Instrucao(referencia.Instrucao, emocao) : null,
            u.CurvaAtor is { } curva ? CurvaAtor.ParaTexto(curva, u.Texto, u.Original) : null)
        : (null, null);

    /// <summary>Até quantas palavras a fala é ouvida antes de a voz ser escolhida (<see cref="OuvirCurtasAsync"/>).</summary>
    internal const int PalavrasOuvidas = 2;

    /// <summary>
    /// Ouve a voz escolhida das falas de uma ou duas palavras e, se ela não diz o texto, fica com a primeira das outras sementes
    /// que diz. A escolha é pelo timbre, e nas falas curtas o gerador troca a palavra: de 6 vozes de "Senta." no Derry, 3 diziam
    /// "Sempre.", e as duas rodadas ficavam com uma delas (2026-12-17). Sem nenhuma que diga, nada muda.
    /// </summary>
    internal async Task OuvirCurtasAsync(
        List<Unidade> unidades, Func<int, Referencia?> referencias, byte[][] vozes, string destino, string pasta, CancellationToken cancellationToken)
    {
        if (!_opcoes.OuvirFalasCurtas || transcricao is null || impressao is null || _opcoes.SementesPorFala <= 1)
        {
            return;
        }

        var curtas = Enumerable.Range(0, unidades.Count).Where(i => vozes[i].Length > 0 && !unidades[i].Sussurrada
            && RevisaoTraducao.Palavras(unidades[i].Texto).Count is > 0 and <= PalavrasOuvidas
            && referencias(i) is { Wav.Length: > 0, VozAtor: null }).ToList();
        if (curtas.Count == 0)
        {
            return;
        }

        await DescarregarAsync(voz, cancellationToken).ConfigureAwait(false);
        var arquivo = Path.Combine(pasta, "ouvir.wav");
        async Task<bool> DizAsync(byte[] wav, string texto)
        {
            await File.WriteAllBytesAsync(arquivo, AvaliacaoDublagem.ComFolga(wav), cancellationToken).ConfigureAwait(false);
            var bruta = await transcricao.TranscreverAsync(arquivo, destino, cancellationToken).ConfigureAwait(false);
            return CriterioAvaliacao.MesmoSom(string.Join(' ', bruta.Segmentos.Select(s => s.Texto.Trim())), texto);
        }

        try
        {
            foreach (var i in curtas)
            {
                var (u, referencia) = (unidades[i], referencias(i)!);
                if (await DizAsync(vozes[i], u.Texto).ConfigureAwait(false))
                {
                    continue;
                }

                var (instrucao, curva) = Atuacao(u, referencia);
                for (var k = 0; k < _opcoes.SementesPorFala; k++)
                {
                    // As outras sementes já estão no cache: a escolha pelo timbre gerou todas.
                    var outra = await FalarAsync(
                        u.Texto, destino, referencia, null, cancellationToken, instrucao, k == 0 ? u.Semente : (u.Semente ?? 0) + k, curva).ConfigureAwait(false);
                    if (outra.Length > 0 && !outra.AsSpan().SequenceEqual(vozes[i]) && await DizAsync(outra, u.Texto).ConfigureAwait(false))
                    {
                        vozes[i] = outra;
                        break;
                    }
                }
            }
        }
        catch (ServicoIndisponivelException)
        {
            // Sem o Whisper, fica a escolha pelo timbre.
        }
        finally
        {
            await DescarregarAsync(transcricao, cancellationToken).ConfigureAwait(false);
        }
    }

    internal async Task GerarNaturaisAsync(
        List<Unidade> unidades, Func<int, Referencia?> referencias, byte[][] vozes, string destino,
        IProgress<ProgressoProcessamento>? progresso, int passada, CancellationToken cancellationToken, IReadOnlyList<int>? so = null)
    {
        var indices = so ?? Enumerable.Range(0, unidades.Count).ToList();
        for (var n = 0; n < indices.Count; n++)
        {
            var i = indices[n];
            var referencia = referencias(i);
            var (instrucao, curva) = Atuacao(unidades[i], referencia);
            // O ator sussurra: a mesma voz, sussurrando (o adaptador não obedece à etiqueta "whisper").
            var sussurro = unidades[i].Sussurrada && referencia is { Wav.Length: > 0 } normal
                ? await SussurradaAsync(normal, destino, cancellationToken).ConfigureAwait(false)
                : null;

            vozes[i] = sussurro is not null
                ? await FalarSussurradaAsync(unidades[i].Texto, destino, sussurro, instrucao, unidades[i].Semente, cancellationToken).ConfigureAwait(false)
                : await FalarMelhorTimbreAsync(
                    unidades[i].Texto, destino, referencia, instrucao, cancellationToken, unidades[i].Semente, unidades[i].FaixaTomAtor, curva)
                .ConfigureAwait(false);
            if (referencia?.VozAtor is { } ator && vozes[i].Length > 0)
            {
                vozes[i] = await ConversorTimbre().ConverterTimbreAsync(vozes[i], ator, _opcoes.ForcaTimbre, cancellationToken).ConfigureAwait(false);
            }
            if (passada == 0)
            {
                progresso?.Report(new(EtapaProcessamento.GerandoVoz, Math.Round((n + 1) * 100.0 / indices.Count, 1)));
            }
        }
    }

    /// <summary>Fala dita por cima de outra (<c>ajustes.json</c>): onde, o texto, o personagem e o ritmo.</summary>
    internal sealed record PorCimaAjuste(double Inicio, double Fim, string Texto, int Falante, double Aceleracao);

    /// <summary>Distância máxima (segundos) até a última fala de quem interrompe: mais longe, não se sabe quem é.</summary>
    internal const double DistanciaPorCima = 10;

    /// <summary>
    /// Voz das falas que só a legenda tem, ditas por cima da frase de outra pessoa (<see cref="TraducaoLegenda.Resultado.PorCima"/>):
    /// "Só representei a mim mesmo." e "E fiz o bem.", do Superman por baixo da Lois (3:08), que a dublagem profissional também faz. Quem
    /// diz é a outra pessoa da conversa, a última que falou antes; o volume é o das outras falas dela.
    /// </summary>
    private async Task<List<(byte[] Wav, PorCimaAjuste Ajuste)>> PorCimaAsync(
        IReadOnlyList<TraducaoLegenda.Sentenca> falas, List<Unidade> unidades, byte[][] vozes, int[] rotulos, Dictionary<int, double> volumes,
        Func<int, Referencia?> referencias, string destino, string pasta, CancellationToken cancellationToken)
    {
        var saida = new List<(byte[], PorCimaAjuste)>();
        (int Fala, double Fim)? ultima = null;
        foreach (var f in falas)
        {
            if (QuemInterrompe(unidades, rotulos, f.Inicio, ultima) is not { } j || referencias(j) is not { Wav.Length: > 0 } referencia)
            {
                continue;
            }

            var texto = RevisaoTraducao.ParaFala(_opcoes.Coloquial && destino == Idiomas.Portugues ? RevisaoTraducao.LegendaFalada(f.Texto) : f.Texto);
            var wav = await FalarMelhorTimbreAsync(texto, destino, referencia, null, cancellationToken).ConfigureAwait(false);
            if (wav.Length == 0 || VozGerada.Nivel(wav) is not { } nivel)
            {
                continue;
            }

            var ritmo = Math.Min(_opcoes.AceleracaoMaxima, VozGerada.DuracaoAudivel(wav) / Math.Max(0.3, f.Fim - f.Inicio));
            if (ritmo > EncaixeTempo.Tolerancia)
            {
                wav = await ffmpeg.MudarRitmoAsync(wav, ritmo, pasta, cancellationToken).ConfigureAwait(false);
            }

            var mediana = VozGerada.Mediana(vozes.Where((_, i) => rotulos[i] == rotulos[j]).Select(VozGerada.Nivel));
            ultima = (j, f.Inicio + TrilhaVoz.Duracao(wav));
            saida.Add((
                VozGerada.Ganho(wav, mediana - nivel + volumes.GetValueOrDefault(rotulos[j])),
                new(Math.Round(f.Inicio, 3), Math.Round(f.Inicio + TrilhaVoz.Duracao(wav), 3), texto, rotulos[j], Math.Round(Math.Max(1, ritmo), 3))));
        }

        return saida;
    }

    /// <summary>
    /// A última fala, antes de <paramref name="inicio"/>, de quem não está falando nele; nulo se não há uma perto. Quem acabou de
    /// interromper a mesma pessoa (<paramref name="ultima"/>) também conta como perto: "E fiz o bem." vem 5 s depois de "Só representei
    /// a mim mesmo.", mas mais de 10 s depois da última fala inteira do Superman.
    /// </summary>
    internal static int? QuemInterrompe(IReadOnlyList<Unidade> unidades, int[] rotulos, double inicio, (int Fala, double Fim)? ultima = null)
    {
        var falando = Enumerable.Range(0, unidades.Count).LastOrDefault(i => unidades[i].Inicio <= inicio, -1);
        var outra = falando < 0 ? -1 : Enumerable.Range(0, falando).LastOrDefault(i => rotulos[i] != rotulos[falando], -1);
        return outra >= 0 && (inicio - unidades[outra].Fim <= DistanciaPorCima
            || (ultima is { } u && u.Fala == outra && inicio - u.Fim <= DistanciaPorCima)) ? outra : null;
    }

    /// <summary>
    /// A fala que ainda seria cortada antes da de outra pessoa é de quem foi interrompido: diz só as palavras inteiras que cabem
    /// (<see cref="RevisaoTraducao.Interrompida"/>), em vez de parar no meio de uma. No Superman (0:07), com 0,36 s antes de
    /// a Lois entrar, "Não sei se é crítica." saía "Não s-"; agora é "Não sei.". Verdadeiro se alguma mudou.
    /// </summary>
    private async Task<bool> InterromperAsync(
        List<Unidade> unidades, byte[][] vozes, IReadOnlyList<Encaixe> encaixes, int[] rotulos, Func<int, Referencia?> referencias,
        string destino, CancellationToken cancellationToken)
    {
        var mudou = false;
        for (var i = 0; i < unidades.Count; i++)
        {
            var e = encaixes[i];
            if (!e.Cortada || e.DuracaoGerada <= 0 || i + 1 >= unidades.Count || rotulos[i] == rotulos[i + 1]
                || RevisaoTraducao.Interrompida(unidades[i].Texto, e.Duracao / e.DuracaoGerada) is not { } curta)
            {
                continue;
            }

            var (antes, voz) = (unidades[i], vozes[i]);
            unidades[i] = antes with { Texto = curta, Encurtada = true, Alongada = false, Completa = antes.Completa ?? antes.Texto };
            await GerarNaturaisAsync(unidades, referencias, vozes, destino, null, 1, cancellationToken, [i]).ConfigureAwait(false);
            if (VozGerada.DuracaoAudivel(vozes[i]) is var nova && nova > 0 && nova < VozGerada.DuracaoAudivel(voz))
            {
                mudou = true;
                continue;
            }

            (unidades[i], vozes[i]) = (antes, voz);
        }

        return mudou;
    }

    /// <summary>
    /// Falas que não cabem no tempo da boca nem acelerando até <see cref="OpcoesDublagem.AceleracaoLimite"/>. Com
    /// <see cref="OpcoesDublagem.AceleracaoMaxima"/> (1,15) no lugar, 104 de 230 falas do Malcolm eram encurtadas e 44
    /// delas acabavam mais lentas que o natural: palavras tiradas à toa ("Trauma averted." → "Evitada.", "You want to know
    /// how I did it?" → "Como fiz?"), que o usuário ouviu como palavras comidas.
    /// </summary>
    private List<int> Encurtaveis(List<Unidade> unidades, byte[][] vozes, double duracaoTotal)
    {
        if (!_opcoes.Encurtar || adaptador is null)
        {
            return [];
        }

        var lista = new List<int>();
        for (var i = 0; i < unidades.Count; i++)
        {
            if (unidades[i].SemAdaptar)
            {
                continue;
            }

            // Fala curta (Kelly e a videochamada no Malcolm): na boca, sem passar de AceleracaoMaxima.
            var duracao = VozGerada.DuracaoAudivel(vozes[i]);
            var tempo = Curta(unidades[i]) ? Boca(unidades, i, duracaoTotal) : TempoSemEncurtar(unidades, i, duracaoTotal);
            var porTempo = duracao / (tempo * (Curta(unidades[i]) ? _opcoes.AceleracaoMaxima : _opcoes.AceleracaoLimite));
            var porSilabas = ExcessoDeSilabas(unidades[i].Texto, duracao, tempo, _opcoes.SilabasPorSegundoMaximas, _opcoes.DesaceleracaoMaxima);
            var excesso = Math.Max(porTempo, porSilabas);
            if (excesso > (unidades[i].DaLegenda ? FolgaDaLegenda : 1))
            {
                unidades[i] = unidades[i] with
                {
                    Excesso = excesso,
                    Gatilho = new GatilhoEncurtar(
                        porTempo >= porSilabas ? "velocidade" : "sílabas", Math.Round(duracao, 3), Math.Round(tempo, 3),
                        Math.Round(duracao / tempo, 3), Math.Round(CriterioAvaliacao.Silabas(unidades[i].Texto) / Math.Min(duracao, tempo), 2)),
                };
                lista.Add(i);
            }
        }

        return lista;
    }

    /// <summary>
    /// Excesso até o qual a fala da legenda fica inteira: por 1% a 6% a mais, "Não é, não!" virava "Não, não!", "Vamos, temos que
    /// ir!", "Anda, vamos!" e "Principalmente comer.", "Foco em comer." (Derry, 2026-12-17).
    /// </summary>
    internal const double FolgaDaLegenda = 1.06;

    /// <summary>
    /// Quanto a fala passa de <paramref name="maximas"/> sílabas por segundo depois do encaixe (1 = no limite; 0 sem limite):
    /// a voz que cabe acelerando até <see cref="OpcoesDublagem.AceleracaoLimite"/> ainda pode sair atropelada, se já era
    /// rápida. Encaixada, ela dura o tempo disponível ou, se sobra tempo, a duração no ritmo mais lento permitido
    /// (<paramref name="desaceleracao"/>): "Posso te entregar mais rápido que os outros." tinha 1,75 s de voz para 2,75 s de
    /// tempo e virava "Entrego mais rápido que os outros.", que soa como propaganda de frete (Derry, 9:51).
    /// </summary>
    internal static double ExcessoDeSilabas(string texto, double duracao, double tempo, double? maximas, double desaceleracao = 1)
    {
        if (maximas is not { } max || max <= 0 || duracao <= 0 || tempo <= 0)
        {
            return 0;
        }

        return CriterioAvaliacao.Silabas(texto) / Math.Min(duracao / (desaceleracao > 0 ? desaceleracao : 1), tempo) / max;
    }

    /// <summary>
    /// Tempo da boca: do início ao fim da fala original (sem passar do início da seguinte). A tradução é encurtada para
    /// caber nele, não até a fala seguinte: no Malcolm, medindo até a seguinte, 80 de 223 falas terminavam depois da boca.
    /// </summary>
    /// <summary>Quanto a fala completa pode passar do fim da boca, se a seguinte ainda não começou, antes de ser encurtada (s).</summary>
    internal const double PassarDaBocaSemEncurtar = 0.4;

    /// <summary>
    /// Tempo que a fala completa pode usar antes de ser encurtada: o da boca mais até
    /// <see cref="PassarDaBocaSemEncurtar"/>, sem chegar na fala seguinte. No Malcolm, "You want to know how I did it?" tem
    /// 0,77 s de boca e 1 s de silêncio depois; medida só pela boca, virava "Como fiz?" e ficava 25% mais lenta.
    /// </summary>
    private double TempoSemEncurtar(List<Unidade> unidades, int i, double duracaoTotal)
    {
        var seguinte = i + 1 < unidades.Count ? unidades[i + 1].Inicio : Math.Max(duracaoTotal, unidades[i].Fim);
        return Math.Max(Boca(unidades, i, duracaoTotal), Math.Min(seguinte, unidades[i].Fim + _opcoes.FolgaFim + PassarDaBocaSemEncurtar) - unidades[i].Inicio);
    }

    /// <summary>A fala tem boca original curta (<see cref="OpcoesDublagem.FalaCurta"/>) e não pode passar dela correndo.</summary>
    private bool Curta(Unidade u) => _opcoes.FalaCurta is { } curta && u.Fim - u.Inicio <= curta;

    private double Boca(List<Unidade> unidades, int i, double duracaoTotal) =>
        Math.Max(0.3, Math.Min(unidades[i].Fim + _opcoes.FolgaFim, i + 1 < unidades.Count ? unidades[i + 1].Inicio : Math.Max(duracaoTotal, unidades[i].Fim))
            - unidades[i].Inicio);

    /// <summary>Novas tentativas de alongar depois de uma versão recusada, cada uma com uma palavra nova a menos.</summary>
    internal const int TentativasAlongar = 2;

    /// <summary>Maior fator de aumento pedido ao alongar uma tradução (2 = o dobro do tamanho).</summary>
    internal const double AlongamentoMaximo = 2;

    /// <summary>
    /// Falas que, mesmo no ritmo mais lento (<see cref="OpcoesDublagem.DesaceleracaoMaxima"/>), terminam antes de a boca
    /// fechar. Fala de uma palavra não entra: costuma ser pedaço de frase ("Eles", de "Do... them want to come?"), e o
    /// modelo a completava com sentido novo ("Eles fizeram, então.").
    /// </summary>
    private List<int> Alongaveis(
        List<Unidade> unidades, byte[][] vozes, double duracaoTotal, SortedDictionary<int, AdaptacaoAjuste>? registro = null, HashSet<int>? encurtadas = null)
    {
        var lista = new List<int>();
        for (var i = 0; i < unidades.Count; i++)
        {
            if (encurtadas?.Contains(i) == true)
            {
                continue;
            }

            var razao = VozGerada.DuracaoAudivel(vozes[i]) / Boca(unidades, i, duracaoTotal);
            if (razao >= 1)
            {
                continue;
            }

            var motivo = !_opcoes.Alongar || adaptador is null ? "alongar desligado"
                : unidades[i].SemAdaptar ? "sem adaptar (avaliação anterior)"
                : razao >= _opcoes.DesaceleracaoMaxima ? $"cabe no ritmo lento (razão ≥ {_opcoes.DesaceleracaoMaxima.ToString(CultureInfo.InvariantCulture)})"
                : RevisaoTraducao.Palavras(unidades[i].Texto).Count < 2 ? "uma palavra só"
                : VozGerada.SemFala(vozes[i], unidades[i].Texto) ? "voz sem fala"
                : null;
            registro?.Add(i, new AdaptacaoAjuste(
                Math.Round(unidades[i].Inicio, 3), Math.Round(unidades[i].Fim, 3), unidades[i].Texto, Math.Round(razao, 3), motivo ?? "alongar pedido"));
            if (motivo is null)
            {
                unidades[i] = unidades[i] with { Excesso = razao };
                lista.Add(i);
            }
        }

        return lista;
    }

    private async Task AlongarAsync(
        List<Unidade> unidades, List<int> indices, string origem, string destino, IProgress<ProgressoProcessamento>? progresso,
        CancellationToken cancellationToken, SortedDictionary<int, AdaptacaoAjuste>? registro = null)
    {
        var aceitas = new List<int>();
        for (var n = 0; n < indices.Count; n++)
        {
            var i = indices[n];
            var u = unidades[i];

            // Mira 95% do tempo da boca no ritmo natural; o resto o ritmo acerta.
            var fator = Math.Min(AlongamentoMaximo, 0.95 / Math.Max(u.Excesso, 0.01));
            var alvo = Math.Max(1, (int)Math.Round(RevisaoTraducao.Palavras(u.Texto).Count * (fator - 1)));

            // "Olha... Tá sendo desonesta." → "Olha, você está sendo desonesta, Lois." era recusada pelo "está" (Superman, 2:16).
            string Falada(string? texto) => RevisaoTraducao.ParaFala(
                _opcoes.Coloquial && destino == Idiomas.Portugues ? RevisaoTraducao.LegendaFalada(texto ?? string.Empty) : texto ?? string.Empty);
            var minimo = Math.Max(1, (int)Math.Round(alvo * 0.7));
            var maximo = Math.Max(2, (int)Math.Round(alvo * 1.3));
            var longa = await adaptador!.AlongarAsync(new PedidoAlongar(u.Original, u.Texto, origem, destino, minimo, maximo), cancellationToken)
                .ConfigureAwait(false);
            longa = Falada(longa);
            var tentativas = new List<string> { Tentativa(u, longa, maximo) };
            // Recusada (em 0:36 do Malcolm, pedindo 4 a 6 palavras: "…e tirar esse bebê, então."), pede de novo com uma
            // palavra a menos: em 3 rodadas, 1 ou 2 tentativas deram "…e tirar esse bebê daqui.". Sem nova tentativa a voz
            // acabava 1,3 s antes da boca da mãe; citando a resposta recusada no pedido, o modelo a repetia nas 3 rodadas.
            for (var tentativa = 1; tentativa <= TentativasAlongar && !AceitarLonga(u.Original, u.Texto, longa, maximo)
                && !string.IsNullOrWhiteSpace(longa) && longa.Trim() != u.Texto.Trim() && minimo > 1; tentativa++)
            {
                (minimo, maximo) = (minimo - 1, Math.Max(2, maximo - 1));
                longa = await adaptador.AlongarAsync(new PedidoAlongar(u.Original, u.Texto, origem, destino, minimo, maximo), cancellationToken)
                    .ConfigureAwait(false);
                longa = Falada(longa);
                tentativas.Add(Tentativa(u, longa, maximo));
            }

            var aceita = AceitarLonga(u.Original, u.Texto, longa, maximo);
            if (aceita)
            {
                unidades[i] = u with { Texto = longa, Alongada = true, Completa = u.Texto };
                aceitas.Add(i);
            }

            if (registro is not null && registro.TryGetValue(i, out var r))
            {
                registro[i] = r with { Decisao = aceita ? "alongada" : "todas as longas recusadas", Tentativas = tentativas };
            }

            progresso?.Report(new(EtapaProcessamento.AdaptandoTraducao, Math.Round((n + 1) * 100.0 / indices.Count, 1)));
        }

        indices.Clear();
        indices.AddRange(aceitas);
    }

    /// <summary>Versão longa devolvida e o que <see cref="AceitarLonga"/> achou dela, para o <c>ajustes.json</c>.</summary>
    private static string Tentativa(Unidade u, string longa, int maximo) =>
        $"{longa} → {(AceitarLonga(u.Original, u.Texto, longa, maximo) ? "aceita" : MotivoRecusa(u.Original, u.Texto, longa, maximo))}";

    /// <summary>Primeiro motivo pelo qual <see cref="AceitarLonga"/> recusa a versão longa (na ordem em que ela confere).</summary>
    internal static string MotivoRecusa(string original, string completa, string longa, int maximoNovas)
    {
        if (string.IsNullOrWhiteSpace(longa))
        {
            return "vazia";
        }

        var novas = RevisaoTraducao.Palavras(longa).Count - RevisaoTraducao.Palavras(completa).Count;
        static bool Fecha(string t) => t.TrimEnd().TrimEnd('"', '\'', '”', '’') is { Length: > 0 } f && ".!?…".Contains(f[^1], StringComparison.Ordinal);
        return novas < 1 || novas > maximoNovas + 1 ? $"{novas} palavras novas (de 1 a {maximoNovas + 1})"
            : RevisaoTraducao.ConteudoFaltando(completa, longa).Count > 0 ? "perdeu palavra de conteúdo"
            : RevisaoTraducao.ConteudoNovo(completa, longa).Count > 1 ? "mais de uma palavra de conteúdo nova"
            : RevisaoTraducao.MuletasNovas(completa, longa).Count > 0 ? "muleta nova"
            : RevisaoTraducao.NegacaoDobrada(completa, longa) ? "negação dobrada"
            : RevisaoTraducao.VirouAfirmacao(completa, longa) ? "virou afirmação"
            : Fecha(completa) != Fecha(longa) ? "pontuação do fim mudou"
            : "repetição, número novo, resposta do modelo, abreviação ou termo faltando";
    }

    /// <summary>
    /// A versão longa só entra se tiver de 1 a <paramref name="maximoNovas"/> + 1 palavras a mais, todas as palavras de
    /// conteúdo da completa, no máximo uma palavra de conteúdo nova (fora as muletas: "mesmo", "então", "você"...), a
    /// mesma pontuação no fim (pedaço de frase continua pedaço: "Isso é" não pode virar "Isso é mesmo."), sem muleta nova de
    /// fim de fala ou de reforço ("né", "viu", "realmente": ver <see cref="RevisaoTraducao.MuletasNovas"/>), sem loop, sem
    /// palavra repetida em sequência, sem número novo, sem resposta do modelo no lugar do texto, sem palavra abreviada e com
    /// todos os termos técnicos. Medido no Malcolm (30 falas curtas): recusava "eu sinto muito também", "mas você precisa
    /// entender" e "É muito importante!" e aceitava "É isso mesmo.", "Sou eu mesmo." e "Estou feliz, mesmo.".
    /// </summary>
    internal static bool AceitarLonga(string original, string completa, string longa, int maximoNovas)
    {
        if (string.IsNullOrWhiteSpace(longa) || RevisaoTraducao.PeloOriginal(original, longa) != longa)
        {
            return false;
        }

        if (RevisaoTraducao.NegacaoDobrada(completa, longa) || RevisaoTraducao.VirouAfirmacao(completa, longa))
        {
            return false;
        }

        var novas = RevisaoTraducao.Palavras(longa).Count - RevisaoTraducao.Palavras(completa).Count;
        static bool Fecha(string t) => t.TrimEnd().TrimEnd('"', '\'', '”', '’') is { Length: > 0 } f && ".!?…".Contains(f[^1], StringComparison.Ordinal);
        var palavras = RevisaoTraducao.Palavras(longa);
        return novas >= 1 && novas <= maximoNovas + 1
            && RevisaoTraducao.ConteudoFaltando(completa, longa).Count == 0
            && RevisaoTraducao.ConteudoNovo(completa, longa).Count <= 1
            && RevisaoTraducao.MuletasNovas(completa, longa).Count == 0
            && (!palavras.Contains("bem") || RevisaoTraducao.Palavras(completa).Contains("bem")) // "mais rápido" → "bem mais rápido"
            && Fecha(completa) == Fecha(longa)
            && (!palavras.Contains("se") || RevisaoTraducao.Palavras(completa).Contains("se")) // "já sumiu" → "já se sumiu"
            && !palavras.Zip(palavras.Skip(1)).Any(p => p.First == p.Second && !RevisaoTraducao.Palavras(completa).Zip(RevisaoTraducao.Palavras(completa).Skip(1)).Any(c => c.First == p.First && c.Second == p.Second))
            && (!palavras.Contains("também") || RevisaoTraducao.Palavras(completa).Contains("também")) // "por outro" → "por outro também"
            && !RevisaoTraducao.TemRepeticao(longa)
            && !RevisaoTraducao.TemNumeroNovo(completa, longa)
            && RevisaoTraducao.Problema(original, longa, null) is not RevisaoTraducao.RespostaModelo
            && (!RevisaoTraducao.TemAbreviacao(longa) || RevisaoTraducao.TemAbreviacao(completa))
            && RevisaoTraducao.TermosFaltando(original, completa, longa).Count == 0;
    }

    /// <summary>
    /// Entre a tradução completa e a adaptada (encurtada ou alongada), qual fica (<paramref name="completa"/> e
    /// <paramref name="curta"/> são duração natural ÷ tempo da boca): a encurtada só quando a completa passaria de
    /// <see cref="OpcoesDublagem.AceleracaoLimite"/>; a alongada quando precisa mudar menos o ritmo. A que passaria de
    /// <see cref="OpcoesDublagem.AceleracaoLimite"/> (seria cortada) perde; no empate fica a completa, que diz tudo.
    /// </summary>
    internal static bool UsarCurta(double completa, double curta, OpcoesDublagem opcoes, double? limite = null)
    {
        // A versão encurtada só entra se a completa não cabe nem acelerada até o limite: acelerar até 1,3× erra 0,4% das
        // palavras, e tirar palavras o usuário ouve como fala comida. A alongada entra se chegar mais perto da boca. Na
        // fala curta (OpcoesDublagem.FalaCurta) o limite é AceleracaoMaxima, na boca.
        if (curta <= completa)
        {
            return completa > (limite ?? opcoes.AceleracaoLimite) && curta < completa;
        }

        double Custo(double razao) => razao > opcoes.AceleracaoLimite ? 10 + razao : Math.Abs(Math.Log(Math.Max(razao, 0.01)));
        return Custo(curta) < Custo(completa) - 0.03;
    }

    private async Task EncurtarAsync(
        List<Unidade> unidades, List<int> indices, string origem, string destino, IProgress<ProgressoProcessamento>? progresso,
        CancellationToken cancellationToken, SortedDictionary<int, AdaptacaoAjuste>? registro = null)
    {
        progresso?.Report(new(EtapaProcessamento.AdaptandoTraducao, 0));
        var aceitas = new List<int>();
        for (var n = 0; n < indices.Count; n++)
        {
            var i = indices[n];
            var u = unidades[i];
            var maximo = Math.Max(10, (int)(u.Texto.Length / u.Excesso));
            var tentativas = new List<string>();
            if (_opcoes.EncurtarPeloContexto)
            {
                var escolhida = await EscolherCurtaAsync(adaptador!, unidades, i, maximo, origem, destino, _opcoes.NotaMinimaCurta, tentativas, cancellationToken)
                    .ConfigureAwait(false);
                if (escolhida is not null)
                {
                    unidades[i] = u with { Texto = Falada(escolhida), Encurtada = true, Completa = u.Texto };
                    aceitas.Add(i);
                }

                Registrar(escolhida is not null);
                continue;
            }

            if (Idiomas.Normalizar(destino) == Idiomas.Portugues && RevisaoTraducao.Enxuta(u.Texto) is { } enxuta
                && (enxuta.Length <= maximo || RevisaoTraducao.Palavras(u.Texto).Count <= RevisaoTraducao.PalavrasEnxuta))
            {
                tentativas.Add($"{enxuta} → aceita (enxuta)");
                unidades[i] = u with { Texto = enxuta, Encurtada = true, Completa = u.Texto };
                aceitas.Add(i);
                Registrar(true);
                continue;
            }

            IReadOnlyList<string> perdidas = [];
            var curta = await adaptador!.EncurtarAsync(new PedidoEncurtar(u.Original, u.Texto, origem, destino, maximo), cancellationToken)
                .ConfigureAwait(false);
            curta = DivisaoFrase.ComLigacaoDoComeco(u.Texto, curta);
            var boa = await BoaAsync(curta).ConfigureAwait(false);
            if (!boa && !string.IsNullOrWhiteSpace(curta) && curta.Trim() != u.Texto.Trim())
            {
                // Recusada (no Malcolm, "Posso te retornar depois, sabia?"): sem nova tentativa, a completa sai cortada no fim.
                // Curta demais (abaixo de CurtaMinima do pedido): com CurtaComMinimo, a nova tentativa diz o mínimo.
                int? minimo = _opcoes.CurtaComMinimo && curta.Trim().Length < CurtaMinima * maximo ? (int)Math.Ceiling(CurtaMinima * maximo) : null;
                curta = await adaptador.EncurtarAsync(
                    new PedidoEncurtar(u.Original, u.Texto, origem, destino, maximo)
                    {
                        Recusada = curta, MinimoCaracteres = minimo, Perdidas = perdidas.Count > 0 ? perdidas : null,
                    }, cancellationToken)
                    .ConfigureAwait(false);
                curta = DivisaoFrase.ComLigacaoDoComeco(u.Texto, curta);
                boa = await BoaAsync(curta).ConfigureAwait(false);
            }

            if (boa)
            {
                unidades[i] = u with { Texto = Falada(curta), Encurtada = true, Completa = u.Texto };
                aceitas.Add(i);
            }

            Registrar(boa);

            // A versão curta do modelo volta ao "está" que o jeito falado tinha tirado ("Não tem nada errado." → "Nada está
            // errado.", Superman 5:58).
            string Falada(string texto) => Idiomas.Normalizar(destino) == Idiomas.Portugues ? RevisaoTraducao.EstarFalado(texto) : texto;

            void Registrar(bool aceita)
            {
                registro?.Add(i, new AdaptacaoAjuste(
                    Math.Round(u.Inicio, 3), Math.Round(u.Fim, 3), u.Texto, Math.Round(u.Excesso, 3), aceita ? "encurtar pedido" : "todas as curtas recusadas")
                {
                    Tentativas = tentativas,
                    Gatilho = u.Gatilho,
                });
                progresso?.Report(new(EtapaProcessamento.AdaptandoTraducao, Math.Round((n + 1) * 100.0 / indices.Count, 1)));
            }

            // As regras sem modelo primeiro; o modelo confere o sentido só da curta que passou nelas. No Malcolm (0:16),
            // "What are you looking at?" / "Que que você tá olhando?" virou "O que você vê?": mais curta, sem muleta, mas
            // com outro verbo, e o usuário ouviu como fala errada.
            // O que foi tentado vai para o ajustes.json ("curta → aceita", "→ regras", "→ sentido mudou").
            async Task<bool> BoaAsync(string candidata)
            {
                if (!AceitarCurta(u.Original, u.Texto, candidata, maximo))
                {
                    tentativas.Add($"{candidata} → regras");
                    return false;
                }

                var pedido = new PedidoConferirCurta(u.Original, u.Texto, candidata, origem, destino);
                var mesmo = await adaptador!.MesmoSentidoAsync(pedido, cancellationToken).ConfigureAwait(false) != false;
                perdidas = mesmo ? await IdeiasPerdidasAsync(adaptador, pedido, cancellationToken).ConfigureAwait(false) : [];
                tentativas.Add($"{candidata} → {(!mesmo ? "sentido mudou" : perdidas.Count > 0 ? $"perdeu {string.Join(", ", perdidas)}" : "aceita")}");
                return mesmo && perdidas.Count == 0;
            }
        }

        indices.Clear();
        indices.AddRange(aceitas);
    }

    /// <summary>Falas de cada lado que vão como contexto ao escolher a versão curta.</summary>
    internal const int VizinhasCurta = 3;

    /// <summary>
    /// A melhor versão curta da fala (<see cref="OpcoesDublagem.EncurtarPeloContexto"/>), ou nula para ficar a completa. As
    /// candidatas são a de sempre (<see cref="IAdaptadorDublagem.EncurtarAsync"/>) e as escritas com as vizinhas à vista,
    /// estas só até <paramref name="maximo"/> caracteres. As regras vêm primeiro, depois a nota no contexto; o sentido é
    /// conferido da maior nota para a menor e para na primeira que o mantém. Sem nota (adaptador que não avalia), a
    /// candidata vale como <paramref name="notaMinima"/>, na ordem em que veio.
    /// </summary>
    internal static async Task<string?> EscolherCurtaAsync(
        IAdaptadorDublagem adaptador, IReadOnlyList<Unidade> unidades, int i, int maximo, string origem, string destino,
        double notaMinima, List<string> tentativas, CancellationToken cancellationToken)
    {
        var u = unidades[i];
        var antes = Vizinhas(Math.Max(0, i - VizinhasCurta), i);
        var depois = Vizinhas(i + 1, Math.Min(unidades.Count, i + 1 + VizinhasCurta));
        var deSempre = await adaptador.EncurtarAsync(new PedidoEncurtar(u.Original, u.Texto, origem, destino, maximo), cancellationToken)
            .ConfigureAwait(false);
        var outras = await adaptador.EncurtarOpcoesAsync(
            new PedidoOpcoesCurtas(u.Original, u.Texto, origem, destino, maximo, antes, depois), cancellationToken).ConfigureAwait(false);

        var candidatas = new List<(string Texto, double Nota)>();
        (string Texto, IReadOnlyList<string> Perdidas)? perdeu = null;
        foreach (var texto in outras.Where(o => o.Trim().Length <= maximo).Prepend(deSempre)
            .Select(c => DivisaoFrase.ComLigacaoDoComeco(u.Texto, c).Trim()).Distinct(StringComparer.Ordinal))
        {
            await CandidatarAsync(texto).ConfigureAwait(false);
        }

        if (await MelhorAsync().ConfigureAwait(false) is { } boa)
        {
            return boa;
        }

        // Todas perderam uma ideia da fala (Derry, 0:07: "Vai mesmo arrastar um urso sozinho?", sem o "desmembrar"): mais
        // um pedido, dizendo o que faltou.
        if (perdeu is not { } recusada)
        {
            return null;
        }

        candidatas.Clear();
        var refeita = await adaptador.EncurtarAsync(
            new PedidoEncurtar(u.Original, u.Texto, origem, destino, maximo) { Recusada = recusada.Texto, Perdidas = recusada.Perdidas }, cancellationToken)
            .ConfigureAwait(false);
        await CandidatarAsync(DivisaoFrase.ComLigacaoDoComeco(u.Texto, refeita).Trim()).ConfigureAwait(false);
        return await MelhorAsync().ConfigureAwait(false);

        async Task CandidatarAsync(string texto)
        {
            if (!AceitarCurta(u.Original, u.Texto, texto, maximo))
            {
                tentativas.Add($"{texto} → regras");
                return;
            }

            var nota = await adaptador.NotaNoContextoAsync(new PedidoNotaCurta(u.Original, texto, destino, antes, depois), cancellationToken)
                .ConfigureAwait(false) ?? notaMinima;
            if (nota < notaMinima)
            {
                tentativas.Add(string.Create(CultureInfo.InvariantCulture, $"{texto} → nota {nota:0.0}"));
                return;
            }

            candidatas.Add((texto, nota));
        }

        async Task<string?> MelhorAsync()
        {
            foreach (var (texto, nota) in candidatas.OrderByDescending(c => c.Nota)) // ordenação estável: empate fica na ordem
            {
                var pedido = new PedidoConferirCurta(u.Original, u.Texto, texto, origem, destino);
                var mesmo = await adaptador.MesmoSentidoAsync(pedido, cancellationToken).ConfigureAwait(false) != false;
                var perdidas = mesmo ? await IdeiasPerdidasAsync(adaptador, pedido, cancellationToken).ConfigureAwait(false) : [];
                var resultado = !mesmo ? "sentido mudou" : perdidas.Count > 0 ? $"perdeu {string.Join(", ", perdidas)}" : "aceita";
                tentativas.Add(string.Create(CultureInfo.InvariantCulture, $"{texto} → {resultado} (nota {nota:0.0})"));
                if (mesmo && perdidas.Count == 0)
                {
                    return texto;
                }

                perdeu ??= perdidas.Count > 0 ? (texto, perdidas) : null;
            }

            return null;
        }

        List<FalaVizinha> Vizinhas(int de, int ate) =>
            [.. Enumerable.Range(de, Math.Max(0, ate - de)).Select(k => new FalaVizinha(unidades[k].Original, unidades[k].Texto))];
    }

    /// <summary>
    /// Fração mínima do tamanho pedido que a versão curta precisa ter: o modelo encurta bem mais que o pedido ("Você quer
    /// saber como eu fiz isso?", máximo de 18 caracteres, virou "Como fiz?", com 9).
    /// </summary>
    internal const double CurtaMinima = 0.6;

    /// <summary>
    /// A versão curta só entra se for mais curta (e não menos que <see cref="CurtaMinima"/> do tamanho pedido), sem loop, sem número que a completa não tinha ("(71)" no fim), sem palavra
    /// abreviada que a completa não tinha, com todos os termos técnicos da completa, sem muleta nova ("Posso te retornar
    /// depois, sabia?", de "You know, I can call back later.") e sem cortar palavra de conteúdo de uma ponta da completa
    /// (<see cref="RevisaoTraducao.PontaCortada"/>: "Ela quebrou." de "Ela quebrou meu celular."), nem trocar negação
    /// ou pessoa do discurso (<see cref="RevisaoTraducao.SentidoTrocado"/>: "Sei que não direi isso." de "Você sabe que eu
    /// não vou dizer isso."), nem trazer jeito de texto escrito (<see cref="RevisaoTraducao.FormaEscritaNova"/>). É trava, não nota: a candidata que falha sai, por mais natural que seja.
    /// </summary>
    internal static bool AceitarCurta(string original, string completa, string curta, int? maximo = null) =>
        RevisaoTraducao.PeloOriginal(original, curta) == curta && !RevisaoTraducao.TemTratamentoAbreviado(curta) &&
        !string.IsNullOrWhiteSpace(curta)
        && curta.Trim().Length < completa.Trim().Length
        && !RevisaoTraducao.SoJuntou(completa, curta)
        && !RevisaoTraducao.SujeitoPerdido(completa, curta)
        && !RevisaoTraducao.PerdeuSo(completa, curta)
        && !RevisaoTraducao.PreposicaoPerdida(completa, curta)
        && (maximo is not { } m || curta.Trim().Length >= CurtaMinima * m)
        && !RevisaoTraducao.TemRepeticao(curta)
        && !RevisaoTraducao.TemNumeroNovo(completa, curta)
        && (!RevisaoTraducao.TemAbreviacao(curta) || RevisaoTraducao.TemAbreviacao(completa))
        && RevisaoTraducao.TermosFaltando(original, completa, curta).Count == 0
        && RevisaoTraducao.MuletasNovas(completa, curta).Count == 0
        && RevisaoTraducao.PontaCortada(completa, curta).Count == 0
        && RevisaoTraducao.SentidoTrocado(completa, curta).Count == 0
        && !RevisaoTraducao.ComparacaoPartida(completa, curta)
        && !RevisaoTraducao.FormaEscritaNova(completa, curta);

    /// <summary>Referências para sussurrar com a voz de um personagem.</summary>
    /// <param name="Principal">A amostra sussurrada com a interpretação (<see cref="Sussurro.ComInterpretacao"/>).</param>
    /// <param name="Reserva">A com mais ar (<see cref="Sussurro.ComMaisAr"/>), para a fala que a principal não sussurra.</param>
    /// <param name="Feminina">Gênero da voz normal; nulo se não foi medido.</param>
    internal sealed record Sussurradas(Referencia Principal, Referencia Reserva, bool? Feminina);

    /// <summary>Referências sussurradas (<see cref="Sussurro"/>) de cada referência normal, feitas uma vez.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Referencia, Sussurradas> _sussurradas = [];

    /// <summary>
    /// As referências sussurradas do personagem. A base é a amostra dele com a vibração trocada por ar, com a menor subida
    /// de formantes (<see cref="Sussurro.Subidas"/>) em que o gênero da voz continua o da amostra normal (se nenhuma serve,
    /// sem subida, que é a mais parecida com a pessoa). A principal junta a ela a mesma frase numa voz desenhada com
    /// "whisper", no gênero e no tom do personagem, convertida para o timbre da base. Sem serviço de impressão, gênero
    /// medido ou conversor de timbre, fica só a base.
    /// </summary>
    private async Task<Sussurradas> SussurradaAsync(Referencia normal, string destino, CancellationToken cancellationToken)
    {
        if (_sussurradas.TryGetValue(normal, out var pronta))
        {
            return pronta;
        }

        var voz = impressao is null ? null : await impressao.ImpressaoAsync(normal.Wav, cancellationToken).ConfigureAwait(false);
        bool? feminina = voz?.Genero is { } g ? g.Mulher > g.Homem : null;
        var propria = Sussurro.DaVoz(normal.Wav);
        if (feminina is { } certa)
        {
            foreach (var subida in Sussurro.Subidas)
            {
                var wav = Sussurro.DaVoz(normal.Wav, subida);
                if ((await impressao!.ImpressaoAsync(wav, cancellationToken).ConfigureAwait(false)).Genero is { } s && (s.Mulher > s.Homem) == certa)
                {
                    propria = wav;
                    break;
                }
            }
        }

        var daPessoa = normal with { Wav = propria };
        var principal = daPessoa;
        if (feminina is { } f && conversorTimbre is not null)
        {
            var frase = AmostraVoz(destino);
            var menor = double.MaxValue;
            for (var i = 0; i < Math.Max(1, _opcoes.SementesPorFala) && menor > InterpretacaoVibrandoMaxima; i++)
            {
                var desenhada = await DesenharAsync(frase, destino, f ? "female" : "male", voz!.F0, i, f, "whisper", cancellationToken).ConfigureAwait(false);
                if (desenhada.Wav.Length == 0)
                {
                    continue;
                }

                var interpretacao = await conversorTimbre.ConverterTimbreAsync(desenhada.Wav, propria, ForcaTimbreSussurro, cancellationToken).ConfigureAwait(false);
                var (amostras, taxa) = VozGerada.Amostras(interpretacao);
                var vibra = Entonacao.FracaoVibrando(amostras, taxa) ?? 1;
                if (vibra < menor)
                {
                    menor = vibra;
                    principal = normal with
                    {
                        Wav = Sussurro.ComInterpretacao(propria, interpretacao), Texto = normal.Texto is { } t ? $"{t} {frase}" : null,
                    };
                }
            }
        }

        pronta = new Sussurradas(principal, daPessoa with { Wav = Sussurro.ComMaisAr(propria) }, feminina);
        _sussurradas.AddOrUpdate(normal, pronta);
        return pronta;
    }

    /// <summary>Força da conversão da voz desenhada sussurrando para o timbre do personagem (a da bancada do Derry).</summary>
    private const double ForcaTimbreSussurro = 0.3;

    /// <summary>
    /// Com a interpretação vibrando até isto, não se desenha outra para a referência sussurrada; acima, tenta a semente
    /// seguinte (até <see cref="OpcoesDublagem.SementesPorFala"/>) e fica a que menos vibra. No Derry v7 a referência
    /// inteira (metade dela só ar) dos dois personagens velhos vibrava 19 e 26%, e o sussurro deles quase não se ouvia; a do
    /// personagem que sussurra bem, 11%.
    /// </summary>
    internal const double InterpretacaoVibrandoMaxima = 0.15;

    /// <summary>
    /// Maior fração vibrando (<see cref="Entonacao.FracaoVibrando"/>) da fala gerada que conta como sussurro. A dublagem
    /// profissional do Derry fica em 0,24 (mediana das falas que o ator sussurra); as geradas que a escuta não ouviu como
    /// sussurro passavam de 0,3 em boa parte.
    /// </summary>
    internal const double SussurroGeradoMaximo = 0.3;

    /// <summary>
    /// A fala sussurrada: <see cref="OpcoesDublagem.SementesPorFala"/> sementes com a referência principal e fica a que menos
    /// vibra, sem trocar o gênero. Se nenhuma sussurra (<see cref="SussurroGeradoMaximo"/>), as mesmas sementes com a de
    /// mais ar: em texto curto quase só de sons vozeados ("Um por um.") a principal vibrou 0,63 a 0,81 nas 3 tentativas
    /// boas e a de mais ar, 0,16 a 0,30. Só escolhe entre vozes geradas; nenhuma é processada.
    /// </summary>
    internal async Task<byte[]> FalarSussurradaAsync(
        string texto, string idioma, Sussurradas sussurro, string? instrucao, int? semente, CancellationToken cancellationToken)
    {
        var (melhor, nota) = (Array.Empty<byte>(), double.MaxValue);
        foreach (var referencia in new[] { sussurro.Principal, sussurro.Reserva })
        {
            for (var i = 0; i < Math.Max(1, _opcoes.SementesPorFala); i++)
            {
                var wav = await FalarAsync(texto, idioma, referencia, null, cancellationToken, instrucao, i == 0 ? semente : (semente ?? 0) + i).ConfigureAwait(false);
                if (wav.Length == 0)
                {
                    continue;
                }

                var (amostras, taxa) = VozGerada.Amostras(wav);
                var trocou = sussurro.Feminina is { } feminina && impressao is not null
                    && (await impressao.ImpressaoAsync(wav, cancellationToken).ConfigureAwait(false)).Genero is { } g && (g.Mulher > g.Homem) != feminina;
                var n = (Entonacao.FracaoVibrando(amostras, taxa) ?? 1) + (trocou ? 1 : 0);
                if (n < nota)
                {
                    (melhor, nota) = (wav, n);
                }
            }

            if (nota <= SussurroGeradoMaximo)
            {
                break;
            }
        }

        return melhor;
    }

    /// <summary>Impressão (vetor ECAPA) da amostra de cada referência, calculada uma vez.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Referencia, IReadOnlyList<float>> _vetoresReferencia = [];

    /// <summary>
    /// A fala clonada gerada com <see cref="OpcoesDublagem.SementesPorFala"/> sementes, ficando com a de timbre mais perto
    /// da amostra do personagem. A 1ª tentativa usa <paramref name="semente"/> (nula: a padrão do serviço, a mesma chave
    /// de cache de antes; uma correção do avaliador pede outra) e as seguintes, as próximas.
    /// </summary>
    internal async Task<byte[]> FalarMelhorTimbreAsync(
        string texto, string idioma, Referencia? referencia, string? instrucao, CancellationToken cancellationToken, int? semente = null,
        double? faixaAtor = null, CurvaAtuacao? curva = null)
    {
        var melodia = _opcoes.MelodiaDoAtor && faixaAtor is > 0 ? faixaAtor : null;
        if (_opcoes.SementesPorFala <= 1 || impressao is null || referencia is not { Wav.Length: > 0 })
        {
            return await FalarAsync(texto, idioma, referencia, null, cancellationToken, instrucao, semente, curva).ConfigureAwait(false);
        }

        // A escolha fica guardada ao lado do cache das vozes: na tentativa seguinte da avaliação (e numa dublagem repetida)
        // a fala sai direto da semente vencedora, sem gerar nem medir as outras de novo. Na v22 do Malcolm cada refeita
        // levou 26 a 35 min.
        var pastaCache = _opcoes.PastaCache ?? Path.Combine(Path.GetTempPath(), "transcritor-dublagem-cache");
        var chave = Chave(voz.Identificador, idioma, texto, referencia, null, $"{instrucao}#melhor{_opcoes.SementesPorFala}#{semente}{MarcaCurva(curva)}"
            + (melodia is { } alvoMelodia ? string.Create(CultureInfo.InvariantCulture, $"#melodia{alvoMelodia:F1}/{_opcoes.EscalaMelodia}") : string.Empty)
            + (_opcoes.EvitarFimSeco ? string.Create(CultureInfo.InvariantCulture, $"#fim{VozGerada.QuedaBoa}/{_opcoes.MargemFimSeco}") : string.Empty));
        var escolha = Path.Combine(pastaCache, chave[..2], chave + ".semente");
        if (File.Exists(escolha)
            && int.TryParse(await File.ReadAllTextAsync(escolha, cancellationToken).ConfigureAwait(false), NumberStyles.Integer, CultureInfo.InvariantCulture, out var k)
            && k >= 0 && k < _opcoes.SementesPorFala)
        {
            var guardada = await FalarAsync(texto, idioma, referencia, null, cancellationToken, instrucao, SementeDe(k), curva).ConfigureAwait(false);
            if (guardada.Length > 0)
            {
                return guardada;
            }
        }

        int? SementeDe(int i) => i == 0 ? semente : (semente ?? 0) + i;
        var primeira = await FalarAsync(texto, idioma, referencia, null, cancellationToken, instrucao, semente, curva).ConfigureAwait(false);
        if (primeira.Length == 0)
        {
            return primeira;
        }

        var servico = impressao;
        if (!_vetoresReferencia.TryGetValue(referencia, out var alvo))
        {
            alvo = (await servico.ImpressaoAsync(referencia.Wav, cancellationToken).ConfigureAwait(false)).Vetor;
            _vetoresReferencia.AddOrUpdate(referencia, alvo);
        }

        double Nota(ImpressaoVoz v) =>
            Semelhanca(v.Vetor, alvo) - (melodia is { } alvoTom && v.FaixaTom is { } faixaTom ? Math.Abs(faixaTom - alvoTom) / _opcoes.EscalaMelodia : 0);
        var geradas = new List<(byte[] Wav, double Nota, int Semente)>
        {
            (primeira, Nota(await servico.ImpressaoAsync(primeira, cancellationToken).ConfigureAwait(false)), 0),
        };
        for (var i = 1; i < _opcoes.SementesPorFala; i++)
        {
            var wav = await FalarAsync(texto, idioma, referencia, null, cancellationToken, instrucao, SementeDe(i), curva).ConfigureAwait(false);
            if (wav.Length == 0)
            {
                continue;
            }

            geradas.Add((wav, Nota(await servico.ImpressaoAsync(wav, cancellationToken).ConfigureAwait(false)), i));
        }

        var (melhor, nota, vencedora) = geradas.MaxBy(g => g.Nota); // empate: a 1ª
        if (_opcoes.EvitarFimSeco && Seca(melhor))
        {
            foreach (var g in geradas.Where(g => g.Nota >= nota - _opcoes.MargemFimSeco && !Seca(g.Wav)).OrderByDescending(g => g.Nota).Take(1))
            {
                (melhor, vencedora) = (g.Wav, g.Semente);
            }
        }

        static bool Seca(byte[] wav)
        {
            var (amostras, taxa) = VozGerada.Amostras(wav);
            return VozGerada.QuedaFinal(amostras, taxa, isolada: true) < VozGerada.QuedaBoa;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(escolha)!);
        await File.WriteAllTextAsync(escolha, vencedora.ToString(CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false);
        return melhor;
    }

    /// <summary>Produto escalar de dois vetores normalizados (semelhança de cosseno); 0 se os tamanhos diferem.</summary>
    internal static double Semelhanca(IReadOnlyList<float> a, IReadOnlyList<float> b)
    {
        if (a.Count != b.Count || a.Count == 0)
        {
            return 0;
        }

        var soma = 0.0;
        for (var i = 0; i < a.Count; i++)
        {
            soma += a[i] * (double)b[i];
        }

        return soma;
    }

    /// <summary>Parte da chave do cache que muda com a curva (vazia sem ela).</summary>
    internal static string MarcaCurva(CurvaAtuacao? curva)
    {
        if (curva is null)
        {
            return string.Empty;
        }

        var texto = string.Join(";", curva.Tom.Select(v => v?.ToString("0.##", CultureInfo.InvariantCulture))) + "|"
            + string.Join(";", curva.Volume.Select(v => v?.ToString("0.##", CultureInfo.InvariantCulture))) + "|"
            + string.Join(";", curva.Progresso.Select(v => v.ToString("0.###", CultureInfo.InvariantCulture))) + "|"
            + string.Concat(curva.Pausa.Select(p => p ? '1' : '0'))
            + string.Concat(new[] { curva.Esforco, curva.Hnr, curva.Tremor }.Select(q =>
                "|" + (q is null ? "-" : string.Join(";", q.Select(v => v?.ToString("0.##", CultureInfo.InvariantCulture))))))
            + (curva.Nivel is { } nivel ? "|n" + nivel.ToString("0.##", CultureInfo.InvariantCulture) : string.Empty); // sem nível, a chave de antes
        return "#curva" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texto)))[..16];
    }

    /// <summary>
    /// Curva do ator (<see cref="CurvaAtor.Medir"/>) de cada fala no PCM da original, com as palavras dela e o tom normal
    /// do personagem (mediana do tom das falas dele; menos de 3 falas com tom, a de todas). Com <paramref name="qualidade"/>,
    /// também a qualidade da voz (<see cref="CurvaAtor.ComQualidade"/>) relativa ao normal do personagem (mediana das
    /// medianas das falas dele, ou de todas com menos de 3). Com <paramref name="nivel"/>, também o nível da fala
    /// (<see cref="CurvaAtor.Niveis"/>); sem personagens separados (<paramref name="rotulos"/> nulo) não há normal e ele não vai.
    /// </summary>
    private static async Task CurvasAtorAsync(
        string pcmOriginal, List<Unidade> unidades, IReadOnlyList<Frase> frases, int[]? rotulos, bool qualidade, bool nivel, CancellationToken cancellationToken)
    {
        var qualidades = new QualidadeVoz?[unidades.Count];
        var volumes = new double?[unidades.Count];
        var tons = await TonsOriginaisAsync(pcmOriginal, unidades, cancellationToken).ConfigureAwait(false);
        var todos = tons.OfType<double>().Order().ToList();
        if (todos.Count == 0)
        {
            return;
        }

        var personagens = rotulos ?? new int[unidades.Count];
        var normais = Enumerable.Range(0, unidades.Count).GroupBy(i => personagens[i]).ToDictionary(
            g => g.Key,
            g => g.Select(i => tons[i]).OfType<double>().Order().ToList() is { Count: >= 3 } d ? d[d.Count / 2] : todos[todos.Count / 2]);
        await using var arquivo = File.OpenRead(pcmOriginal);
        for (var i = 0; i < unidades.Count; i++)
        {
            var u = unidades[i];
            var de = (long)(Math.Max(0, u.Inicio) * TaxaOriginal) * 2;
            var tamanho = (int)(Math.Max(0, u.Fim - u.Inicio) * TaxaOriginal) * 2;
            if (tamanho <= 0 || de >= arquivo.Length)
            {
                continue;
            }

            var bytes = new byte[Math.Min(tamanho, arquivo.Length - de)];
            arquivo.Position = de;
            await arquivo.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
            var amostras = new short[bytes.Length / 2];
            Buffer.BlockCopy(bytes, 0, amostras, 0, amostras.Length * 2);
            var palavras = u.Frases.Where(f => f >= 0 && f < frases.Count).SelectMany(f => frases[f].Palavras)
                .Where(p => p.Fim > u.Inicio && p.Inicio < u.Fim)
                .Select(p => new PalavraTempo(p.Texto, Math.Max(0, p.Inicio - u.Inicio), Math.Min(u.Fim, p.Fim) - u.Inicio))
                .ToList();
            volumes[i] = nivel ? CurvaAtor.VolumeMedio(amostras, TaxaOriginal) : null;
            unidades[i] = u with { CurvaAtor = CurvaAtor.Medir(amostras, TaxaOriginal, palavras, normais[personagens[i]]) };
            if (qualidade && unidades[i].CurvaAtor is not null)
            {
                qualidades[i] = Entonacao.Qualidade(amostras, TaxaOriginal, ateGrito: true);
            }
        }

        if (nivel && rotulos is not null)
        {
            var niveis = CurvaAtor.Niveis(volumes, rotulos);
            for (var i = 0; i < unidades.Count; i++)
            {
                if (unidades[i].CurvaAtor is { } comNivel && niveis[i] is { } db)
                {
                    unidades[i] = unidades[i] with { CurvaAtor = comNivel with { Nivel = db } };
                }
            }
        }

        if (!qualidade)
        {
            return;
        }

        static double? Med(IEnumerable<double?> v) => v.OfType<double>().Order().ToList() is { Count: > 0 } c ? c[c.Count / 2] : null;
        (double? Incl, double? Hnr, double? Trem) Normal(IEnumerable<int> falas)
        {
            var m = falas.Where(i => qualidades[i] is not null).Select(i => qualidades[i]!.Medianas).ToList();
            return (Med(m.Select(x => x.Incl)), Med(m.Select(x => x.Hnr)), Med(m.Select(x => x.Trem)));
        }

        var todas = Normal(Enumerable.Range(0, unidades.Count));
        var normaisQualidade = Enumerable.Range(0, unidades.Count).GroupBy(i => personagens[i]).ToDictionary(
            g => g.Key, g => g.Count(i => qualidades[i] is not null) >= 3 ? Normal(g) : todas);
        for (var i = 0; i < unidades.Count; i++)
        {
            if (qualidades[i] is { } q && unidades[i].CurvaAtor is { } c)
            {
                unidades[i] = unidades[i] with { CurvaAtor = CurvaAtor.ComQualidade(c, q, normaisQualidade[personagens[i]]) };
            }
        }
    }

    private async Task<byte[]> FalarAsync(
        string texto, string idioma, Referencia? referencia, double? duracao, CancellationToken cancellationToken, string? instrucao = null,
        int? semente = null, CurvaAtuacao? curva = null)
    {
        instrucao ??= referencia?.Instrucao;
        if (Idiomas.Normalizar(idioma) == Idiomas.Portugues)
        {
            // Barreira final: abreviação que escapou de algum passo não chega à voz.
            texto = RevisaoTraducao.NomesParaVoz(RevisaoTraducao.PorExtenso(texto));
        }

        var chave = Chave(voz.Identificador, idioma, texto, referencia, duracao, (semente is null ? instrucao : $"{instrucao}#{semente}") + MarcaCurva(curva));
        var pastaCache = _opcoes.PastaCache ?? Path.Combine(Path.GetTempPath(), "transcritor-dublagem-cache");
        var arquivo = Path.Combine(pastaCache, chave[..2], chave + ".wav");
        byte[] Pronta(byte[] bruto) => VozGerada.EncurtarPausas(VozGerada.Aparar(bruto, texto), _opcoes.PausaMaxima);

        if (File.Exists(arquivo))
        {
            var guardada = Pronta(await File.ReadAllBytesAsync(arquivo, cancellationToken).ConfigureAwait(false));
            if (!VozGerada.SemFala(guardada, texto))
            {
                return guardada;
            }
        }

        // O gerador às vezes devolve áudio vazio, quase mudo ou só um estalo (texto curto com voz clonada): tenta de
        // novo com outra semente e, na metade final das tentativas, com ponto final no texto que não tem (com a voz
        // masculina de um personagem do Malcolm, "Minha vida é" falhou nas 3 sementes e "Minha vida é." saiu na 2ª); só
        // guarda no cache o que tem fala.
        var wavReferencia = referencia is { Wav.Length: > 0 } ? referencia.Wav : null;
        var pronta = Array.Empty<byte>();
        var comPonto = texto.TrimEnd() is { Length: > 0 } t && !".!?…".Contains(t[^1], StringComparison.Ordinal) ? t + "." : texto;
        for (var tentativa = 0; tentativa < TentativasVoz; tentativa++)
        {
            var s = tentativa == 0 ? semente : (semente ?? 0) + tentativa;
            var pedido = tentativa < TentativasVoz / 2 ? texto : comPonto;
            if (await TentarAsync(new PedidoVoz(pedido, idioma, wavReferencia, referencia?.Texto, duracao, instrucao, s) { Curva = curva }).ConfigureAwait(false))
            {
                return pronta;
            }
        }

        // Reserva: a voz do personagem criada direto pela instrução e pela semente dele, sem clonar a amostra (é assim
        // que a amostra foi feita, então o timbre fica perto). Texto de uma letra ("E.") falhou nas 6 tentativas clonando.
        if (referencia?.InstrucaoReserva is { } reserva)
        {
            for (var tentativa = 0; tentativa < TentativasVoz / 2; tentativa++)
            {
                var pedido = new PedidoVoz(comPonto, idioma, null, null, duracao, reserva, (referencia.SementeReserva ?? 0) + tentativa);
                if (await TentarAsync(pedido).ConfigureAwait(false))
                {
                    return pronta;
                }
            }
        }

        return pronta;

        async Task<bool> TentarAsync(PedidoVoz pedido)
        {
            var wav = await voz.FalarAsync(pedido, cancellationToken).ConfigureAwait(false);
            pronta = Pronta(wav);
            if (VozGerada.SemFala(pronta, texto))
            {
                return false;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(arquivo)!);
            await File.WriteAllBytesAsync(arquivo + ".tmp", wav, cancellationToken).ConfigureAwait(false);
            File.Move(arquivo + ".tmp", arquivo, overwrite: true);
            return true;
        }
    }

    /// <summary>
    /// A amostra de voz saiu no gênero pedido: pelo modelo de idade e gênero quando há, senão pelo tom
    /// (<see cref="AmostraFeminina"/>, <see cref="AmostraMasculina"/>). Sem conferência possível, fica.
    /// </summary>
    internal static bool AmostraCerta(ImpressaoVoz? amostra, bool feminina) => amostra switch
    {
        null => true,
        { Genero: { } g } => feminina ? g.Mulher > g.Homem : g.Homem > g.Mulher,
        { F0: { } tom } => feminina ? tom >= AmostraFeminina : tom < AmostraMasculina,
        _ => true,
    };

    /// <summary>Quantas sementes tentar para a amostra de voz de um personagem sair no gênero dele.</summary>
    internal const int TentativasAmostra = 4;

    /// <summary>Níveis de tom que o OmniVoice aceita na instrução, do mais grave ao mais agudo.</summary>
    internal static readonly string[] NiveisTom = ["very low pitch", "low pitch", "moderate pitch", "high pitch", "very high pitch"];

    /// <summary>Nível de tom da primeira amostra ("moderate pitch").</summary>
    internal const int NivelTomInicial = 2;

    /// <summary>Quantas amostras tentar para chegar ao tom do ator (cada uma sobe ou desce um nível).</summary>
    internal const int TentativasTom = 5;

    /// <summary>
    /// Quanto a amostra se parece com a voz do ator (maior = mais perto): menos a diferença de idade estimada (em décadas)
    /// quando o serviço estima a idade das duas, mais a semelhança ECAPA (entre −1 e 1, desempate). Na v23 do Malcolm o
    /// ECAPA da voz dublada com o ator ficou perto de 0 em todos os personagens (outra voz, outra língua), e a idade
    /// dublada não seguiu a do ator (Hal 63 → 38 anos; estagiária 23 → 50).
    /// </summary>
    internal static double NotaVozAtor(ImpressaoVoz amostra, IReadOnlyList<float> ator, double? idadeAtor) =>
        (amostra.Idade is { } a && idadeAtor is { } i ? -Math.Abs(a - i) / 10 : 0) + Semelhanca(amostra.Vetor, ator);

    /// <summary>Duração mínima (s) da fala original usada como referência do timbre do ator (o OpenVoice pede alguns segundos).</summary>
    internal const double VozAtorMinima = 3;

    /// <summary>Duração máxima (s) da fala original usada como referência do timbre do ator.</summary>
    internal const double VozAtorMaxima = 10;

    private IConversorTimbre ConversorTimbre() => conversorTimbre
        ?? throw new TranscritorException("ConverterTimbre está ligado, mas não há conversor de timbre registrado (serviço dublador).");

    /// <summary>Distância entre as sementes das amostras extras pelo timbre (as do tom usam f.Numero + 1000 × tentativa).</summary>
    internal const int SaltoSementeTimbre = 100;

    /// <summary>Distância (semitons) entre o tom da amostra e o do ator a partir da qual a amostra já serve.</summary>
    internal const double ToleranciaTom = 1;

    /// <summary>
    /// Tom mínimo (Hz) da amostra de voz feminina. Nas 17 primeiras sementes do OmniVoice com "female", 16 de 177 a
    /// 239 Hz e uma a 126 Hz.
    /// </summary>
    internal const double AmostraFeminina = 175;

    /// <summary>
    /// Tom máximo (Hz) da amostra de voz masculina. Nas 17 primeiras sementes com "male", 16 de 102 a 136 Hz e uma a
    /// 158 Hz, que soava ambígua.
    /// </summary>
    internal const double AmostraMasculina = 145;

    /// <summary>Quantas vezes pedir a mesma fala ao gerador quando ele devolve áudio sem fala.</summary>
    internal const int TentativasVoz = 6;

    /// <summary>
    /// Começo de cada fala pela 1ª palavra (<see cref="TempoFala.InicioPalavra"/>): o Whisper estica a 1ª
    /// palavra para trás sobre o silêncio. O JSON novo já vem assim; isto corrige o gravado antes (aplicar de novo não muda).
    /// </summary>
    internal static void AjustarInicioPelaPalavra(List<Unidade> unidades)
    {
        for (var i = 0; i < unidades.Count; i++)
        {
            var u = unidades[i];
            if (u.Palavras.Count > 0 && !u.InicioNaPausa)
            {
                var inicio = Math.Min(u.Fim - 0.1, Math.Max(u.Inicio, TempoFala.InicioPalavra(u.Palavras[0])));
                unidades[i] = u with { Inicio = Math.Max(u.Inicio, inicio) };
            }
        }
    }

    /// <summary>Menor tempo (s) que a última palavra da fala ganha depois do começo dela quando a energia fecha a boca antes.</summary>
    internal const double UltimaPalavraMinima = 0.15;

    /// <summary>Até quanto depois do começo da 1ª palavra a subida da voz é procurada (segundos).</summary>
    internal const double ComecoSemSubida = 0.15;

    /// <summary>Quanto o começo anda quando a energia não mostra onde a voz abre (fala colada na anterior), em segundos.</summary>
    internal const double SemSubida = 0.1;

    /// <summary>
    /// Começo e fim de cada fala pela energia da voz original (<see cref="BocaOriginal"/>), sem invadir a fala vizinha.
    /// A régua é a dublagem profissional (Malcolm S01E01–04, 1.883 frases, dublagem brasileira contra o original): ela
    /// começa 0,18 s depois do começo da 1ª palavra do Whisper (22% a menos de 0,1 s dele) e 0,06 s depois da subida da
    /// energia (50% a menos de 0,1 s, 71% a menos de 0,2 s). A legenda profissional, que entra antes da fala para dar
    /// tempo de ler, apontava o contrário. O fim nunca fica antes do começo da última palavra mais
    /// <see cref="UltimaPalavraMinima"/>.
    /// </summary>
    internal static void AjustarPelaVoz(
        List<Unidade> unidades, BocaOriginal boca, bool comeco = true, bool fim = true, double atrasoComeco = 0)
    {
        var fimAnterior = 0.0;
        for (var i = 0; i < unidades.Count; i++)
        {
            var u = unidades[i];
            var proximo = i + 1 < unidades.Count ? unidades[i + 1].Inicio : double.MaxValue;
            // Começo da 1ª palavra corrigido (o Whisper às vezes a estica para trás, sobre o silêncio).
            var palavra = u.Palavras.Count > 0 && !u.InicioNaPausa
                ? Math.Clamp(TempoFala.InicioPalavra(u.Palavras[0]), u.Inicio, Math.Max(u.Inicio, u.Fim - 0.2))
                : u.Inicio;
            if (!boca.TemAudio(u.Inicio, u.Fim))
            {
                // Sem áudio para olhar, fica a correção pela 1ª palavra.
                unidades[i] = u with { Inicio = comeco ? Math.Max(fimAnterior, palavra) : u.Inicio };
                fimAnterior = u.Fim;
                continue;
            }

            // A subida mais perto do começo do Whisper: até 0,4 s antes (ele às vezes marca atrasado) e até 0,4 s depois,
            // ou um pouco depois do começo corrigido da 1ª palavra, o que for mais longe.
            var (subida, descida) = boca.Bordas(u.Inicio, u.Fim, Math.Max(u.Inicio + BocaOriginal.BuscaInicio, palavra + ComecoSemSubida));
            var novoFim = fim && descida is { } d ? Math.Min(proximo, d) : u.Fim;
            if (fim && u.Palavras.Count > 1)
            {
                // A boca não fecha antes de a última palavra começar: no Derry (2026-12-12) a energia do canal central
                // fechava cedo em falas curtas ("The two of us, then." de 0,78 s virava 0,27 s), a completa não cabia e
                // era encurtada ou acelerada demais. Começo da última palavra pela mesma correção da primeira.
                var ultima = u.Palavras[^1];
                var inicioUltima = TempoFala.InicioPalavra(ultima);
                novoFim = Math.Min(Math.Max(novoFim, inicioUltima + UltimaPalavraMinima), Math.Max(u.Fim, novoFim));
                novoFim = Math.Min(novoFim, proximo);
            }

            var novoInicio = u.Inicio;
            if (comeco)
            {
                // A pausa já diz onde a boca abre; sem subida por perto, a fala está colada na anterior.
                var abre = u.InicioNaPausa ? u.Inicio : subida ?? (palavra + SemSubida);
                novoInicio = Math.Max(fimAnterior, abre + atrasoComeco);
            }

            if (novoFim - novoInicio < 0.2)
            {
                (novoInicio, novoFim) = (Math.Min(novoInicio, Math.Max(u.Inicio, u.Fim - 0.2)), Math.Max(novoFim, u.Fim));
            }

            unidades[i] = u with { Inicio = novoInicio, Fim = Math.Max(novoFim, novoInicio + 0.2) };
            fimAnterior = unidades[i].Fim;
        }
    }

    /// <summary>Nível da voz original em cada fala (canal central nos filmes), para <see cref="OpcoesDublagem.SeguirIntensidade"/>.</summary>
    /// <summary>
    /// Nível de cada fala pelo canal central ou, se maior, pela faixa misturada menos a diferença mediana entre as duas
    /// (a fala no centro fica como estava; a fora dele sobe até o nível que tem na mistura).
    /// </summary>
    internal static double?[] NivelComMistura(double?[] central, double?[] mistura)
    {
        var diferencas = central.Zip(mistura).Where(p => p.First is not null && p.Second is not null)
            .Select(p => (double?)(p.Second!.Value - p.First!.Value));
        var diferenca = VozGerada.Mediana(diferencas);
        return central.Zip(mistura)
            .Select(p => p.Second is { } m ? (double?)Math.Max(p.First ?? double.MinValue, m - diferenca) : p.First)
            .ToArray();
    }

    /// <summary>Fala original mais curta que isto (segundos) tem o volume medido com <see cref="MargemNivelCurta"/> de cada lado.</summary>
    internal const double FalaCurtaNivel = 1.0;

    /// <summary>
    /// Quanto a janela do volume da fala curta cresce de cada lado (segundos). O tempo da transcrição numa palavra solta
    /// erra em uns décimos e a janela caía no silêncio: no Superman, "How?" (0:24 e 1:13) media 26 e 30 dB abaixo do normal
    /// das falas, e a voz dublada saía 9 dB mais baixa ("Como?" quase mudo); com 0,25 s de cada lado, +1,5 e +0,2 dB. Nas
    /// 108 falas de até duas palavras do Derry e do Superman (v22b), as que ficariam mais de 6 dB abaixo da dublagem
    /// profissional passam de 2 para 0.
    /// </summary>
    internal const double MargemNivelCurta = 0.25;

    /// <summary>Janela (segundos) em que se mede o volume da fala original (<see cref="FalaCurtaNivel"/>).</summary>
    internal static (double Inicio, double Fim) JanelaNivel(double inicio, double fim) =>
        fim - inicio < FalaCurtaNivel ? (Math.Max(0, inicio - MargemNivelCurta), fim + MargemNivelCurta) : (inicio, fim);

    private static async Task<double?[]> NiveisOriginaisAsync(string pcm, List<Unidade> unidades, CancellationToken cancellationToken)
    {
        const int taxa = TaxaOriginal;
        var niveis = new double?[unidades.Count];
        await using var arquivo = new FileStream(pcm, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
        for (var i = 0; i < unidades.Count; i++)
        {
            var (inicio, fim) = JanelaNivel(unidades[i].Inicio, unidades[i].Fim);
            var de = (long)(inicio * taxa) * 2;
            var tamanho = (int)Math.Max(0, Math.Min(arquivo.Length - de, (long)((fim - inicio) * taxa) * 2));
            if (tamanho < 2 || de < 0)
            {
                continue;
            }

            var bytes = new byte[tamanho];
            arquivo.Position = de;
            await arquivo.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
            niveis[i] = VozGerada.Nivel(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(bytes), taxa);
        }

        return niveis;
    }

    internal static string Chave(
        string identificador, string idioma, string texto, Referencia? referencia, double? duracao, string? instrucao = null)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        sha.AppendData(Encoding.UTF8.GetBytes($"{identificador}\n{idioma}\n{texto}\n{referencia?.Texto}\n{instrucao}\n" +
            (duracao is { } d ? d.ToString("0.000", CultureInfo.InvariantCulture) : "natural") + "\n"));
        if (referencia is not null)
        {
            sha.AppendData(referencia.Wav);
        }

        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    private static async Task DescarregarAsync(object? servico, CancellationToken cancellationToken)
    {
        if (servico is IDescarregavel d)
        {
            await d.DescarregarAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Instrução da voz desenhada no idioma da dublagem.</summary>
    private string InstrucaoVoz(string destino) => _opcoes.InstrucaoVoz ?? ComSotaque("male", Sotaque(destino));

    /// <summary>
    /// Sotaque que vai na instrução: "american accent" para inglês; para português, "portuguese accent" só com
    /// <see cref="OpcoesDublagem.SotaqueNaInstrucao"/> ou com a emoção ligada (o adaptador foi treinado com ele), senão nenhum.
    /// </summary>
    internal string? Sotaque(string destino) => destino != Idiomas.Portugues
        ? "american accent"
        : _opcoes.SotaqueNaInstrucao || _opcoes.Emocao ? "portuguese accent" : null;

    private static string ComSotaque(string atributos, string? sotaque) =>
        string.IsNullOrWhiteSpace(sotaque) ? atributos : $"{atributos}, {sotaque}";

    /// <summary>Só o sotaque da instrução ("portuguese accent"), que acompanha cada fala clonada da amostra.</summary>
    internal static string? SotaqueDe(string instrucao) =>
        instrucao.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(p => p.EndsWith("accent", StringComparison.OrdinalIgnoreCase));

    /// <summary>Frase da amostra da voz desenhada (8 a 10 s, entonação de narração).</summary>
    internal static string AmostraVoz(string destino) => destino == Idiomas.Portugues
        ? "Portanto, se você gosta do conteúdo aqui, a melhor forma de nos apoiar é adquirir os materiais opcionais do curso."
        : "So if you like the content here, the best way to support it is to purchase the optional materials for this course.";

    /// <summary>Voz para clonar (vazia = nenhuma), o que se diz nela e a instrução que acompanha cada fala.</summary>
    internal sealed record Referencia(byte[] Wav, string? Texto, string? Instrucao = null)
    {
        /// <summary>
        /// Instrução que cria a voz sem clonar (gênero e sotaque do personagem), usada quando a clonagem devolve áudio sem
        /// fala em todas as tentativas; nula = sem reserva.
        /// </summary>
        public string? InstrucaoReserva { get; init; }

        /// <summary>Semente da voz de reserva (a do personagem).</summary>
        public int? SementeReserva { get; init; }

        /// <summary>Voz original do ator, para converter o timbre de cada fala clonada (<see cref="ModoConversaoTimbre.Falas"/>); nula = não converte.</summary>
        public byte[]? VozAtor { get; init; }
    }

    /// <summary>Fala da dublagem: uma frase, ou duas juntadas pela revisão.</summary>
    internal sealed record Unidade(IReadOnlyList<int> Frases, double Inicio, double Fim, string Original, string Texto, string? Revisao)
    {
        /// <summary>Palavras do original com tempo (para dividir a frase longa).</summary>
        public IReadOnlyList<Palavra> Palavras { get; init; } = [];

        /// <summary>Curva do ator nesta fala, na linha do tempo dele (<see cref="CurvaAtor"/>); nula sem a opção ou sem tom.</summary>
        public CurvaAtuacao? CurvaAtor { get; init; }

        /// <summary>Número da parte (1, 2, ...) quando a frase foi dividida; 0 = frase inteira.</summary>
        public int Parte { get; init; }

        /// <summary>
        /// Número do pedaço (1, 2, ...) quando a frase juntava várias falas e foi traduzida por pedaços
        /// (<see cref="TraduzirPorPedacosAsync"/>); cada pedaço pode ser de uma pessoa. 0 = frase inteira.
        /// </summary>
        public int Pedaco { get; init; }

        /// <summary>A tradução veio da legenda (<see cref="TraducaoLegenda"/>): o jeito falado e as regras de texto não mexem nela.</summary>
        public bool DaLegenda { get; init; }

        /// <summary>O travessão da legenda diz que quem fala aqui não é quem disse a frase anterior.</summary>
        public bool OutraPessoa { get; init; }

        /// <summary>A mesma legenda, sem travessão, diz que quem fala aqui é quem disse a frase anterior.</summary>
        public bool MesmaPessoa { get; init; }

        public bool Encurtada { get; init; }

        /// <summary>A tradução foi reescrita mais longa para durar o tempo da boca.</summary>
        public bool Alongada { get; init; }

        /// <summary>Tradução completa, guardada quando <see cref="Texto"/> é a versão encurtada.</summary>
        public string? Completa { get; init; }

        /// <summary>O início veio de uma pausa da boca (energia do áudio): não é corrigido pela 1ª palavra.</summary>
        public bool InicioNaPausa { get; init; }

        /// <summary>Quantas vezes a fala natural passa do tempo livre (preenchido antes de encurtar).</summary>
        public double Excesso { get; init; } = 1;

        /// <summary>Por que foi mandada encurtar (vai para o ajustes.json).</summary>
        public GatilhoEncurtar? Gatilho { get; init; }

        /// <summary>Etiqueta de emoção para a instrução da voz ("angry, shouting"); nula = neutra.</summary>
        public string? Emocao { get; init; }

        /// <summary>O ator sussurra esta fala (<see cref="OpcoesDublagem.SussurroDoAtor"/>).</summary>
        public bool Sussurrada { get; init; }

        /// <summary>Intenção lida no texto original (<see cref="IntencoesAsync"/>); nula com a intenção desligada.</summary>
        public IntencaoTexto? Intencao { get; init; }

        /// <summary>Semente da voz pedida por uma correção do avaliador (<see cref="CorrecaoFala.Semente"/>); nula = a de sempre.</summary>
        public int? Semente { get; init; }

        /// <summary>Faixa de tom da fala original (semitons; ver <see cref="ImpressaoVoz.FaixaTom"/>); nula sem medida.</summary>
        public double? FaixaTomAtor { get; init; }

        /// <summary>Fala que não é encurtada nem alongada pelo modelo (<see cref="CorrecaoFala.SemAdaptar"/>).</summary>
        public bool SemAdaptar { get; init; }
    }
}
