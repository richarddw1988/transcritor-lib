using System.Globalization;
using System.Text;

namespace Transcritor.Dublagem;

/// <summary>
/// Conferências baratas (sem modelo) da tradução antes de dublar. Pegam os erros medidos na dublagem do curso de 6 h:
/// loops (a mesma frase repetida até 5 vezes, 29,8 s de voz para 4,8 s), tradução que copia a frase seguinte e
/// tradução muito mais curta ou mais longa que o original.
/// </summary>
internal static class RevisaoTraducao
{
    internal const string Repeticao = "repetição";
    internal const string Tamanho = "tamanho fora do normal";
    internal const string CopiouSeguinte = "copiou a frase seguinte";
    internal const string Vazia = "vazia";
    internal const string RespostaModelo = "resposta do modelo";

    /// <summary>
    /// Frases com que o modelo de tradução responde em vez de traduzir. No Malcolm, o trecho cantado "I" virou "Please
    /// provide the Brazilian Portuguese text you would like me to translate." (1 em 537 frases traduzidas medidas).
    /// "I'm sorry" não entra: é tradução comum ("Eu também sinto muito").
    /// </summary>
    private static readonly string[] Respostas =
    [
        "please provide", "would like me to translate", "here is the translation", "as an ai",
        "forneça o texto", "por favor, forneça", "gostaria que eu traduz", "aqui está a tradução",
    ];

    /// <summary>Problema da tradução (nulo se nenhum).</summary>
    /// <param name="original">Frase original.</param>
    /// <param name="traducao">Tradução dela.</param>
    /// <param name="traducaoSeguinte">Tradução da frase seguinte (nula na última).</param>
    internal static string? Problema(string original, string? traducao, string? traducaoSeguinte)
    {
        if (string.IsNullOrWhiteSpace(traducao))
        {
            return Vazia;
        }

        if (Respostas.Any(r => traducao.Contains(r, StringComparison.OrdinalIgnoreCase)))
        {
            return RespostaModelo;
        }

        if (TemRepeticao(traducao))
        {
            return Repeticao;
        }

        if (Copiou(traducao, traducaoSeguinte))
        {
            return CopiouSeguinte;
        }

        var razao = traducao.Trim().Length / (double)Math.Max(1, original.Trim().Length);
        if (original.Trim().Length >= 20 && (razao < 0.5 || razao > 2.0))
        {
            return Tamanho;
        }

        // Frase curta demais para a regra acima: muitas palavras a mais também é problema ("I" → 13 palavras).
        return Palavras(traducao).Count > (2 * Palavras(original).Count) + 4 ? Tamanho : null;
    }

    /// <summary>
    /// Texto pronto para a voz: sem marcação de ênfase que o modelo de tradução às vezes põe ("everything *about* me", no
    /// Malcolm) e que a voz poderia ler; espaços repetidos viram um.
    /// </summary>
    internal static string ParaFala(string texto) =>
        string.Join(' ', texto.Replace("*", string.Empty, StringComparison.Ordinal).Replace("`", string.Empty, StringComparison.Ordinal)
            .Replace("~", string.Empty, StringComparison.Ordinal)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim('_')).Where(p => p.Length > 0));

    /// <summary>
    /// Frase igual à anterior, colada nela (menos de 0,3 s depois) e curta demais para ter sido falada (menos de 0,35 s):
    /// repetição inventada pelo reconhecimento. No 1º minuto do curso, "Okay." em 50,67–50,91 s e de novo em 50,91–51,05 s
    /// (confiança 0,65); transcrito de novo isolado, o trecho tem um "okay" só, e a dublagem dizia "Ok. Ok.".
    /// </summary>
    internal static bool RepeticaoInventada(Core.Modelos.Frase anterior, Core.Modelos.Frase frase) =>
        frase.Fim - frase.Inicio < 0.35
        && frase.Inicio - anterior.Fim < 0.3
        && Palavras(frase.Texto).SequenceEqual(Palavras(anterior.Texto));

    /// <summary>Copiou a frase seguinte: a tradução da seguinte (5+ palavras) aparece inteira no fim desta.</summary>
    internal static bool Copiou(string traducao, string? traducaoSeguinte)
    {
        if (string.IsNullOrWhiteSpace(traducaoSeguinte))
        {
            return false;
        }

        var seguinte = Palavras(traducaoSeguinte);
        var esta = Palavras(traducao);
        if (seguinte.Count < 5 || esta.Count <= seguinte.Count)
        {
            return false;
        }

        return string.Join(' ', esta).Contains(string.Join(' ', seguinte), StringComparison.Ordinal);
    }

    /// <summary>
    /// Palavra abreviada no meio do texto: termina em ponto e a seguinte começa com minúscula ("Alim. a descartar", que
    /// o modelo escreveu ao encurtar "alimentos sendo descartados" no Malcolm). A voz leria a abreviação como está.
    /// </summary>
    internal static bool TemAbreviacao(string texto)
    {
        var p = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i + 1 < p.Length; i++)
        {
            if (p[i].Length >= 2 && p[i].EndsWith('.') && !p[i].EndsWith("..", StringComparison.Ordinal)
                && char.IsLetter(p[i][^2]) && char.IsLower(p[i + 1][0]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Números da versão nova que a tradução completa não tem ("(71)" que o modelo pôs no fim, por exemplo).</summary>
    internal static bool TemNumeroNovo(string completa, string nova)
    {
        var numeros = new HashSet<string>(Palavras(completa).Where(p => p.Any(char.IsDigit)), StringComparer.Ordinal);
        return Palavras(nova).Any(p => p.Any(char.IsDigit) && !numeros.Contains(p));
    }

    /// <summary>
    /// Muletas e palavras de ligação que a versão longa pode trazer sem mudar o sentido (em minúsculas, com 4+ letras; as
    /// menores não contam como conteúdo).
    /// </summary>
    private static readonly HashSet<string> Muletas = new(StringComparer.Ordinal)
    {
        "olha", "então", "entao", "mesmo", "sabe", "agora", "afinal", "assim", "ainda", "aqui", "isso", "pois", "certo", "claro",
        "nossa", "puxa", "cara", "gente", "tudo", "esse", "essa", "este", "esta", "você", "voce", "vocês", "voces", "eles", "elas",
        "really", "then", "okay", "right", "well", "just", "there", "here", "yeah", "that", "this", "they", "them", "your", "come",
    };

    /// <summary>
    /// Palavra de conteúdo (4+ letras), comparada pelas 5 primeiras letras sem acento: "renovo" e "renovado" contam como a
    /// mesma.
    /// </summary>
    private static string Raiz(string palavra)
    {
        var semAcento = new string(palavra.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        return semAcento.Length > 5 ? semAcento[..5] : semAcento;
    }

    /// <summary>Palavras de conteúdo da tradução que sumiram na versão nova.</summary>
    internal static IReadOnlyList<string> ConteudoFaltando(string traducao, string nova)
    {
        var nas = new HashSet<string>(Palavras(nova).Where(p => p.Length >= 4).Select(Raiz), StringComparer.Ordinal);
        return Palavras(traducao).Where(p => p.Length >= 4 && !nas.Contains(Raiz(p))).ToList();
    }

    /// <summary>Palavras de conteúdo novas (não estão na tradução e não são muletas).</summary>
    internal static IReadOnlyList<string> ConteudoNovo(string traducao, string nova)
    {
        var tinha = new HashSet<string>(Palavras(traducao).Where(p => p.Length >= 4).Select(Raiz), StringComparer.Ordinal);
        return Palavras(nova).Where(p => p.Length >= 4 && !tinha.Contains(Raiz(p)) && !Muletas.Contains(p)).ToList();
    }

    /// <summary>A mesma sequência de 4 palavras 3 vezes ou mais, ou a mesma oração (5+ palavras) duas vezes.</summary>
    internal static bool TemRepeticao(string texto)
    {
        var p = Palavras(texto);
        var contagem = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i + 4 <= p.Count; i++)
        {
            var chave = string.Join(' ', p.Skip(i).Take(4));
            contagem[chave] = contagem.GetValueOrDefault(chave) + 1;
            if (contagem[chave] >= 3)
            {
                return true;
            }
        }

        var oracoes = texto.Split(['.', '!', '?', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(o => string.Join(' ', Palavras(o)))
            .Where(o => o.Count(c => c == ' ') >= 4)
            .ToList();
        return oracoes.Count != oracoes.Distinct(StringComparer.Ordinal).Count();
    }

    /// <summary>
    /// Termos que a versão curta da tradução precisa manter: números, siglas e nomes técnicos (letra maiúscula fora do
    /// começo, ponto no meio, como "settings.json") e palavras que ficaram iguais ao original (termos em inglês).
    /// </summary>
    internal static IReadOnlyList<string> TermosObrigatorios(string original, string traducao)
    {
        var doOriginal = new HashSet<string>(Palavras(original), StringComparer.Ordinal);
        var termos = new List<string>();
        var primeira = true;
        foreach (var bruta in traducao.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var t = bruta.Trim('"', '“', '”', '\'', ',', ';', ':', '!', '?', '(', ')', '.');
            var comecoFrase = primeira;
            primeira = bruta.EndsWith('.') || bruta.EndsWith('!') || bruta.EndsWith('?');
            if (t.Length == 0)
            {
                continue;
            }

            var tecnico = t.Any(char.IsDigit)
                || t.Contains('.', StringComparison.Ordinal)
                || t.Skip(1).Any(char.IsUpper)
                || (!comecoFrase && char.IsUpper(t[0]) && t.Length > 1)
                || (t.Length >= 4 && doOriginal.Contains(Normalizar(t)) && char.IsUpper(t[0]));
            if (tecnico && !termos.Contains(t, StringComparer.OrdinalIgnoreCase))
            {
                termos.Add(t);
            }
        }

        return termos;
    }

    /// <summary>Termos de <see cref="TermosObrigatorios"/> que faltam na versão curta.</summary>
    internal static IReadOnlyList<string> TermosFaltando(string original, string traducao, string curta)
    {
        var curtaNormal = " " + string.Join(' ', Palavras(curta)) + " ";
        return TermosObrigatorios(original, traducao)
            .Where(t => !curtaNormal.Contains(" " + string.Join(' ', Palavras(t)) + " ", StringComparison.Ordinal))
            .ToList();
    }

    internal static List<string> Palavras(string texto) =>
        texto.Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries)
            .Select(Normalizar)
            .Where(p => p.Length > 0)
            .ToList();

    private static string Normalizar(string palavra)
    {
        var sb = new StringBuilder(palavra.Length);
        foreach (var c in palavra.ToLower(CultureInfo.InvariantCulture))
        {
            if (char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '\'')
            {
                sb.Append(c);
            }
        }

        return sb.ToString().Trim('.', '-', '\'');
    }
}
