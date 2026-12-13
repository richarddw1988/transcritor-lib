using Transcritor.Core.Contratos;

namespace Transcritor.Dublagem;

/// <summary>
/// Emoção de cada fala para a voz dublada (<see cref="OpcoesDublagem.Emocao"/>): o modelo de texto etiqueta cada fala
/// (neutral, happy, sad, angry, scared, surprised; normal, shouting, whisper) pela tradução, pelas vizinhas e pelo volume e
/// tom da fala original em relação ao normal do personagem; a etiqueta vai na instrução do OmniVoice, que tem um
/// adaptador treinado para segui-la (scripts/treino/emocao). As medidas e o pedido são os mesmos do treino: lá, o volume
/// e o tom eram relativos às falas de voz parecida no mesmo título; aqui, às do mesmo personagem.
/// </summary>
internal static class EmocaoFalas
{
    /// <summary>Falas etiquetadas por pedido ao modelo (as mesmas 12 do treino).</summary>
    internal const int PorPedido = 12;

    /// <summary>Falas vizinhas mandadas antes e depois, só como contexto.</summary>
    internal const int Contexto = 3;

    /// <summary>
    /// Personagem com menos falas que isso usa o normal da mídia inteira (no treino, a voz precisava de pelo menos 5
    /// outras falas parecidas).
    /// </summary>
    internal const int MinimoFalasPersonagem = 6;

    /// <summary>Sussurro só fica se a fala original estiver pelo menos tanto abaixo do normal (dB); o mesmo do treino.</summary>
    internal const double SussurroMaximoDb = -4.0;

    /// <summary>Grito só fica com o volume pelo menos tanto acima do normal (dB)...</summary>
    internal const double GritoMinimoDb = 1.5;

    /// <summary>...ou o tom pelo menos tanto acima (semitons).</summary>
    internal const double GritoMinimoTom = 4.0;

    /// <summary>
    /// A entrega confirmada pela medida: o modelo de texto marca grito e sussurro só pelas palavras com frequência
    /// (sussurro em fala de volume normal); sem a medida que confirme, fica normal. As mesmas réguas de
    /// scripts/treino/emocao/etiquetar.py.
    /// </summary>
    internal static EmocaoFala? ConferirEntrega(EmocaoFala? emocao, FalaParaEmocao medida)
    {
        if (emocao is null)
        {
            return null;
        }

        var confirmada = emocao.Entrega switch
        {
            "whisper" => medida.VolumeDb is { } v && v <= SussurroMaximoDb,
            "shouting" => (medida.VolumeDb ?? 0) >= GritoMinimoDb || (medida.TomSemitons ?? 0) >= GritoMinimoTom,
            _ => true,
        };
        return confirmada ? emocao : emocao with { Entrega = "normal" };
    }

    /// <summary>Sussurro lido da voz do ator: fração com tom (<see cref="Entonacao.FracaoComTom"/>) abaixo disto.</summary>
    internal const double SussurroMaximoComTom = 0.2;

    /// <summary>
    /// A entrega como o ator a fez, sem perguntar ao texto (<see cref="OpcoesDublagem.EntregaDoAtor"/>): sussurro se a voz
    /// quase não tem tom; grito se está ao mesmo tempo mais alta (<see cref="GritoMinimoDb"/>) e mais aguda
    /// (<see cref="GritoMinimoTom"/>) que o normal do personagem; senão normal. A emoção continua a do modelo de texto. No
    /// Derry e no Superman (10 min cada), o sussurro acerta 26 de 33 marcadas, e onde ela marca grito a ativação da voz na
    /// dublagem profissional é 0,80, contra 0,72 onde o texto marcava (docs/modelos.md).
    /// </summary>
    internal static EmocaoFala EntregaDoAtor(EmocaoFala? emocao, FalaParaEmocao medida, double? comTom) =>
        (emocao ?? new EmocaoFala("neutral", "normal")) with
        {
            Entrega = comTom < SussurroMaximoComTom ? "whisper"
                : medida.VolumeDb >= GritoMinimoDb && medida.TomSemitons >= GritoMinimoTom ? "shouting"
                : "normal",
        };

    /// <summary>
    /// Volume e tom de cada fala em relação à mediana do personagem (ou da mídia, se ele tem poucas falas medidas) e
    /// ritmo (letras do texto por segundo de boca) em relação à mediana da mídia.
    /// </summary>
    /// <param name="textos">Texto de cada fala (a tradução).</param>
    /// <param name="niveis">Nível da fala original (dB, <see cref="VozGerada.Nivel(ReadOnlySpan{short}, int)"/>).</param>
    /// <param name="tons">Tom da fala original (semitons, <see cref="Entonacao.Tom"/>).</param>
    /// <param name="duracoes">Tempo da boca de cada fala (segundos).</param>
    /// <param name="personagens">Personagem de cada fala (o mesmo para todas, sem personagens).</param>
    internal static FalaParaEmocao[] Medidas(
        IReadOnlyList<string> textos, IReadOnlyList<double?> niveis, IReadOnlyList<double?> tons, IReadOnlyList<double> duracoes,
        IReadOnlyList<int> personagens)
    {
        var n = textos.Count;
        var ritmos = Enumerable.Range(0, n).Select(i => textos[i].Count(char.IsLetterOrDigit) / Math.Max(0.3, duracoes[i])).ToArray();
        var ritmoMidia = Mediana(ritmos);
        var nivelMidia = Mediana(niveis.Where(v => v is not null).Select(v => v!.Value));
        var tomMidia = Mediana(tons.Where(v => v is not null).Select(v => v!.Value));
        var saida = new FalaParaEmocao[n];
        foreach (var grupo in Enumerable.Range(0, n).GroupBy(i => personagens[i]))
        {
            var membros = grupo.ToList();
            var nivelBase = Base(membros.Select(i => niveis[i]), membros.Count, nivelMidia);
            var tomBase = Base(membros.Select(i => tons[i]), membros.Count, tomMidia);
            foreach (var i in membros)
            {
                saida[i] = new FalaParaEmocao(
                    textos[i],
                    niveis[i] is { } v && nivelBase is { } nb ? Math.Round(v - nb, 1) : null,
                    tons[i] is { } t && tomBase is { } tb ? Math.Round(t - tb, 1) : null,
                    ritmoMidia is > 0 ? Math.Round(ritmos[i] / ritmoMidia.Value, 2) : 1);
            }
        }

        return saida;

        static double? Base(IEnumerable<double?> valores, int falas, double? daMidia)
        {
            var medidos = valores.Where(v => v is not null).Select(v => v!.Value).ToList();
            return falas >= MinimoFalasPersonagem && medidos.Count >= 3 ? Mediana(medidos) : daMidia;
        }
    }

    /// <summary>Pedidos de <see cref="PorPedido"/> falas, cada um com <see cref="Contexto"/> vizinhas de cada lado.</summary>
    internal static IEnumerable<(int Inicio, PedidoEmocao Pedido)> Pedidos(IReadOnlyList<FalaParaEmocao> falas)
    {
        for (var ini = 0; ini < falas.Count; ini += PorPedido)
        {
            var fim = Math.Min(ini + PorPedido, falas.Count);
            var antes = Enumerable.Range(Math.Max(0, ini - Contexto), ini - Math.Max(0, ini - Contexto)).Select(j => falas[j].Texto).ToList();
            var depois = Enumerable.Range(fim, Math.Min(falas.Count, fim + Contexto) - fim).Select(j => falas[j].Texto).ToList();
            yield return (ini, new PedidoEmocao(antes, falas.Skip(ini).Take(fim - ini).ToList(), depois));
        }
    }

    /// <summary>
    /// Etiqueta que vai na instrução ("angry", "angry, shouting", "whisper"), na ordem do treino; nula se neutra e normal.
    /// </summary>
    internal static string? Etiqueta(EmocaoFala? emocao)
    {
        if (emocao is null)
        {
            return null;
        }

        var partes = new List<string>(2);
        if (emocao.Emocao != "neutral")
        {
            partes.Add(emocao.Emocao);
        }

        if (emocao.Entrega != "normal")
        {
            partes.Add(emocao.Entrega);
        }

        return partes.Count == 0 ? null : string.Join(", ", partes);
    }

    /// <summary>A instrução da fala clonada ("portuguese accent") com a etiqueta no fim, como no treino.</summary>
    internal static string? Instrucao(string? instrucao, string? etiqueta) =>
        etiqueta is null ? instrucao : string.IsNullOrWhiteSpace(instrucao) ? etiqueta : $"{instrucao}, {etiqueta}";

    private static double? Mediana(IEnumerable<double> valores)
    {
        var v = valores.Order().ToList();
        if (v.Count == 0)
        {
            return null;
        }

        return v.Count % 2 == 1 ? v[v.Count / 2] : (v[(v.Count / 2) - 1] + v[v.Count / 2]) / 2;
    }
}
