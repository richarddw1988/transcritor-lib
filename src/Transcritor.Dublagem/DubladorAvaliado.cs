using Microsoft.Extensions.Options;
using Transcritor.Core;
using Transcritor.Core.Contratos;
using Transcritor.Core.Erros;
using Transcritor.Core.Modelos;

namespace Transcritor.Dublagem;

/// <summary>
/// Dublagem com avaliação automática (<see cref="OpcoesAvaliacaoDublagem"/>): dubla numa pasta de tentativas, mede a
/// dublagem (<see cref="AvaliacaoDublagem"/>) e, se reprovada, dubla de novo com as correções das falas reprovadas
/// (<see cref="AvaliacaoDublagem.Correcoes"/>) e mede de novo, até <see cref="OpcoesAvaliacaoDublagem.Tentativas"/> (no
/// máximo 3). Só a dublagem aprovada por inteiro (com a emoção avaliada) vai para o nome pedido. A aprovada só na
/// acústica vai para o nome com ".emocao-pendente" e a que não passou, para o nome com ".revisar". Nenhuma tentativa
/// fica no nome pedido antes de ser aprovada, para nada tocar uma versão que não passou pela avaliação.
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
        var pendente = NomeEmocaoPendente(final);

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
                return await EntregarAsync(r, nao, final, pendente, revisar, cancellationToken).ConfigureAwait(false);
            }

            var tentativas = Math.Clamp(o.Tentativas, 1, TentativasMaximas);
            var correcoes = pedido.Correcoes;
            var geralPorTentativa = new List<double?>();
            (ResultadoDublagem R, ResultadoAvaliacao A)? melhor = null;
            for (var t = 1; t <= tentativas; t++)
            {
                var r = await dublador.DublarAsync(pedido with { Saida = Tentativa(t), Correcoes = correcoes }, progresso, cancellationToken)
                    .ConfigureAwait(false);
                ResultadoAvaliacao a;
                try
                {
                    a = await avaliacao.AvaliarAsync(new PedidoAvaliacao(pedido.Midia, r.Midia, origem, destino, r.Falas) { Tentativa = t }, progresso, cancellationToken)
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
                if (melhor is null || MelhorQue(a, melhor.Value.A))
                {
                    melhor = (r, a);
                }

                // Aprovada na acústica também para: outra tentativa não faz a emoção ser avaliada.
                if (a.AprovacaoAcustica || t == tentativas || !a.Falas.Any(f => f.Reprovada && f.Notas is not null))
                {
                    break;
                }

                correcoes = AvaliacaoDublagem.Correcoes(r.Falas, a, correcoes, t + 1, o.NotaMinima);
            }

            var (escolhida, avaliada) = melhor!.Value;
            return await EntregarAsync(escolhida, avaliada with { GeralPorTentativa = geralPorTentativa }, final, pendente, revisar, cancellationToken)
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

    /// <summary>
    /// A aprovada ganha, depois a aprovada só na acústica; entre as reprovadas, a de maior nota geral (sem nota fica por
    /// último).
    /// </summary>
    internal static bool MelhorQue(ResultadoAvaliacao a, ResultadoAvaliacao b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.Aprovada != b.Aprovada)
        {
            return a.Aprovada;
        }

        if (a.AprovacaoAcustica != b.AprovacaoAcustica)
        {
            return a.AprovacaoAcustica;
        }

        return (a.Geral ?? double.MinValue) > (b.Geral ?? double.MinValue);
    }

    /// <summary>"filme.dublado.pt.mkv" → "filme.dublado.pt.revisar.mkv": a dublagem que não passou na avaliação.</summary>
    internal static string NomeRevisar(string saida)
    {
        ArgumentNullException.ThrowIfNull(saida);
        return ComSufixo(saida, "revisar");
    }

    /// <summary>
    /// "filme.dublado.pt.mkv" → "filme.dublado.pt.emocao-pendente.mkv": passou na acústica e no conteúdo, mas a emoção não
    /// foi avaliada (não é uma aprovação completa).
    /// </summary>
    internal static string NomeEmocaoPendente(string saida)
    {
        ArgumentNullException.ThrowIfNull(saida);
        return ComSufixo(saida, "emocao-pendente");
    }

    private static string ComSufixo(string saida, string sufixo) =>
        Path.Combine(Path.GetDirectoryName(saida) ?? string.Empty, $"{Path.GetFileNameWithoutExtension(saida)}.{sufixo}{Path.GetExtension(saida)}");

    /// <summary>
    /// Move a mídia escolhida e o relatório para o nome final (aprovada), o de emoção pendente (aprovada só na acústica)
    /// ou o de revisão, grava a avaliação ao lado e apaga as versões de nome abaixo do mesmo pedido (ficaria um arquivo
    /// com nota velha ao lado).
    /// </summary>
    private static async Task<ResultadoDublagem> EntregarAsync(
        ResultadoDublagem r, ResultadoAvaliacao a, string final, string pendente, string revisar, CancellationToken cancellationToken)
    {
        var destino = a.Situacao switch
        {
            SituacaoAvaliacao.Aprovada => final,
            SituacaoAvaliacao.AprovadaAcustica => pendente,
            _ => revisar,
        };
        File.Move(r.Midia, destino, overwrite: true);
        var relatorio = destino + ".dublagem.json";
        if (File.Exists(r.Relatorio))
        {
            File.Move(r.Relatorio, relatorio, overwrite: true);
        }

        await File.WriteAllTextAsync(JsonDublagem.CaminhoAvaliacao(destino), JsonDublagem.SerializarAvaliacao(a), cancellationToken).ConfigureAwait(false);
        // Só os nomes abaixo do que saiu: uma reprovada não apaga a versão aprovada de antes.
        var abaixo = a.Situacao switch
        {
            SituacaoAvaliacao.Aprovada => new[] { pendente, revisar },
            SituacaoAvaliacao.AprovadaAcustica => [revisar],
            _ => [],
        };
        foreach (var outro in abaixo)
        {
            foreach (var velho in new[] { outro, outro + ".dublagem.json", JsonDublagem.CaminhoAvaliacao(outro) })
            {
                File.Delete(velho);
            }
        }

        return new ResultadoDublagem(destino, relatorio, r.Falas) { Avaliacao = a };
    }
}
