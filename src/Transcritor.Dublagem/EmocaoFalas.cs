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
    /// Com o volume tanto acima do normal (dB), a entrega do ator é grito mesmo sem o tom confirmar: em "Run!" (14 dB, fala
    /// curta demais para medir o tom) e "Eat." (14 dB, tom normal), do Derry, só as duas contas juntas perdiam o grito.
    /// </summary>
    internal const double GritoSoPeloVolumeDb = 10;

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

    /// <summary>Fala com menos tom que isto é sussurro mesmo sem mais ar que o normal (personagem que sussurra quase sempre).</summary>
    internal const double SussurroSemTom = 0.05;

    /// <summary>Quantos dB de ar (<see cref="Entonacao.Ar"/>) acima do normal do personagem valem toda a fração com tom.</summary>
    internal const double SussurroArPorTom = 30;

    /// <summary>
    /// Na fala mais curta que isto (s) o ar não afrouxa o limite, só vale a falta de tom (<see cref="SussurroSemTom"/>): em
    /// meio segundo a medida muda com a janela, e "Guys!", um chamado, saiu sussurrado na dublagem do Derry. Nas falas
    /// comuns dessa duração em How I Met Your Mother, a marcação por engano cai de 8,4% para 2,4%; nenhuma das 74
    /// sussurradas é tão curta.
    /// </summary>
    internal const double SussurroDuracaoMinima = 0.8;

    /// <summary>
    /// O mesmo limite quando a voz foi medida já separada do fundo: sem a música, a fala curta que o ator não sussurra
    /// quase nunca fica sem tom. Em pedaços de 0,3 a 0,7 s das falas da régua, 0,10 na voz separada marca por engano 0,9 a
    /// 1,0% (o 0,05 no canal central, 1,3 a 1,6%) e acha 34 a 42 dos 75 sussurros (29 a 42). Pega "that could stop it.",
    /// do Derry, que se perdia com 0,06.
    /// </summary>
    internal const double SussurroSemTomSeparada = 0.10;

    /// <summary>
    /// O ator sussurra: pouca fração com tom (<see cref="Entonacao.FracaoComTom"/>) para o ar que a voz tem acima do normal
    /// do personagem. Calibrada em falas que a legenda para surdos de How I Met Your Mother marca "(whispering)", contra as
    /// outras dos mesmos 84 episódios: acha 54 de 74 e marca 3,8% das outras; só a fração abaixo de 0,2 achava 49 e marcava
    /// 4,5%. HNR não soma nada, e o volume só serve de teto: fala <see cref="GritoSoPeloVolumeDb"/> acima do normal do
    /// personagem é grito, não sussurro ("Run!", do Derry, fica sem tom na voz separada; nenhum sussurro da régua passa de
    /// 6,4 dB). Com <paramref name="vozSeparada"/> as medidas vêm da voz sem o fundo, que acha mais e erra menos: 54 de 75 e
    /// 1,9% das outras, contra 51 e 3,1% no canal central, nas mesmas falas (docs/modelos.md).
    /// </summary>
    internal static bool Sussurra(
        double? comTom, double? arRelativo, double duracao, double? volumeRelativo = null, bool vozSeparada = false)
    {
        if (volumeRelativo >= GritoSoPeloVolumeDb)
        {
            return false;
        }

        var curta = vozSeparada ? SussurroSemTomSeparada : SussurroSemTom;
        return comTom < (duracao < SussurroDuracaoMinima ? curta : Math.Max((arRelativo ?? 0) / SussurroArPorTom, SussurroSemTom));
    }

    /// <summary>
    /// A entrega como o ator a fez, sem perguntar ao texto (<see cref="OpcoesDublagem.EntregaDoAtor"/>): sussurro pela
    /// medida (<see cref="Sussurra"/>); grito se está ao mesmo tempo mais alta (<see cref="GritoMinimoDb"/>) e mais aguda
    /// (<see cref="GritoMinimoTom"/>) que o normal do personagem, ou muito mais alta (<see cref="GritoSoPeloVolumeDb"/>); senão normal. A emoção continua a do modelo de texto. No
    /// Derry e no Superman (10 min cada), onde ela marca grito a ativação da voz na dublagem profissional é 0,80, contra
    /// 0,72 onde o texto marcava (docs/modelos.md).
    /// </summary>
    internal static EmocaoFala EntregaDoAtor(EmocaoFala? emocao, FalaParaEmocao medida, bool sussurra) =>
        (emocao ?? new EmocaoFala("neutral", "normal")) with
        {
            Entrega = sussurra ? "whisper"
                : medida.VolumeDb >= GritoSoPeloVolumeDb
                    || (medida.VolumeDb >= GritoMinimoDb && medida.TomSemitons >= GritoMinimoTom) ? "shouting"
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
        var volumes = AcimaDoNormal(niveis, personagens);
        var alturas = AcimaDoNormal(tons, personagens);
        return [.. Enumerable.Range(0, n).Select(i => new FalaParaEmocao(
            textos[i],
            volumes[i] is { } v ? Math.Round(v, 1) : null,
            alturas[i] is { } t ? Math.Round(t, 1) : null,
            ritmoMidia is > 0 ? Math.Round(ritmos[i] / ritmoMidia.Value, 2) : 1))];
    }

    /// <summary>
    /// Cada medida menos o normal do personagem: a mediana das falas dele, ou a da mídia se ele tem menos de
    /// <see cref="MinimoFalasPersonagem"/> falas ou de 3 medidas.
    /// </summary>
    internal static double?[] AcimaDoNormal(IReadOnlyList<double?> valores, IReadOnlyList<int> personagens)
    {
        var daMidia = Mediana(valores.OfType<double>());
        var saida = new double?[valores.Count];
        foreach (var grupo in Enumerable.Range(0, valores.Count).GroupBy(i => personagens[i]))
        {
            var membros = grupo.ToList();
            var medidos = membros.Select(i => valores[i]).OfType<double>().ToList();
            var normal = membros.Count >= MinimoFalasPersonagem && medidos.Count >= 3 ? Mediana(medidos) : daMidia;
            foreach (var i in membros)
            {
                saida[i] = valores[i] - normal;
            }
        }

        return saida;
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
