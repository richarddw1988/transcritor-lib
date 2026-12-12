using Microsoft.Extensions.Options;
using Transcritor.Core;
using Transcritor.Core.Contratos;
using Transcritor.Core.Erros;
using Transcritor.Core.Modelos;

namespace Transcritor.Dublagem;

/// <summary>
/// Dublagem com avaliação automática (<see cref="OpcoesAvaliacaoDublagem"/>): dubla numa pasta de tentativas, guardando
/// a trilha só da voz, mede a dublagem (<see cref="IAvaliacaoDublagem"/>) e, se reprovada, dubla de novo com as correções
/// das falas reprovadas (<see cref="AvaliacaoDublagem.Correcoes"/>) e reavalia, até
/// <see cref="OpcoesAvaliacaoDublagem.Tentativas"/> (no máximo 3), parando antes se a refeita não avançou
/// (<see cref="Avancou"/>). Só a dublagem liberada (aprovada, ou aprovada na parte
/// acústica com a emoção não avaliada) vai para o nome pedido; senão a melhor tentativa vai para o nome com ".revisar" e
/// o resultado diz que precisa de revisão. Nenhuma tentativa fica no nome pedido antes de ser avaliada, para nada tocar
/// uma versão que não passou pela avaliação.
/// </summary>
internal sealed class DubladorAvaliado(IDublador dublador, IOptions<OpcoesDublagem> opcoes, IAvaliacaoDublagem? avaliacao = null) : IDublador
{
    /// <summary>Limite de tentativas automáticas (pedido do usuário, 2026-11-29), contando a primeira dublagem.</summary>
    internal const int TentativasMaximas = 3;

    public async Task<ResultadoDublagem> DublarAsync(
        PedidoDublagem pedido, IProgress<ProgressoProcessamento>? progresso, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var o = opcoes.Value.Avaliacao;
        var origem = Idiomas.Normalizar(pedido.Transcricao.Arquivo.Idioma);
        var destino = Idiomas.Normalizar(pedido.Destino);
        var final = Path.GetFullPath(pedido.Saida ?? Dublador.NomeSaida(pedido.Midia, destino));
        var revisar = NomeRevisar(final);

        // Ao lado da saída: mover a mídia aprovada para o nome final não copia gigabytes entre discos.
        var pasta = Path.Combine(Path.GetDirectoryName(final)!, ".transcritor-tentativas-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(pasta);
        try
        {
            string Tentativa(int t) => Path.Combine(pasta, $"tentativa{t}{Path.GetExtension(final)}");
            if (!o.Ligada || avaliacao is null)
            {
                var r = await dublador.DublarAsync(pedido with { Saida = Tentativa(1) }, progresso, cancellationToken).ConfigureAwait(false);
                var nao = new ResultadoAvaliacao(SituacaoAvaliacao.NaoAvaliada, 1, null, null, null, [], null)
                {
                    Motivo = o.Ligada ? "nenhum avaliador registrado" : "avaliação desligada (Avaliacao:Ligada = false)",
                };
                return await EntregarAsync(r, nao, final, revisar, cancellationToken).ConfigureAwait(false);
            }

            var tentativas = Math.Clamp(o.Tentativas, 1, TentativasMaximas);
            var correcoes = pedido.Correcoes;
            var geralPorTentativa = new List<double?>();
            var melhores = new Dictionary<(int Frase, int Parte), VersaoFala>();
            (ResultadoDublagem R, ResultadoAvaliacao A)? melhor = null;
            for (var t = 1; t <= tentativas; t++)
            {
                var r = await dublador.DublarAsync(pedido with { Saida = Tentativa(t), Correcoes = correcoes, GuardarVoz = true }, progresso, cancellationToken)
                    .ConfigureAwait(false);
                ResultadoAvaliacao a;
                try
                {
                    a = await avaliacao.AvaliarAsync(new PedidoAvaliacao(pedido.Midia, r.Midia, origem, destino, r.Falas) { Tentativa = t, VozDublada = r.Voz }, progresso, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (ServicoIndisponivelException ex)
                {
                    // Sem avaliador não há como aprovar: a dublagem fica para revisão, com o motivo.
                    a = new ResultadoAvaliacao(SituacaoAvaliacao.NaoAvaliada, t, null, null, null, [], null) { Motivo = ex.Message };
                    geralPorTentativa.Add(null);
                    melhor = (r, a);
                    break;
                }

                geralPorTentativa.Add(a.Geral);
                var proximas = AvaliacaoDublagem.Correcoes(r.Falas, a, correcoes, t + 1, o.NotaMinima);
                var falasMelhores = AvaliacaoDublagem.RegistrarMelhores(melhores, r.Falas, a, correcoes);

                // Avançou no todo ou em alguma fala (melhor que a melhor versão dela): vale tentar de novo as que seguem
                // reprovadas. No Derry (2026-12-12) a 2ª tentativa tirou 3 graves e a 3ª mais 2.
                var avancou = melhor is null || Avancou(a, melhor.Value.A) || falasMelhores > 0;
                if (melhor is null || MelhorQue(a, melhor.Value.A))
                {
                    melhor = (r, a);
                }

                // Liberada para: outra tentativa não muda a emoção, que não foi avaliada. Refeita que não avançou também
                // para: na v22 do Malcolm a nota ficou em 8,71 / 8,73 / 8,72 e cada refeita custou 26 a 35 min.
                if (a.Liberada || t == tentativas || !a.Falas.Any(f => f.Reprovada && f.Notas is not null) || !avancou)
                {
                    break;
                }

                correcoes = proximas;
            }

            var (escolhida, avaliada) = melhor!.Value;
            return await EntregarAsync(escolhida, avaliada with { GeralPorTentativa = geralPorTentativa }, final, revisar, cancellationToken)
                .ConfigureAwait(false);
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

    /// <summary>A aprovada ganha, depois a liberada; entre as demais, a de menos falas com problema grave (ou sem medida) e, empatadas, a de maior nota geral.</summary>
    internal static bool MelhorQue(ResultadoAvaliacao a, ResultadoAvaliacao b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.Aprovada != b.Aprovada)
        {
            return a.Aprovada;
        }

        if (a.Liberada != b.Liberada)
        {
            return a.Liberada;
        }

        // Entre as não liberadas, a de menos falas com problema grave; empate, a de maior nota geral.
        var gravesA = a.Falas.Count(f => f.Notas?.ProblemaGrave != false);
        var gravesB = b.Falas.Count(f => f.Notas?.ProblemaGrave != false);
        if (!a.Liberada && gravesA != gravesB)
        {
            return gravesA < gravesB;
        }

        return (a.Geral ?? double.MinValue) > (b.Geral ?? double.MinValue);
    }

    /// <summary>Menor ganho da nota geral, de uma tentativa para a melhor anterior, que conta como avanço.</summary>
    internal const double AvancoMinimoGeral = 0.1;

    /// <summary>
    /// A tentativa refeita avançou sobre a melhor anterior: liberou, teve menos falas com problema grave ou subiu a nota
    /// geral em pelo menos <see cref="AvancoMinimoGeral"/>. Sem avanço, outra tentativa com as mesmas correções não ajuda.
    /// </summary>
    internal static bool Avancou(ResultadoAvaliacao a, ResultadoAvaliacao melhor)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(melhor);
        if (a.Liberada && !melhor.Liberada)
        {
            return true;
        }

        var graves = a.Falas.Count(f => f.Notas?.ProblemaGrave != false);
        var gravesMelhor = melhor.Falas.Count(f => f.Notas?.ProblemaGrave != false);
        return graves < gravesMelhor || (a.Geral ?? double.MinValue) >= (melhor.Geral ?? double.MinValue) + AvancoMinimoGeral;
    }

    /// <summary>"filme.dublado.pt.mkv" → "filme.dublado.pt.revisar.mkv": a dublagem que não passou na avaliação.</summary>
    internal static string NomeRevisar(string saida)
    {
        ArgumentNullException.ThrowIfNull(saida);
        return Path.Combine(Path.GetDirectoryName(saida) ?? string.Empty, $"{Path.GetFileNameWithoutExtension(saida)}.revisar{Path.GetExtension(saida)}");
    }

    /// <summary>
    /// Move a mídia escolhida e o relatório para o nome final (liberada) ou o de revisão, grava a avaliação ao lado e, se
    /// liberada, apaga a versão de revisão antiga do mesmo pedido (ficaria um arquivo com nota velha ao lado). A trilha só
    /// da voz fica na pasta de tentativas (apagada).
    /// </summary>
    private static async Task<ResultadoDublagem> EntregarAsync(
        ResultadoDublagem r, ResultadoAvaliacao a, string final, string revisar, CancellationToken cancellationToken)
    {
        var destino = a.Liberada ? final : revisar;
        File.Move(r.Midia, destino, overwrite: true);
        var relatorio = destino + ".dublagem.json";
        if (File.Exists(r.Relatorio))
        {
            File.Move(r.Relatorio, relatorio, overwrite: true);
        }

        // O ajuste de cada personagem e cena, quando houver, acompanha a mídia.
        var ajustes = r.Midia + ".ajustes.json";
        if (File.Exists(ajustes))
        {
            File.Move(ajustes, destino + ".ajustes.json", overwrite: true);
        }

        await File.WriteAllTextAsync(JsonDublagem.CaminhoAvaliacao(destino), JsonDublagem.SerializarAvaliacao(a), cancellationToken).ConfigureAwait(false);
        if (a.Liberada)
        {
            foreach (var velho in new[] { revisar, revisar + ".dublagem.json", revisar + ".ajustes.json", JsonDublagem.CaminhoAvaliacao(revisar) })
            {
                File.Delete(velho);
            }
        }

        return new ResultadoDublagem(destino, relatorio, r.Falas) { Avaliacao = a };
    }
}
