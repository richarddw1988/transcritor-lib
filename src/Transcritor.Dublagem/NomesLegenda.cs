using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Transcritor.Core.Legendas;
using Transcritor.Core.Modelos;

namespace Transcritor.Dublagem;

/// <summary>
/// Nomes que o reconhecimento escreve de um jeito a cada vez, acertados pela legenda embutida no idioma da dublagem quando não
/// há legenda no idioma falado. No Superman, o mesmo país saía "Bravia", "Bravian" e "Baravian", e o mesmo povo, "Gurkos" e
/// "Durkos"; a legenda em português diz "Borávia" e "Ghurkos". Só muda o texto que vai para a tradução; a transcrição fica.
/// </summary>
internal static partial class NomesLegenda
{
    /// <summary>
    /// Semelhança mínima de letras entre o nome ouvido e o da legenda. Em 4 episódios do Malcolm, no Mortal Kombat 2 e no
    /// Superman, os pares de 0,7 para cima são o mesmo nome (ou a tradução dele: "Saturn" e "Saturno"); abaixo aparecem trocas
    /// erradas ("Therese" e "Reese", 0,57).
    /// </summary>
    internal const double SemelhancaMinima = 0.7;

    /// <summary>Folga em volta da legenda (segundos) ao procurar o nome ouvido.</summary>
    internal const double Folga = 1.5;

    /// <summary>Menor nome comparado (letras): em nome curto, uma letra muda a pessoa.</summary>
    internal const int MenorNome = 4;

    /// <summary>Nome ouvido → nome da legenda; vazio se nada se parece.</summary>
    public static IReadOnlyDictionary<string, string> Achar(IReadOnlyList<ItemLegenda> itens, IReadOnlyList<Frase> frases)
    {
        ArgumentNullException.ThrowIfNull(itens);
        ArgumentNullException.ThrowIfNull(frases);
        var textos = itens.Select(i => (i.Inicio, i.Fim, Texto: LegendaSrt.TextoFalado(i))).ToList();
        var naLegenda = textos.SelectMany(t => Palavra().Matches(t.Texto).Select(m => m.Value)).ToList();
        var todas = naLegenda.Select(Chave).ToHashSet(StringComparer.Ordinal);
        var minusculas = naLegenda.Where(p => char.IsLower(p[0])).Select(Chave).ToHashSet(StringComparer.Ordinal);
        var nomes = textos
            .SelectMany(t => NomeNoMeio().Matches(t.Texto).Select(m => m.Value))
            .Where(n => n.Length >= MenorNome && !minusculas.Contains(Chave(n)))
            .ToHashSet(StringComparer.Ordinal);
        var ouvidas = frases.SelectMany(f => f.Palavras)
            .Select(p => (p.Inicio, Texto: Palavra().Match(p.Texto).Value)).Where(p => p.Texto.Length > 0).ToList();
        var comuns = ouvidas.Where(p => char.IsLower(p.Texto[0])).Select(p => Chave(p.Texto)).ToHashSet(StringComparer.Ordinal);

        var votos = new Dictionary<string, List<(string Nome, double Semelhanca)>>(StringComparer.Ordinal);
        foreach (var (inicio, texto) in ouvidas)
        {
            if (texto.Length < MenorNome || !char.IsUpper(texto[0]) || !char.IsLower(texto[1]) || comuns.Contains(Chave(texto)) || todas.Contains(Chave(texto)))
            {
                continue;
            }

            var melhor = textos.Where(t => t.Inicio - Folga < inicio && inicio < t.Fim + Folga)
                .SelectMany(t => Palavra().Matches(t.Texto).Select(m => m.Value)).Where(nomes.Contains).Distinct(StringComparer.Ordinal)
                .Select(n => Comparar(texto, n)).OrderByDescending(c => c.Semelhanca).FirstOrDefault();
            if (melhor.Semelhanca >= SemelhancaMinima)
            {
                (votos.TryGetValue(texto, out var lista) ? lista : votos[texto] = []).Add(melhor);
            }
        }

        return votos.ToDictionary(
            v => v.Key,
            v => v.Value.GroupBy(x => x.Nome, StringComparer.Ordinal).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Max(x => x.Semelhanca)).First().Key,
            StringComparer.Ordinal);
    }

    /// <summary>
    /// As frases com os nomes trocados no texto e nas palavras. A que muda perde a tradução, feita com o nome errado, para ser
    /// traduzida de novo.
    /// </summary>
    public static IReadOnlyList<Frase> Trocar(IReadOnlyList<Frase> frases, IReadOnlyDictionary<string, string> nomes)
    {
        ArgumentNullException.ThrowIfNull(frases);
        ArgumentNullException.ThrowIfNull(nomes);
        string Troca(string texto) => Palavra().Replace(texto, m => nomes.GetValueOrDefault(m.Value, m.Value));
        return nomes.Count == 0
            ? frases
            : [.. frases.Select(f => Troca(f.Texto) is var texto && texto == f.Texto ? f : f with
            {
                Texto = texto,
                Traducao = null,
                Palavras = [.. f.Palavras.Select(p => p with { Texto = Troca(p.Texto) })],
            })];
    }

    /// <summary>
    /// O nome da legenda e a semelhança com o ouvido. O adjetivo do inglês é comparado sem o final e volta com ele: "Baravian"
    /// contra "Borávia" dá "Boravian", sem o acento: com ele, o tradutor escrevia "borávio" e "Boráviano".
    /// </summary>
    internal static (string Nome, double Semelhanca) Comparar(string ouvido, string nome)
    {
        var melhor = (Nome: nome, Semelhanca: Semelhanca(Chave(ouvido), Chave(nome)));
        var m = Adjetivo().Match(ouvido);
        if (!m.Success)
        {
            return melhor;
        }

        var (raiz, plural) = (m.Groups["raiz"].Value, m.Groups["s"].Value);
        var semAcento = SemAcento(nome);
        var candidatos = nome.EndsWith("ia", StringComparison.Ordinal)
            ? (Raiz: raiz + "ia", Nome: semAcento + "n" + plural)
            : (Raiz: raiz, Nome: semAcento + "ian" + plural);
        var s = Semelhanca(Chave(candidatos.Raiz), Chave(nome));
        return s > melhor.Semelhanca ? (candidatos.Nome, s) : melhor;
    }

    private static double Semelhanca(string a, string b)
    {
        var anterior = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var atual = new int[b.Length + 1];
            atual[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                atual[j] = Math.Min(Math.Min(anterior[j] + 1, atual[j - 1] + 1), anterior[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            }

            anterior = atual;
        }

        return 1 - (anterior[^1] / (double)Math.Max(1, Math.Max(a.Length, b.Length)));
    }

    private static string Chave(string texto) => SemAcento(texto).ToLowerInvariant();

    private static string SemAcento(string texto) =>
        string.Concat(texto.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));

    [GeneratedRegex(@"\p{L}+", RegexOptions.CultureInvariant)]
    private static partial Regex Palavra();

    // No meio da frase: no começo, toda palavra tem maiúscula.
    [GeneratedRegex(@"(?<=[\p{L}\p{N},] )\p{Lu}\p{Ll}+", RegexOptions.CultureInvariant)]
    private static partial Regex NomeNoMeio();

    [GeneratedRegex(@"^(?<raiz>\p{L}{3,})ian(?<s>s?)$", RegexOptions.CultureInvariant)]
    private static partial Regex Adjetivo();
}
