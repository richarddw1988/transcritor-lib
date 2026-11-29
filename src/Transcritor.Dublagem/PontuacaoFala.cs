using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Transcritor.Core.Contratos;

namespace Transcritor.Dublagem;

/// <summary>
/// Notas de uma fala a partir das medidas locais (<see cref="AvaliacaoDublagem"/>). As réguas vêm de
/// <see cref="OpcoesAvaliacaoDublagem"/>, calibradas na dublagem profissional do Malcolm: a dublagem humana troca de
/// idioma e de ator e ainda assim é a referência do que é natural, então o que cabe na variação dela (entre idiomas)
/// vale 10. Tom e volume que variam não viram nota de emoção (pedido do usuário, 2026-11-29): a emoção só vem de um
/// <see cref="IAvaliadorEmocao"/> validado.
/// </summary>
internal static partial class PontuacaoFala
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// Formas faladas que o Whisper escreve de um jeito e a dublagem de outro ("tá"/"está", "pra"/"para"): os dois lados
    /// viram a mesma palavra antes de contar o erro.
    /// </summary>
    private static readonly Dictionary<string, string> Falado = new(StringComparer.Ordinal)
    {
        ["ta"] = "esta", ["tao"] = "estao", ["to"] = "estou", ["tava"] = "estava", ["tavam"] = "estavam", ["pra"] = "para",
        ["pro"] = "para", ["pros"] = "para", ["pras"] = "para", ["ce"] = "voce", ["oce"] = "voce", ["ne"] = "nao e",
        ["okay"] = "ok", ["oke"] = "ok",
    };

    /// <summary>Notas da fala; nulo se nada foi medido.</summary>
    /// <param name="medidas">Medidas acústicas das duas vozes; nulas se o medidor não respondeu.</param>
    /// <param name="texto">Texto da dublagem.</param>
    /// <param name="ouvido">O que o Whisper ouviu na voz dublada; nulo sem Whisper.</param>
    /// <param name="sentido">Conferência do sentido; nula sem o modelo de linguagem.</param>
    /// <param name="emocao">Nota de um avaliador de emoção validado; nula = não avaliada.</param>
    /// <param name="o">Réguas.</param>
    internal static NotasFala? Pontuar(
        MedidasFala? medidas, string texto, string? ouvido, SentidoConferido? sentido, double? emocao, OpcoesAvaliacaoDublagem o)
    {
        ArgumentNullException.ThrowIfNull(o);
        if (medidas is null && ouvido is null && sentido is null && emocao is null)
        {
            return null;
        }

        var problemas = new List<string>();
        var grave = false;
        double? naturalidade = null, entonacao = null, intensidade = null, ritmo = null, inteligibilidade = null, fidelidade = null;
        if (medidas is { Original: var orig, Dublada: var dub })
        {
            if (dub.FalaSegundos <= 0)
            {
                if (orig.FalaSegundos > 0.3)
                {
                    grave = true;
                    problemas.Add("sem voz dublada no trecho em que o ator fala");
                }
            }
            else
            {
                if (dub.Utmos is { } u)
                {
                    naturalidade = Limitar(10 * (u - o.UtmosZero) / (o.UtmosDez - o.UtmosZero));
                    if (naturalidade < o.NotaMinima)
                    {
                        problemas.Add($"voz pouco natural (UTMOS {N(u, "0.00")}; a dublagem profissional fica em {N(o.UtmosDez, "0.0")})");
                    }
                }

                if (orig.TomFaixa is { } tomOrig && dub.TomFaixa is { } tomDub)
                {
                    entonacao = NaFaixa((tomDub + 0.5) / (tomOrig + 0.5), o.RazaoTom, o.ToleranciaRazao);
                    if (tomDub < o.TomPlano && tomOrig > 2 * o.TomPlano)
                    {
                        problemas.Add($"entonação plana (tom varia {N(tomDub, "0.0")} semitons; o ator, {N(tomOrig, "0.0")})");
                    }
                    else if (entonacao < o.NotaMinima)
                    {
                        problemas.Add(tomDub < tomOrig
                            ? $"entonação varia menos que a do ator ({N(tomDub, "0.0")} contra {N(tomOrig, "0.0")} semitons)"
                            : $"entonação varia mais que a do ator ({N(tomDub, "0.0")} contra {N(tomOrig, "0.0")} semitons)");
                    }
                }

                if (orig.IntensidadeFaixa is { } volOrig && dub.IntensidadeFaixa is { } volDub)
                {
                    intensidade = NaFaixa((volDub + 1) / (volOrig + 1), o.RazaoIntensidade, o.ToleranciaRazao);
                    if (intensidade < o.NotaMinima)
                    {
                        problemas.Add(volDub < volOrig
                            ? $"volume varia menos que o do ator ({N(volDub, "0")} contra {N(volOrig, "0")} dB)"
                            : $"volume varia mais que o do ator ({N(volDub, "0")} contra {N(volOrig, "0")} dB)");
                    }
                }

                if (orig.SilabasPorSegundo is > 0 and var silOrig && dub.SilabasPorSegundo is > 0 and var silDub)
                {
                    ritmo = NaFaixa(silDub / silOrig, o.RazaoSilabas, o.ToleranciaRazao);
                    if (ritmo < o.NotaMinima)
                    {
                        problemas.Add(silDub > silOrig
                            ? $"fala corrida ({N(silDub, "0.0")} sílabas/s; o ator, {N(silOrig, "0.0")})"
                            : $"fala arrastada ({N(silDub, "0.0")} sílabas/s; o ator, {N(silOrig, "0.0")})");
                    }
                }

                var pausasAMais = dub.Pausas - orig.Pausas;
                if (pausasAMais >= 2 && dub.PausasSegundos - orig.PausasSegundos > 0.4)
                {
                    ritmo = Math.Min(ritmo ?? 10, Limitar(10 - (2 * pausasAMais)));
                    problemas.Add($"{pausasAMais} pausas que o ator não fez");
                }
            }
        }

        double? erro = null;
        if (ouvido is not null)
        {
            erro = ErroPalavras(texto, ouvido);
            inteligibilidade = Limitar(10 * (1 - (erro.Value / o.ErroPalavrasZero)));
            if (erro >= o.ErroPalavrasGrave)
            {
                grave = true;
                problemas.Add($"a voz não diz o texto (o Whisper ouviu \"{ouvido.Trim()}\")");
            }
            else if (inteligibilidade < o.NotaMinima)
            {
                problemas.Add($"palavras trocadas ou engolidas (o Whisper ouviu \"{ouvido.Trim()}\")");
            }
        }

        if (sentido is not null)
        {
            fidelidade = Limitar(sentido.Nota);
            if (!sentido.Mantido && sentido.Nota <= o.FidelidadeGrave)
            {
                grave = true;
                problemas.Add("sentido diferente do original" + (string.IsNullOrWhiteSpace(sentido.Problema) ? string.Empty : $": {sentido.Problema.Trim()}"));
            }
            else if (fidelidade < o.NotaMinima && !string.IsNullOrWhiteSpace(sentido.Problema))
            {
                problemas.Add($"sentido: {sentido.Problema.Trim()}");
            }
        }

        var medidas6 = new[] { naturalidade, entonacao, intensidade, ritmo, inteligibilidade, fidelidade }.Where(n => n is not null).Select(n => n!.Value).ToList();
        return new NotasFala
        {
            Naturalidade = Arredondar(naturalidade),
            Entonacao = Arredondar(entonacao),
            Intensidade = Arredondar(intensidade),
            Ritmo = Arredondar(ritmo),
            Inteligibilidade = Arredondar(inteligibilidade),
            Fidelidade = Arredondar(fidelidade),
            Emocao = Arredondar(emocao),
            Geral = medidas6.Count == 0 ? 0 : Math.Round(medidas6.Average(), 2),
            ProblemaGrave = grave,
            Problemas = problemas,
            Ouvido = ouvido?.Trim(),
            ErroPalavras = erro is null ? null : Math.Round(erro.Value, 3),
            ProblemaSentido = string.IsNullOrWhiteSpace(sentido?.Problema) ? null : sentido.Problema.Trim(),
            Medidas = medidas,
        };
    }

    /// <summary>
    /// 10 com a razão dentro de [<c>faixa[0]</c>, <c>faixa[1]</c>]; fora, cai em linha reta com a distância em oitavas
    /// (log2) até 0 a <paramref name="tolerancia"/> oitavas do limite.
    /// </summary>
    internal static double NaFaixa(double razao, IReadOnlyList<double> faixa, double tolerancia)
    {
        ArgumentNullException.ThrowIfNull(faixa);
        if (razao <= 0 || double.IsNaN(razao))
        {
            return 0;
        }

        var (baixo, alto) = (faixa[0], faixa[1]);
        var fora = razao < baixo ? Math.Log2(baixo / razao) : razao > alto ? Math.Log2(razao / alto) : 0;
        return Limitar(10 * (1 - (fora / Math.Max(1e-6, tolerancia))));
    }

    /// <summary>Erro de palavras (distância de edição entre as palavras / palavras do texto), de 0 a 1.</summary>
    internal static double ErroPalavras(string texto, string ouvido)
    {
        var r = Palavras(texto);
        var h = Palavras(ouvido);
        if (r.Count == 0)
        {
            return h.Count == 0 ? 0 : 1;
        }

        var anterior = new int[h.Count + 1];
        var atual = new int[h.Count + 1];
        for (var j = 0; j <= h.Count; j++)
        {
            anterior[j] = j;
        }

        for (var i = 1; i <= r.Count; i++)
        {
            atual[0] = i;
            for (var j = 1; j <= h.Count; j++)
            {
                var troca = anterior[j - 1] + (string.Equals(r[i - 1], h[j - 1], StringComparison.Ordinal) ? 0 : 1);
                atual[j] = Math.Min(troca, Math.Min(anterior[j] + 1, atual[j - 1] + 1));
            }

            (anterior, atual) = (atual, anterior);
        }

        return Math.Min(1, anterior[h.Count] / (double)r.Count);
    }

    /// <summary>Palavras sem acento, pontuação e maiúsculas, com as formas faladas trocadas pela escrita.</summary>
    internal static List<string> Palavras(string texto)
    {
        var sem = new StringBuilder();
        foreach (var c in (texto ?? string.Empty).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                sem.Append(char.ToLowerInvariant(c));
            }
        }

        return [.. NaoPalavra().Split(sem.ToString())
            .Where(p => p.Length > 0)
            .SelectMany(p => (Falado.TryGetValue(p, out var escrita) ? escrita : p).Split(' '))];
    }

    private static double Limitar(double v) => Math.Clamp(v, 0, 10);

    private static double? Arredondar(double? v) => v is null ? null : Math.Round(v.Value, 2);

    private static string N(double v, string formato) => v.ToString(formato, Br);

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex NaoPalavra();
}
