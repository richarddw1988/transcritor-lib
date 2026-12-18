using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Transcritor.Dublagem;

/// <summary>
/// Conferências baratas (sem modelo) da tradução antes de dublar. Pegam os erros medidos na dublagem do curso de 6 h:
/// loops (a mesma frase repetida até 5 vezes, 29,8 s de voz para 4,8 s), tradução que copia a frase seguinte e
/// tradução muito mais curta ou mais longa que o original.
/// </summary>
internal static partial class RevisaoTraducao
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
    /// Malcolm) e que a voz poderia ler, e com espaços repetidos virando um. A forma dos dois gêneros ("tê-lo(a)") fica
    /// para <see cref="Generos"/>, quando já se sabe com quem a fala é. As abreviações de tratamento e "EUA" saem por extenso
    /// (<see cref="PorExtenso"/>), aqui e não só na voz, para as sílabas contadas no encaixe serem as que se falam.
    /// </summary>
    internal static string ParaFala(string texto) =>
        string.Join(' ', PorExtenso(texto)
            .Replace("*", string.Empty, StringComparison.Ordinal).Replace("`", string.Empty, StringComparison.Ordinal)
            .Replace("~", string.Empty, StringComparison.Ordinal)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim('_')).Where(p => p.Length > 0));

    /// <summary>
    /// A tradução da palavra anterior para a mesma palavra dita de novo ("Eat." "Come!" e depois "eat." → "come."), ou nulo se não
    /// é a mesma palavra sozinha nas duas falas. O começo segue a fala (minúscula na continuação) e a pontuação é a dela.
    /// </summary>
    internal static string? PalavraRepetida(string originalAntes, string? traducaoAntes, string original, string? traducao)
    {
        if (Palavras(original) is not [var dita] || Palavras(originalAntes) is not [var antes]
            || !string.Equals(antes, dita, StringComparison.OrdinalIgnoreCase) || traducaoAntes is not { Length: > 0 } t || Palavras(t) is not [_])
        {
            return null;
        }

        var palavra = t.TrimEnd('.', '!', '?', ',', '…').Trim();
        if (palavra.Length == 0)
        {
            return null;
        }

        if (char.IsLower(original.TrimStart()[0]))
        {
            palavra = char.ToLowerInvariant(palavra[0]) + palavra[1..];
        }

        return palavra + (traducao?.TrimEnd() is { Length: > 0 } x && ".!?,…".Contains(x[^1], StringComparison.Ordinal) ? x[^1].ToString() : ".");
    }

    /// <summary>
    /// Só "estou" → "tô", "está" → "tá" e "estava" → "tava" (<see cref="LegendaFalada"/>), para a fala que o modelo traduziu: "Nada
    /// está errado." logo depois de "Não tô bravo." (Superman, 5:58).
    /// </summary>
    internal static string EstarFalado(string texto) =>
        EstarOuPara().Replace(texto, m => m.Value.ToLowerInvariant() switch
        {
            "estou" => char.IsUpper(m.Value[0]) ? "Tô" : "tô",
            "está" => char.IsUpper(m.Value[0]) ? "Tá" : "tá",
            "estava" => char.IsUpper(m.Value[0]) ? "Tava" : "tava",
            _ => m.Value,
        });

    /// <summary>
    /// A legenda escrita no jeito falado, só com as trocas que não mudam o sentido: "estou" → "tô", "está" → "tá", "estava" → "tava",
    /// "isto" → "isso", "para" → "pra" ("para o" → "pro") e "eu o prendi" → "eu prendi ele". A IA que ouviu o Superman apontou oito falas da legenda que soam lidas;
    /// as outras pedem reescrita, que o modelo já estragou antes.
    /// </summary>
    /// <param name="texto">O texto da legenda.</param>
    /// <param name="original">
    /// A fala em inglês: com "you" de objeto, "levá-los" vira "levar vocês" ("It'll take you."); sem ela, a ênclise fica.
    /// </param>
    internal static string LegendaFalada(string texto, string original = "") =>
        PronomeAntes().Replace(
            EstarOuPara().Replace(FalaEscrita(VoceObjeto().IsMatch(original) ? Enclise().Replace(texto, ComVoce) : texto, original), m => (char.IsUpper(m.Value[0]), m.Value.ToLowerInvariant()) switch
            {
                (var maiuscula, "estou") => maiuscula ? "Tô" : "tô",
                (var maiuscula, "está") => maiuscula ? "Tá" : "tá",
                (var maiuscula, "estava") => maiuscula ? "Tava" : "tava",
                (var maiuscula, "isto") => maiuscula ? "Isso" : "isso",
                (var maiuscula, "para o") => maiuscula ? "Pro" : "pro",
                (var maiuscula, "para os") => maiuscula ? "Pros" : "pros",
                (var maiuscula, "para as") => maiuscula ? "Pras" : "pras",
                (var maiuscula, _) => maiuscula ? "Pra" : "pra",
            }),
            m => $"{m.Groups["quem"].Value} {m.Groups["verbo"].Value} {m.Groups["p"].Value switch { "o" => "ele", "a" => "ela", "os" => "eles", _ => "elas" }}");

    /// <summary>
    /// Formas de texto escrito que valem para qualquer verbo: "metendo-se" → "se metendo", "irão voltar" → "vão voltar" e "causará" →
    /// "vai causar". "Hm?" vira "Hã?", porque a voz não sabe dizer murmúrio sem vogal. Troca de uma palavra ou expressão só não entra
    /// aqui: ver <see cref="PeloOriginal"/>.
    /// </summary>
    /// <param name="texto">O texto em português.</param>
    /// <param name="original">A fala em inglês: só com futuro nela "estaremos" vira "vamos estar" (<see cref="FuturoDoOriginal"/>).</param>
    internal static string FalaEscrita(string texto, string original = "")
    {
        if (Murmurio().IsMatch(texto))
        {
            return "Hã?";
        }

        if (FuturoNoOriginal().IsMatch(original))
        {
            texto = FuturoDoOriginal().Replace(texto, m =>
            {
                var ir = m.Groups["t"].Value switch { "ei" => "vou", "ão" => "vão", _ => "vamos" };
                var verbo = m.Groups["v"].Value.ToLowerInvariant() switch { "fa" => "fazer", "di" => "dizer", "tra" => "trazer", var v => v + "r" };
                ir = char.IsUpper(m.Value[0]) ? char.ToUpperInvariant(ir[0]) + ir[1..] : ir;
                return $"{ir} {(m.Groups["p"].Success ? m.Groups["p"].Value.ToLowerInvariant() + " " : string.Empty)}{verbo}";
            });
        }

        texto = Imperativo().Replace(texto, m => m.Groups["p"].Value + ImperativosFalados[m.Groups["v"].Value]);
        texto = ImperativoNegativo().Replace(texto, m =>
            m.Groups["p"].Value + ImperativosFalados[char.ToUpperInvariant(m.Groups["v"].Value[0]) + m.Groups["v"].Value[1..]].ToLowerInvariant());
        return EmUm().Replace(
            FuturoDeLegenda().Replace(
                Futuro().Replace(
                    GerundioPronome().Replace(texto, m => $"{m.Groups["p"].Value} {m.Groups["verbo"].Value}"),
                    m => m.Value switch { "irão" => "vão", "irá" => "vai", "irei" => "vou", _ => "vamos" }),
                m => $"vai {(m.Groups["p"].Success ? m.Groups["p"].Value + " " : string.Empty)}{(m.Groups["v"].Value switch { "fa" => "fazer", "di" => "dizer", "tra" => "trazer", var v => v + "r" })}"),
            m => m.Value[0] == 'E' ? "Num" : "num");
    }

    /// <summary>
    /// Imperativo escrito no começo da frase, solto ou seguido do resto ("Pare, é... o quê?", "Espere.", "Coma tudo.") vira o falado ("Para", "Espera",
    /// "Come"): nas legendas de 5 títulos de fora (malcolm, Mortal Kombat 2, sorveteiro, céu, truque) aparece 29 vezes, a
    /// maior parte "Espere", "Escute" e "Pare". "Entre" e "Sente" ficam fora, por serem também preposição e verbo sentir.
    /// </summary>
    private static readonly Dictionary<string, string> ImperativosFalados = new(StringComparer.Ordinal)
    {
        ["Pare"] = "Para", ["Espere"] = "Espera", ["Escute"] = "Escuta", ["Olhe"] = "Olha", ["Fique"] = "Fica", ["Deixe"] = "Deixa",
        ["Pegue"] = "Pega", ["Tente"] = "Tenta", ["Levante"] = "Levanta", ["Volte"] = "Volta", ["Segure"] = "Segura",
        ["Solte"] = "Solta", ["Largue"] = "Larga", ["Acorde"] = "Acorda", ["Ande"] = "Anda", ["Coma"] = "Come", ["Corra"] = "Corre",
        ["Abra"] = "Abre", ["Saia"] = "Sai", ["Beba"] = "Bebe", ["Desça"] = "Desce", ["Suba"] = "Sobe",
    };

    [GeneratedRegex(@"(?<p>^|[.!?…]\s+|^-\s*)(?<v>Pare|Espere|Escute|Olhe|Fique|Deixe|Pegue|Tente|Levante|Volte|Segure|Solte|Largue|Acorde|Ande|Coma|Corra|Abra|Saia|Beba|Desça|Suba)(?=\s*[,.!…]|\s*$|\s+\p{Ll})", RegexOptions.CultureInvariant)]
    private static partial Regex Imperativo();

    /// <summary>
    /// O mesmo com "Não" na frente ("Não deixe que a carne esfrie." → "Não deixa que a carne esfrie.", Derry 8:28): 3 vezes nas
    /// legendas de prova e nas dos dois títulos medidos ("Não fique nervoso.", "Não saia sem ela, tá?"), todas no registro falado.
    /// </summary>
    [GeneratedRegex(@"(?<p>(?:^|[.!?…]\s+|^-\s*)Não\s+)(?<v>pare|espere|escute|olhe|fique|deixe|pegue|tente|levante|volte|segure|solte|largue|acorde|ande|coma|corra|abra|saia|beba|desça|suba)(?=\s*[,.!…]|\s*$|\s+\p{Ll})", RegexOptions.CultureInvariant)]
    private static partial Regex ImperativoNegativo();

    [GeneratedRegex(@"\b(?:will|won't|shall|gonna|going to)\b|'ll\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FuturoNoOriginal();

    /// <summary>
    /// "Estaremos", "voltarei", "perceberão". Sozinhas confundem com outras formas ("queremos", "tirei", "camarão"), por isso só valem com
    /// "will" ou "going to" no inglês: em Malcolm e Mortal Kombat 2 (2026-12-17), 31 falas assim, todas futuro de verdade.
    /// </summary>
    [GeneratedRegex(@"\b(?:(?<p>me|te|se|nos|lhe) )?(?<!\b[oa]s? )(?!(?:queremos|iremos|irei|irão)\b)(?<v>\p{L}+[aei]|fa|di|tra)r(?<t>ei|emos|ão)\b(?!-)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FuturoDoOriginal();

    /// <summary>"em um carro" → "num carro". Antes de tempo fica: "em uma hora" é daqui a uma hora.</summary>
    [GeneratedRegex(@"\b[Ee]m um(?=a?\b)(?!a? (?:segund|minut|hora|dia|semana|m[êe]s|ano|instante|momento))", RegexOptions.CultureInvariant)]
    private static partial Regex EmUm();

    /// <summary>
    /// "causará" → "vai causar", "se tornará" → "vai se tornar", "fará" → "vai fazer". Só a forma em "-á", que não se confunde com o
    /// passado ("tirei") nem com o presente ("queremos"); "será" fica, porque também é dúvida ("Será que..."), e "recuperá-las" é infinitivo.
    /// </summary>
    [GeneratedRegex(@"\b(?:(?<p>me|te|se|nos|lhe) )?(?<!\b[oa]s? )(?!(?:será|irá|pará|cará)\b)(?<v>\p{Ll}+[aei]|fa|di|tra)rá\b(?!-)", RegexOptions.CultureInvariant)]
    private static partial Regex FuturoDeLegenda();

    /// <summary>"Eles irão voltar?" → "Eles vão voltar?" (Derry, 3:45).</summary>
    [GeneratedRegex(@"\b(?:irão|irá|irei|iremos)(?= \p{L}+[aeio]r\b)", RegexOptions.CultureInvariant)]
    private static partial Regex Futuro();

    [GeneratedRegex(@"^\s*[Hh]u?m+\?\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex Murmurio();

    /// <summary>"Hm?", "Hmm.", "Huh?", "Mm-hmm.", "Uh-huh.": fala sem palavra, que vale em qualquer língua.</summary>
    internal static bool SoMurmurio(string original) => MurmurioOriginal().IsMatch(original);

    [GeneratedRegex(@"^\s*(?:h?u?m+(?:-?h?m+)?|huh|uh-?huh)[?!.…]*\s*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex MurmurioOriginal();

    [GeneratedRegex(@"(?<=\s)(?<verbo>\w+ndo)-(?<p>me|te|se|nos)\b", RegexOptions.CultureInvariant)]
    private static partial Regex GerundioPronome();

    private static string ComVoce(Match m) =>
        $"{m.Groups["raiz"].Value}{m.Groups["v"].Value switch { "á" => "ar", "ê" => "er", _ => "ir" }} {(m.Groups["p"].Length == 2 ? "vocês" : "você")}";

    [GeneratedRegex(@"\b(?<raiz>\w+)(?<v>[áêi])-l(?<p>[oa]s?)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Enclise();

    [GeneratedRegex(
        @"\b(?!(?:do|does|did|are|were|can|could|will|would|should|shall|may|might|must|have|had|if|when|that|what|how|why|where|who|and|but|or|as|than|because|so|like|don't|didn't|aren't|can't|won't|know|think|see)\b)[a-z]+ you(?=$|[.,!?]| (?:in|to|from|out|back|away|with|for|on|at|quicker|now|here|there|all|again)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VoceObjeto();

    /// <summary>
    /// A curta tirou quem faz a ação: "Meus pais me mandaram aqui quando bebê pra salvar minha vida." virou "Me trouxeram bebê pra
    /// salvar minha vida." (Superman, 4:47). Só com possessivo no começo, que é sempre sujeito ou assunto da fala.
    /// </summary>
    internal static bool SujeitoPerdido(string completa, string curta) =>
        SujeitoPossessivo().Match(completa) is { Success: true } m
        && !Regex.IsMatch(curta, $@"\b{Regex.Escape(m.Groups["quem"].Value)}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [GeneratedRegex(@"^\W*(?:meu|minha|nosso|nossa|seu|sua)s? (?<quem>\w{3,}) (?=\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SujeitoPossessivo();

    /// <summary>
    /// A curta trocou a preposição com artigo pelo artigo sozinho diante da mesma palavra: "Num cacto?" virou "Um cacto?"
    /// (Superman, 1:20), e a resposta perdeu o "onde". Vale para num/numa, no/na, do/da, pelo/pela, ao e dum/duma.
    /// </summary>
    internal static bool PreposicaoPerdida(string completa, string curta)
    {
        foreach (Match m in Contracao().Matches(completa))
        {
            var artigo = m.Groups["c"].Value.ToLowerInvariant() switch
            {
                "num" or "dum" => "um",
                "numa" or "duma" => "uma",
                "nuns" => "uns",
                "numas" => "umas",
                "ao" => "o",
                "aos" => "os",
                var c => c[^1] is 's' ? c[^2..] : c[^1..],
            };
            if (m.Groups["p"].Value.Equals("que", StringComparison.OrdinalIgnoreCase))
            {
                continue; // "do que" → "o que" é outro jeito de dizer ("Sabe o que eu falei?")
            }

            // Só com a mesma palavra antes (ou as duas no começo): "fazer do mundo" → "melhorar o mundo" é outra frase.
            var antes = Regex.Match(completa[..m.Index], @"(\w+)\W*$").Groups[1].Value;
            var aqui = $@"{Regex.Escape(antes)}\W+{artigo} {Regex.Escape(m.Groups["p"].Value)}\b";
            var padrao = antes.Length == 0 ? $@"^\W*{artigo} {Regex.Escape(m.Groups["p"].Value)}\b" : $@"\b{aqui}";
            if (Regex.IsMatch(curta, padrao, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                return true;
            }
        }

        return false;
    }

    [GeneratedRegex(@"\b(?<c>nu(?:m|ma|ns|mas)|du(?:m|ma)|n[oa]s?|d[oa]s?|pel[oa]s?|aos?) (?<p>\w{2,})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Contracao();

    /// <summary>A curta tirou o "só", que é a desculpa da fala: "Só estávamos caçando." virou "Caçávamos." (Derry, 3:44).</summary>
    internal static bool PerdeuSo(string completa, string curta) => So().IsMatch(completa) && !So().IsMatch(curta);

    [GeneratedRegex(@"\b(?:só|somente|apenas)\b(?!\s*(?:\.\.\.|…))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex So();

    /// <summary>A versão curta só tirou o espaço ("Por quê?" → "Porquê?", no Derry): não encurta e fica errada.</summary>
    internal static bool SoJuntou(string completa, string curta) =>
        completa.Replace(" ", string.Empty, StringComparison.Ordinal).Equals(curta.Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"\b(?:[Ee]stou|[Ee]stá|[Ee]stava|[Ii]sto)\b|\b(?:para|Para(?! (?:de|com)\b))(?: (?:os?|as?)\b)?(?= \w)", RegexOptions.CultureInvariant)]
    private static partial Regex EstarOuPara();

    [GeneratedRegex(@"\b(?<quem>[Ee]u|[Vv]ocê|[Ee]l[ea]|[Aa] gente) (?<p>[oa]s?) (?<verbo>(?![mst]eu\b)\w{1,}(?:ei|ou|eu|iu|i))\b", RegexOptions.CultureInvariant)]
    private static partial Regex PronomeAntes();

    /// <summary>
    /// Abreviação que a voz lê errado, por extenso: no Superman, "Srta. Lane" saía "Sinteta Lane" e "dos EUA", "dos éua". Só as
    /// que são do português ("Dr." também é do inglês e fica); o ponto só fica quando também fecha a fala ("Sim, Sr.").
    /// </summary>
    internal static string PorExtenso(string texto) =>
        Abreviacao().Replace(texto, m => (m.Groups["t"].Value switch
        {
            "Sr" => "Senhor",
            "Sra" => "Senhora",
            "Srs" => "Senhores",
            "Sras" => "Senhoras",
            "Srta" => "Senhorita",
            "Dra" => "Doutora",
            _ => "Estados Unidos",
        }) + (m.Groups["fim"].Success ? "." : string.Empty));

    /// <summary>
    /// A fala reescrita voltou a abreviar o tratamento ou "EUA": "Senhorita Lane." não cabia, e o modelo a encurtou para "Srta. Lane.",
    /// que a voz lê "Sinteta" (Superman, 0:02).
    /// </summary>
    internal static bool TemTratamentoAbreviado(string texto) => Abreviacao().IsMatch(texto);

    [GeneratedRegex(@"\b(?:(?<t>Sr|Sra|Srs|Sras|Srta|Dra)(?:(?<fim>\.)(?=\s*$)|\.)|(?<t>EUA)\b)", RegexOptions.CultureInvariant)]
    private static partial Regex Abreviacao();

    /// <summary>
    /// Nome com "ee" do inglês escrito como se fala, só no texto que vai para a voz (a legenda fica como está): "Maneese" saía
    /// "Manenise" nas 6 sementes, e "Maníse" sai certo nas 6 (Derry, 0:22; na dublagem profissional o Whisper ouve "Manice"). Só palavra
    /// com maiúscula em que o "ee" está no fim ("Reese", "Lee"): "Preencha" e "Veem" ficam. Nome sem acento terminado em consoante e "u" ganha o acento que o português dá
    /// a essas palavras ("Peru", "urubu"): "Kollu" saía "Colo" nas 16 sementes, e "Kollú" sai "Colú" nas 8, como no original.
    /// </summary>
    internal static string NomesParaVoz(string texto) => NomeEmU().Replace(NomeComEe().Replace(texto, "$1í$2"), "$1ú");

    [GeneratedRegex(@"\b(\p{Lu}\p{Ll}*)ee((?:[bcdfgklnprstvxz]{0,2}e?|ch))\b", RegexOptions.CultureInvariant)]
    private static partial Regex NomeComEe();

    [GeneratedRegex(@"\b(\p{Lu}(?:(?<![AEIOU])[a-z]*[aeiou][a-z]*|(?<=[AEIOU])[a-z]*)[bcdfgjklmnprstvxz])u\b", RegexOptions.CultureInvariant)]
    private static partial Regex NomeEmU();

    /// <summary>Palavras que não fecham uma fala interrompida: pedem a palavra seguinte.</summary>
    private static readonly HashSet<string> Ligacoes = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "o", "as", "os", "um", "uma", "e", "é", "ou", "mas", "que", "se", "de", "do", "da", "dos", "das", "em", "no", "na", "nos", "nas",
        "por", "pra", "pro", "para", "pelo", "pela", "com", "sem", "ao", "à", "me", "te", "muito", "mais", "seu", "sua", "meu", "minha",
    };

    /// <summary>
    /// O começo da fala com as palavras inteiras que cabem em <paramref name="fracao"/> do tempo dela (pelas sílabas), para
    /// quem foi interrompido: "Não sei se é crítica." com 0,45 vira "Não sei.". Nula se sobram menos de duas palavras. Ponto, não
    /// reticências: com "..." a voz arrastava ("Não sei..." a 2 sílabas por segundo, sem caber de novo).
    /// </summary>
    internal static string? Interrompida(string texto, double fracao)
    {
        var palavras = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var total = palavras.Sum(CriterioAvaliacao.Silabas);
        var (n, soma) = (0, 0);
        while (n < palavras.Length && soma + CriterioAvaliacao.Silabas(palavras[n]) <= fracao * total)
        {
            soma += CriterioAvaliacao.Silabas(palavras[n++]);
        }

        static string Limpa(string p) => p.TrimEnd(',', '.', ';', ':', '!', '?', '…', '-', '–', '—');
        while (n > 0 && Ligacoes.Contains(Limpa(palavras[n - 1])))
        {
            n--;
        }

        return n < 2 || n == palavras.Length
            ? null
            : Limpa(string.Join(' ', palavras.Take(n))) + (texto.TrimEnd().EndsWith('?') ? "?" : ".");
    }

    private static readonly HashSet<string> Hesitacoes = new(StringComparer.OrdinalIgnoreCase) { "um", "umm", "uh", "er", "erm" };

    /// <summary>
    /// A hesitação do inglês copiada na tradução ("Um..." → "Um...", no Superman em 2:43) vira a do português: a voz lia o
    /// numeral "um". Só a fala que é toda hesitação; o resto fica como está.
    /// </summary>
    internal static string Hesitacao(string original, string traducao)
    {
        var palavras = Palavras(traducao);
        return palavras.Count > 0 && palavras.All(Hesitacoes.Contains) && Palavras(original) is { Count: > 0 } o && o.All(Hesitacoes.Contains)
            ? "Hum..."
            : traducao;
    }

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

    private static readonly HashSet<string> AbreviacoesConversa = new(StringComparer.OrdinalIgnoreCase)
    {
        "q", "vc", "vcs", "pq", "tb", "tbm", "td", "tds", "mt", "mto", "msm", "hj", "blz", "vlw", "qdo", "cmg", "ctg", "dps", "obg",
        "p/", "c/", "s/",
    };

    /// <summary>
    /// A versão curta tirou a ligação de uma comparação e deixou o comparado solto: "Pele negra como a noite." virou "Pele negra,
    /// noite." (Derry, 6:38).
    /// </summary>
    internal static bool ComparacaoPartida(string completa, string curta) =>
        Comparacao().Match(completa) is { Success: true } m && !LigacaoComparacao().IsMatch(curta)
        && Palavras(curta).Contains(m.Groups["n"].Value, StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"\w,? como (?:as?|os?|uma?) (?<n>\w+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Comparacao();

    [GeneratedRegex(@"\b(?:como|igual|feito|tipo|nem|que)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LigacaoComparacao();

    /// <summary>
    /// Palavra abreviada no meio do texto: termina em ponto e a seguinte começa com minúscula ("Alim. a descartar", que
    /// o modelo escreveu ao encurtar "alimentos sendo descartados" no Malcolm), ou é abreviação de conversa escrita
    /// ("Vc me precisa.", de "Você precisa de mim.", e "p/ limpar", que a voz leu "pelim", no Derry). A voz leria a abreviação como está.
    /// </summary>
    internal static bool TemAbreviacao(string texto)
    {
        var p = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (p.Any(x => x.Trim(',', '.', '!', '?', ';', ':', '"', '“', '”', '(', ')', '…') is var n
            && (n.Any(char.IsLower) || n == "Q") && AbreviacoesConversa.Contains(n))) // "TB" e "MT", em maiúsculas, são sigla; "Q quer dizer?" não
        {
            return true;
        }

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
        "olha", "então", "entao", "será", "sera", "mesmo", "sabe", "agora", "afinal", "assim", "ainda", "aqui", "isso", "pois", "certo", "claro",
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

    /// <summary>
    /// Palavras de conteúdo da tradução que sumiram na versão nova. A raiz de uma contida no começo da raiz da outra conta
    /// como a mesma palavra: o mesmo verbo em outro tempo ("pode" e "poderá"). No Malcolm (v35, 2:54), o alongamento de
    /// "Ele não pode vir com a gente, tem dever de casa." foi recusado duas vezes só por "poderá", e a voz da Kelly
    /// acabou 0,76 s antes da boca.
    /// </summary>
    internal static IReadOnlyList<string> ConteudoFaltando(string traducao, string nova)
    {
        var nas = Palavras(nova).Where(p => p.Length >= 4).Select(Raiz).ToList();
        return Palavras(traducao).Where(p => p.Length >= 4 && !nas.Any(r => MesmaRaiz(r, Raiz(p)))).ToList();
    }

    private static bool MesmaRaiz(string a, string b) =>
        a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal);

    /// <summary>
    /// Muletas que soam estranhas acrescentadas pelo alongamento: no Malcolm, "Eles realmente querem vir, né?" (de "Do...
    /// them want to come?") e "tudo em mim é bem diferente, viu." o usuário ouviu como fala estranha; das 18 alongadas, 13
    /// tinham uma delas ("…emocionalmente, sabe?").
    /// </summary>
    private static readonly HashSet<string> MuletasEstranhas = new(StringComparer.Ordinal)
    {
        "né", "ne", "viu", "aí", "hein", "realmente", "sabe", "sabia", "right", "huh", "really",
        // Alongando a v35 com os exemplos de recusa, o gemma passou a pôr "Ele disse, sim, ...", "duraram, veja, seis
        // meses" e "certamente vai correr".
        "sim", "veja", "certamente",
    };

    /// <summary>
    /// Muletas de mais de uma palavra que o alongamento põe ("..., eu sei, tem dever de casa.", "É eu, de fato.", "atrás do
    /// meu perfume, pode ser.", "...grandiosos, sem igual."; v35, 4 versões por pedido).
    /// </summary>
    private static readonly string[] MuletasDeDuas = ["eu sei", "por favor", "de fato", "pode ser", "sem igual", "sem dúvida"];

    /// <summary>
    /// Pergunta de confirmação ou reforço no fim, que soa como o "né": "Isso é para exibir, não é mesmo?" (de "Is this
    /// showing off?!", no Malcolm), "Eu estou feliz, sim.", "Será que eles querem vir, então?".
    /// </summary>
    private static readonly string[] PerguntasNoFim =
        ["não é mesmo", "não é", "nao e mesmo", "nao e", "certo", "então", "sim", "de verdade", "isn't it", "right", "indeed"];

    /// <summary>
    /// Muletas estranhas (<see cref="MuletasEstranhas"/>) que a versão nova tem a mais que a tradução, e a pergunta de
    /// confirmação no fim (<see cref="PerguntasNoFim"/>) que a tradução não tinha.
    /// </summary>
    internal static IReadOnlyList<string> MuletasNovas(string traducao, string nova)
    {
        var tinha = Palavras(traducao).Where(MuletasEstranhas.Contains).ToList();
        var lista = new List<string>();
        string Fim(string t) => " " + string.Join(' ', Palavras(t).Select(p => p.Trim('.', '-', '\''))).TrimEnd();
        var fimNova = Fim(nova);
        var fimTraducao = Fim(traducao);
        if (PerguntasNoFim.FirstOrDefault(q => fimNova.EndsWith(" " + q, StringComparison.Ordinal)) is { } pergunta
            && !fimTraducao.EndsWith(" " + pergunta, StringComparison.Ordinal))
        {
            lista.Add(pergunta);
        }

        foreach (var p in Palavras(nova).Where(MuletasEstranhas.Contains))
        {
            if (!tinha.Remove(p))
            {
                lista.Add(p);
            }
        }

        static int Vezes(string texto, string q) =>
            System.Text.RegularExpressions.Regex.Count(" " + string.Join(' ', Palavras(texto).Select(p => p.Trim('.', ',', '!', '?'))) + " ", " " + q + " ");
        lista.AddRange(MuletasDeDuas.Where(q => Vezes(nova, q) > Vezes(traducao, q)));
        return lista;
    }

    /// <summary>
    /// Palavras de conteúdo (4+ letras, fora as <see cref="Muletas"/>) que a versão curta tirou de uma ponta da tradução
    /// quando ela é só um pedaço seguido da tradução: "Ela quebrou meu celular." → "Ela quebrou." perde "celular" e
    /// "Crise evitada." → "Evitada." perde "crise" (no Malcolm; a conferência da ação pelo modelo deixa passar quem fez ou
    /// sofreu a ação). Tirar só muleta ou palavra curta da ponta ("Então, vamos lá." → "Vamos lá.") não conta. Vazia
    /// quando a curta reescreve a frase.
    /// </summary>
    internal static IReadOnlyList<string> PontaCortada(string traducao, string curta)
    {
        var todas = Palavras(traducao);
        var pedaco = Palavras(curta);
        if (pedaco.Count == 0 || pedaco.Count >= todas.Count)
        {
            return [];
        }

        for (var inicio = 0; inicio + pedaco.Count <= todas.Count; inicio++)
        {
            if (todas.Skip(inicio).Take(pedaco.Count).SequenceEqual(pedaco, StringComparer.Ordinal))
            {
                return todas.Take(inicio).Concat(todas.Skip(inicio + pedaco.Count))
                    .Where(p => p.Length >= 4 && !Muletas.Contains(p) && !p.Any(char.IsDigit))
                    .ToList();
            }
        }

        return [];
    }

    /// <summary>
    /// Palavras que podem sumir sem tirar uma ideia: auxiliares (mudam o tempo do verbo), reforços, ligações e
    /// determinantes com 4 letras ou mais. Somam-se às <see cref="Muletas"/>.
    /// </summary>
    private static readonly HashSet<string> Leves = new(StringComparer.Ordinal)
    {
        "está", "estou", "estão", "estava", "estavam", "estar", "tava", "tavam", "seria", "serão", "eram", "foram", "sendo", "sido",
        "pode", "podia", "poder", "posso", "podem", "vamos", "tinha", "tenho", "temos", "quando", "como", "para", "pela", "pelo",
        "pelas", "pelos", "muito", "muita", "muitos", "muitas", "demais", "realmente", "bastante", "extremamente", "aquilo",
        "aquele", "aquela", "daquele", "disso", "nisso", "nessa", "nessas", "nesse", "porque", "porquê", "qualquer", "algum", "alguma",
        "alguns", "algumas", "toda", "todo", "todos", "minha", "meus", "suas", "seus", "mais", "tipo",
    };

    /// <summary>Palavras só de gramática: perder uma das vezes não tira ideia ("Que que isso quer dizer?" → "O que quer dizer?").</summary>
    private static readonly HashSet<string> Gramaticais = new(StringComparer.Ordinal)
    {
        "que", "de", "do", "da", "dos", "das", "no", "na", "nos", "nas", "em", "o", "a", "os", "as", "e", "é", "se", "eu", "me", "por", "pra",
    };

    /// <summary>
    /// Palavras da completa cuja ideia a versão nova deixou de dizer: as de conteúdo que sumiram sem outra no lugar (mais
    /// sumidas do que postas) e a repetida que perdeu uma das vezes ("Um por um." → "Por um."). "Vai desmembrar e arrastar
    /// um urso de volta sozinho?" → "Vai mesmo arrastar um urso sozinho?" perde "desmembrar" e "volta" e não põe nada; um
    /// sinônimo põe uma palavra para cada uma que tira e passa. É só suspeita: o modelo confirma
    /// (<see cref="Core.Contratos.IAdaptadorDublagem.PerdeuIdeiaAsync"/>). Vazia sem suspeita.
    /// </summary>
    internal static IReadOnlyList<string> IdeiasPerdidas(string completa, string nova)
    {
        static bool Conteudo(string p) => p.Length >= 4 && !Muletas.Contains(p) && !Leves.Contains(p);
        var (antes, depois) = (Palavras(completa), Palavras(nova));
        var (raizesAntes, raizesDepois) = (antes.Where(Conteudo).Select(Raiz).ToList(), depois.Where(Conteudo).Select(Raiz).ToList());
        var perdidas = antes.Where(p => Conteudo(p) && !raizesDepois.Any(r => MesmaRaiz(r, Raiz(p)))).ToList();
        perdidas.AddRange(antes.GroupBy(p => p, StringComparer.Ordinal)
            .Where(g => g.Count() > 1 && !Gramaticais.Contains(g.Key) && depois.Count(p => p == g.Key) is var n && n > 0 && n < g.Count())
            .Select(g => g.Key));
        var postas = depois.Count(p => Conteudo(p) && !raizesAntes.Any(r => MesmaRaiz(r, Raiz(p))));
        return perdidas.Count > postas ? perdidas : [];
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

    /// <summary>Palavras que negam: a curta precisa negar se a completa nega, e não pode negar se a completa não nega.</summary>
    private static readonly HashSet<string> Negacoes = new(StringComparer.Ordinal)
    {
        "não", "nao", "nunca", "jamais", "nem", "nada", "ninguém", "ninguem", "nenhum", "nenhuma", "nenhuns", "nenhumas",
    };

    /// <summary>
    /// Pessoas do discurso que a versão curta precisa manter, pelas palavras que as marcam sem ambiguidade. Ficam de fora
    /// a 1ª do singular e a 3ª ("Ela quebrou meu celular." → "Quebrou meu celular." é corte normal do português) e as
    /// formas que servem a mais de uma pessoa ("seu", "lhe", "nos" de "em + os").
    /// </summary>
    private static readonly Dictionary<string, string> Pessoas = new(StringComparer.Ordinal)
    {
        ["você"] = "você", ["voce"] = "você", ["tu"] = "você", ["te"] = "você", ["ti"] = "você", ["contigo"] = "você",
        ["teu"] = "você", ["tua"] = "você", ["teus"] = "você", ["tuas"] = "você", ["cê"] = "você",
        ["vocês"] = "vocês", ["voces"] = "vocês", ["vós"] = "vocês",
        ["nós"] = "nós", ["conosco"] = "nós", ["nosso"] = "nós", ["nossa"] = "nós", ["nossos"] = "nós", ["nossas"] = "nós",
    };

    private static readonly string[] PessoasDeDuas = ["a gente", "o senhor", "a senhora", "os senhores", "as senhoras"];

    /// <summary>
    /// Formas verbais comuns da 1ª pessoa do singular (sem "eu" escrito). Servem para ver se a curta passou a falar de
    /// si o que a completa dizia de outra pessoa: "você sabe" → "sei".
    /// </summary>
    private static readonly HashSet<string> VerbosEu = new(StringComparer.Ordinal)
    {
        "sei", "sou", "estou", "tô", "vou", "tenho", "quero", "posso", "preciso", "faço", "digo", "acho", "gosto", "conheço",
        "vejo", "devo", "odeio", "amo", "juro", "prometo", "entendo", "lembro", "falo", "penso", "espero", "fiz", "disse",
        "fui", "tive", "quis", "pude", "vi", "consegui", "estive", "trouxe", "pus", "soube", "vim",
    };

    private static bool VerboEu(string p) => VerbosEu.Contains(p) || (p.Length >= 5 && p.EndsWith("ei", StringComparison.Ordinal));

    /// <summary>Palavras que podem ficar entre o "eu" e o verbo ("eu não vou", "eu já te disse").</summary>
    private static readonly HashSet<string> EntreEuEVerbo = new(StringComparer.Ordinal) { "já", "também", "só", "ainda", "te", "me", "lhe", "o", "a", "se" };

    /// <summary>
    /// Quantas vezes o texto fala na 1ª pessoa do singular: formas verbais da lista acima e terminadas em "-ei" ("falei",
    /// "direi"), mais cada "eu" cujo verbo não está na lista ("eu tava falando"), para "eu vou" não contar duas vezes.
    /// </summary>
    private static int ContarVerbosEu(string texto)
    {
        var palavras = Palavras(texto);
        var n = 0;
        for (var i = 0; i < palavras.Count; i++)
        {
            if (VerboEu(palavras[i]))
            {
                n++;
            }
            else if (palavras[i] == "eu")
            {
                var j = i + 1;
                while (j < palavras.Count && (Negacoes.Contains(palavras[j]) || EntreEuEVerbo.Contains(palavras[j])))
                {
                    j++;
                }

                if (j >= palavras.Count || !VerboEu(palavras[j]))
                {
                    n++;
                }
            }
        }

        return n;
    }

    private static HashSet<string> PessoasDe(string texto)
    {
        var palavras = Palavras(texto);
        var pessoas = new HashSet<string>(palavras.Where(Pessoas.ContainsKey).Select(p => Pessoas[p]), StringComparer.Ordinal);
        if (palavras.Any(p => p.Length >= 5 && (p.EndsWith("amos", StringComparison.Ordinal) || p.EndsWith("emos", StringComparison.Ordinal) || p.EndsWith("imos", StringComparison.Ordinal))))
        {
            pessoas.Add("nós"); // verbo na 1ª do plural ("encontremos") mantém o "a gente"
        }

        var junto = " " + string.Join(' ', palavras) + " ";
        foreach (var duas in PessoasDeDuas.Where(d => junto.Contains(" " + d + " ", StringComparison.Ordinal)))
        {
            pessoas.Add(duas == "a gente" ? "nós" : duas.StartsWith("os ", StringComparison.Ordinal) || duas.StartsWith("as ", StringComparison.Ordinal) ? "vocês" : "você");
        }

        return pessoas;
    }

    /// <summary>
    /// O que a versão curta trocou no sentido da completa, que nenhuma nota de naturalidade compensa: negação tirada;
    /// pessoa do discurso (você, vocês, nós) posta; e pessoa tirada com a ação passada para quem fala ("Você sabe
    /// que eu não vou dizer isso." → "Sei que não direi isso.", pedido do usuário, 2026-12-12). Vazia quando o sentido se
    /// mantém.
    /// </summary>
    internal static IReadOnlyList<string> SentidoTrocado(string completa, string curta)
    {
        var problemas = new List<string>();
        var negaCompleta = Palavras(completa).Any(Negacoes.Contains);
        var negaCurta = Palavras(curta).Any(Negacoes.Contains);
        // Só a negação tirada: nas 80 curtas do Derry e do Superman, pôr negação só reescreveu ("Isso foi fora do
        // assunto." → "Não era pra falar isso.").
        if (negaCompleta && !negaCurta)
        {
            problemas.Add("tirou a negação");
        }

        var antes = PessoasDe(completa);
        var depois = PessoasDe(curta);
        // Tirar "você" escrito é normal ("Você quer saber como eu fiz isso?" → "Quer saber como fiz?"); só conta quando
        // a curta passou a ter mais verbos na 1ª pessoa: a ação foi para quem fala ("Você sabe..." → "Sei...").
        if (ContarVerbosEu(curta) > ContarVerbosEu(completa))
        {
            problemas.AddRange(antes.Except(depois).Select(p => $"tirou \"{p}\" e passou a ação para \"eu\""));
        }

        problemas.AddRange(depois.Except(antes).Select(p => $"pôs \"{p}\""));
        // "A raiz, ele tava fumando." → "A raiz fumava." (Derry, 9:21): sem o "ele", quem faz a ação passa a ser a raiz;
        // "A raiz que ele tava fumando." → "A raiz que fumava." é a mesma perda.
        if (TopicoAntesDoSujeito().Match(completa) is { Success: true } topico && !Palavras(curta).Contains(topico.Groups[1].Value.ToLowerInvariant()))
        {
            problemas.Add($"tirou \"{topico.Groups[1].Value}\" e trocou quem faz a ação");
        }

        if (TirouOVerbo(completa, curta))
        {
            problemas.Add("deixou a frase sem verbo");
        }

        // Três perdas que deixam a fala telegráfica ou com outro sentido (avaliação do Derry 3); das 281 curtas aceitas e
        // guardadas em dados/ (2026-12-17), só 5 caem aqui.
        var ditas = Palavras(completa);
        var ficaram = Palavras(curta);
        // "Posso te entregar mais rápido que os outros." → "Entrego mais rápido que os outros.": a ameaça vira propaganda.
        if (ditas.FirstOrDefault(p => p is "te" or "me") is { } objeto && !ficaram.Any(PronomesObjeto.Contains))
        {
            problemas.Add($"tirou \"{objeto}\"");
        }

        // "A raiz que ele tava fumando." → "Raiz que ele fumava."; "O acampamento tá perto." → "Acampamento perto."
        if (ditas.Count > 1 && ficaram.Count > 1 && ditas[0] is "o" or "a" or "os" or "as" && ficaram[0] == ditas[1])
        {
            problemas.Add($"tirou o artigo \"{ditas[0]}\"");
        }

        // "A gente tá mesmo fazendo isso?" → "Estamos fazendo?": fazer o quê? "Não faça isso." → "Não faça!" (Superman, 5:45) é a mesma perda.
        if (ditas.Count > 1 && ditas[^1] == "isso" && ditas[^2] is "fazer" or "fazendo" or "faça" or "faz" && !ficaram.Contains("isso"))
        {
            problemas.Add("tirou \"isso\"");
        }

        // Parte que continua a anterior com o verbo no infinitivo: "antes de você | tomar as coisas nas próprias mãos e decidir..." →
        // "antes de você | assumiu e decidiu..." (Superman, 2:58).
        if (char.IsLower(completa.TrimStart().FirstOrDefault()) && ditas.Count > 1 && ficaram.Count > 0 && (Infinitivo(ditas[0]) ? !Infinitivo(ficaram[0])
            : ditas[0] is "antes" or "depois" && ditas[1] == "de" && ficaram[0] != ditas[0]))
        {
            problemas.Add($"trocou a forma de \"{ditas[0]}\", que continua a parte anterior");
        }

        // "A gente vai mesmo fazer isso?" → "Fazer isso mesmo?" (Derry, 1:19): a pergunta fica sem quem faz.
        if (curta.TrimEnd().EndsWith('?') && ditas.Count > 0 && ficaram.Count > 0 && Infinitivo(ficaram[0]) && !Infinitivo(ditas[0]))
        {
            problemas.Add("começou a pergunta pelo infinitivo");
        }

        // "E então?" → "E daí?" (Superman, 0:30): quem só pedia para continuar passa a fazer pouco caso.
        if (ficaram.Count == 2 && ficaram[0] == "e" && ficaram[1] == "daí" && !ditas.Contains("daí"))
        {
            problemas.Add("virou \"E daí?\"");
        }

        // "...e depois finge que nada está errado." → "...e finge que nada." (Superman, 5:55).
        if (ficaram.Count > 1 && ficaram[^1] == "nada" && ficaram[^2] == "que" && ditas.Count > 0 && ditas[^1] != "nada")
        {
            problemas.Add("terminou em \"que nada\"");
        }

        // "Não tá parecendo tão ruim." → "Não parece ruim.": diz outra coisa. "Tão" de "estão" não vem depois de "não" com verbo.
        if (NaoTao().IsMatch(completa) && !ficaram.Any(p => p is "tão" or "tanto" or "assim" or "muito"))
        {
            problemas.Add("tirou o \"tão\"");
        }

        // "É mesmo assim que você se sente?" → "Você sente mesmo?" (Superman, 3:18).
        if (SentirSe().IsMatch(completa) && Sentir().IsMatch(curta) && !SentirSe().IsMatch(curta))
        {
            problemas.Add("tirou o \"se\" de \"sentir-se\"");
        }

        // "Tô curiosa." → "Curiosa." (Derry, 9:25): sem o verbo, parece falar do outro. Só quando nada mais mudou: das 325
        // curtas aceitas e guardadas em dados/ (2026-12-16), é a única.
        var inteira = Palavras(completa).SkipWhile(p => p == "eu").ToList();
        if (inteira.Count > 1 && inteira[0] is "tô" or "estou" or "sou" && inteira.Skip(1).SequenceEqual(Palavras(curta), StringComparer.Ordinal))
        {
            problemas.Add($"tirou \"{inteira[0]}\"");
        }

        return problemas;
    }

    [GeneratedRegex(@"\bn(?:ão \p{L}+(?: \p{L}+)?|em) tão \p{L}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NaoTao();

    private static bool Infinitivo(string palavra) =>
        palavra.Length > 2 && palavra is not ("por" or "mar" or "lugar" or "qualquer" or "quer" or "mulher" or "par") && palavra[^1] == 'r' && palavra[^2] is ('a' or 'e' or 'i');

    [GeneratedRegex(@"\b(?:se|me|te|nos) s[ei]nt\p{L}*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SentirSe();

    [GeneratedRegex(@"\bs[ei]nt(?:e|o|es|em|iu|ia|indo|ir|imos)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Sentir();

    private static readonly HashSet<string> PronomesObjeto = new(StringComparer.Ordinal) { "te", "me", "nos", "você", "vocês", "mim", "gente" };

    private static readonly HashSet<string> DeLigacao = new(StringComparer.Ordinal)
    {
        "é", "são", "era", "eram", "foi", "será", "tá", "está", "tão", "estão", "tava", "estava", "tem", "têm", "fica",
    };

    /// <summary>
    /// A curta só tirou palavras, e uma delas é o verbo que liga o sujeito ao resto: "O acampamento tá perto." → "Acampamento
    /// perto." (Derry, 3:53), "Onde está o botão?" → "Onde botão?" (Superman). Conta quando sobra palavra dos dois lados do
    /// verbo; "Isso é engraçado?" → "Engraçado?" e "É verdade." → "Verdade." são jeito de falar e passam.
    /// </summary>
    private static bool TirouOVerbo(string completa, string curta)
    {
        var todas = Palavras(completa);
        var sobra = Palavras(curta);
        var v = todas.FindIndex(DeLigacao.Contains);
        return v is > 0 and <= 3 && sobra.All(todas.Contains) && !sobra.Any(p => DeLigacao.Contains(p) || VerboEu(p))
            && todas.Take(v).Any(p => p.Length > 3 && p != "isso" && sobra.Contains(p)) && todas.Skip(v + 1).Any(sobra.Contains);
    }

    /// <summary>
    /// A versão nova nega duas vezes na mesma oração e a completa não: "Não gosta disso." alongada virou "Não é que não gosta
    /// disso." (Derry, 3:35), que diz o contrário.
    /// </summary>
    internal static bool NegacaoDobrada(string completa, string nova) => DuasNegacoes().IsMatch(nova) && !DuasNegacoes().IsMatch(completa);

    [GeneratedRegex(@"\bnão\b[^,.!?;:…]*\b(?:não|nunca|jamais)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DuasNegacoes();

    /// <summary>
    /// A versão nova pôs "é", "são", "era"... numa fala sem verbo de ligação: "Aqueles olhos amarelos." alongada virou "Aqueles
    /// são olhos amarelos." (Derry, 6:55), e "Maturin, a grande tartaruga," virou "Maturin, ele é uma grande tartaruga,". O "é
    /// que" de pergunta não conta ("Que que você sabe?" → "Que é que você sabe?"). Nas 45 alongadas guardadas em
    /// <c>dados/</c> (2026-12-16), recusa 5, todas ruins.
    /// </summary>
    internal static bool VirouAfirmacao(string completa, string nova) => VerboDeLigacao().IsMatch(nova) && !VerboDeLigacao().IsMatch(completa);

    [GeneratedRegex(@"\b(?:é(?! que\b)|são|era|eram|foi|foram|está|estão|tá|estava|estavam|tava|tavam)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VerboDeLigacao();

    /// <summary>Até quantas palavras a fala usa a versão enxuta (<see cref="Enxuta"/>) sem pedir outra ao modelo.</summary>
    internal const int PalavrasEnxuta = 7;

    /// <summary>
    /// A fala sem o que se pode calar sem mexer no resto: o pronome de quem fala, que o verbo já diz ("Eu não tô bravo." →
    /// "Não tô bravo."), "onde está o" → "cadê o" e "só estávamos caçando" → "só távamos caçando". Na fala curta o modelo troca a palavra que importa: no Superman
    /// (2026-12-16) deu "Não raivo.", "Feito." ("Eu fiz.") e "Onde o botão?". "Ele", "ela" e "a gente" ficam (e "você" em "você tava"), porque o verbo não os
    /// distingue de "eu". "Você", "vocês", "eles" e "elas" só saem da pergunta ("Você quer falar com ele?" → "Quer falar com ele?"): na
    /// afirmação o verbo sozinho não diz quem ("Precisa de mim.", "Só caçando." e "mas questionaria isso." soavam secos na
    /// avaliação de fora do Derry e do Superman, 2026-12-18). Pelo mesmo motivo "eu" fica antes do imperfeito e do
    /// condicional ("Eu sabia", "eu questionaria"), que são iguais para "ele". Nas 34 versões enxutas guardadas em
    /// <c>dados/</c>, 10 passam a ficar completas e 24 continuam iguais. Nula quando não há nada a tirar.
    /// </summary>
    internal static string? Enxuta(string texto)
    {
        var nova = OndeEsta().Replace(texto.Trim(), m => m.Groups[1].Value == "O" ? "Cadê" : "cadê");
        var pergunta = nova.TrimEnd('.', '!', '…', ' ').EndsWith('?');
        nova = PronomeDeQuemFala().Replace(nova, m => !pergunta && m.Groups["p"].Value.ToLowerInvariant() is "você" or "vocês" or "eles" or "elas"
            ? m.Value : m.Groups[1].Value);
        nova = SoFazendo().Replace(nova, m => m.Groups[1].Value + " " + m.Groups["v"].Value switch
        {
            "estou" => "tô",
            "estava" => "tava",
            "estávamos" => "távamos",
            "estamos" => "tamos",
            var v => v,
        } + " " + m.Groups[2].Value);
        if (nova == texto.Trim())
        {
            return null;
        }

        return char.IsUpper(texto.Trim()[0]) ? char.ToUpperInvariant(nova[0]) + nova[1..] : nova;
    }

    [GeneratedRegex(@"^([Ss]ó) (?<v>estou|tô|estava|tava|estávamos|távamos|estamos) (\p{L}+ndo)\b", RegexOptions.CultureInvariant)]
    private static partial Regex SoFazendo();

    [GeneratedRegex(@"\b([Oo])nde (?:é que )?(?:está|tá)(?= (?:[ao]s?|meu|minha|seu|sua)\b)", RegexOptions.CultureInvariant)]
    private static partial Regex OndeEsta();

    [GeneratedRegex(@"^((?:(?:não|sim|mas|e|bem|ah|então),? )?)(?<p>eu(?! (?:era|\p{L}*(?:ava|ia))\b)|vocês|eles|elas|nós(?! (?:dois|duas|três)\b)|você(?! (?:se|era|\p{L}*(?:ava|ia))\b)) (?=\p{L}+)(?!(?:e|ou|só|mesm[oa]s?|também|que|aqui|aí|com|sem|de|do|da|é|já|nunca|sempre|tod[oa]s)\b)(?!não[.!?…]*$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PronomeDeQuemFala();

    [GeneratedRegex(@"^\s*(?:[ao]s?|ess[ea]s?|est[ea]s?|aquel[ea]s?|meus?|minhas?|seus?|suas?) [^,.!?]+(?:, | que )(eles?|elas?) \p{L}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TopicoAntesDoSujeito();

    /// <summary>
    /// A versão curta tem jeito de texto escrito que a completa não tem: futuro de uma palavra só ("Serão só pássaros.",
    /// "Mas estaremos seguros."), pronome depois do verbo ("Assustá-los?") ou "a que" no lugar do nome ("a que podia
    /// detê-lo.", que se ouve "aqui podia"). O encurtamento roda depois da revisão de naturalidade, que não vê essas
    /// falas. Nas 189 curtas já aceitas (2026-12-13) pega 7, todas assim.
    /// </summary>
    internal static bool FormaEscritaNova(string completa, string curta) =>
        new[] { FuturoSimples(), PronomeDepoisDoVerbo(), ArtigoNoLugarDoNome() }.Any(r => r.IsMatch(curta) && !r.IsMatch(completa));

    [GeneratedRegex(@"\b(?!verão\b|será que\b)\p{L}+(?:[aei]rei|[aei]rá|[aei]remos|[aei]rão)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FuturoSimples();

    [GeneratedRegex(@"\p{L}-l[oa]s?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PronomeDepoisDoVerbo();

    [GeneratedRegex(@"^\s*(?:e |mas )?[ao]s? que\b(?!.*\?)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ArtigoNoLugarDoNome();

    /// <summary>
    /// Erros do tradutor que o original denuncia sozinho, sem perguntar ao modelo: "in the woods" é floresta, não madeira; "Come on,
    /// Nome!" reclama, não apressa; "consigo" não diz "com você" no Brasil. Só entra aqui o que acontece em outros títulos:
    /// <c>medir_regras.py</c> (skill avaliar-dublagem) conta cada regra nas legendas de fora do Derry e do Superman. As que só
    /// pegavam a fala que as originou saíram em 2026-12-17.
    /// </summary>
    internal static string PeloOriginal(string original, string texto)
    {
        if (Floresta().IsMatch(original))
        {
            texto = Madeira().Replace(texto, m => (m.Value[0] == 'M' ? "F" : "f") + "loresta" + (m.Value.EndsWith('s') ? "s" : string.Empty));
        }

        if (IssoEMeu().IsMatch(original))
        {
            texto = EsseNoComeco().Replace(texto, m => m.Value[0] == 'E' ? "Isso" : "isso");
        }

        // "Come on, Lois!" reclama, não apressa; sem o nome ("Come on!") pode ser qualquer um dos dois, e fica.
        if (VaComNome().IsMatch(original))
        {
            texto = VaComNomeRepetido().Replace(VaNoComeco().Replace(texto, "Qual é"), string.Empty);
        }

        // "Consigo" não diz "com você" no Brasil: "entrevistas imaginárias consigo?"
        if (VoceMesmo().IsMatch(original))
        {
            texto = Consigo().Replace(texto, m => "com você" + (m.Groups[1].Success ? m.Groups[1].Value : " mesmo"));
        }

        if (VouEmbora().IsMatch(original))
        {
            texto = VouSair().Replace(texto, "ou embora");
        }

        // "Siding with a nation..." continua a fala anterior: "Tomar o lado de..." vira "Tomando o lado de...".
        if (GerundioSolto().IsMatch(original) && InfinitivoNoComeco().Match(texto) is { Success: true } verbo)
        {
            texto = verbo.Groups[1].Value + verbo.Groups[2].Value + "ndo" + texto[(verbo.Groups[2].Index + 2)..];
        }

        return texto;
    }

    [GeneratedRegex(@"\b(?:(?:north|south|east|west)(?:ern)? woods?|(?:in|into|through|roam(?:ed|s)?) the woods)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Floresta();

    [GeneratedRegex(@"^\s*(?:that's|that is|this is) (?:mine|yours|ours)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex IssoEMeu();

    [GeneratedRegex(@"^ess[ea](?= é (?:meu|minha|seu|sua|noss[oa])\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EsseNoComeco();

    [GeneratedRegex(@"^\s*[Cc]ome on, (?:\p{Lu}\p{Ll}+|man|mate|dude)\s*[.!]*\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex VaComNome();

    /// <summary>O "vamos" repetido no fim ("Vamos, Clark, vamos." → "Qual é, Clark, vamos.", Superman 5:44): sai junto.</summary>
    [GeneratedRegex(@",\s*(?:anda|vai|vamos lá|vamos)(?=\s*[.!]*\s*$)", RegexOptions.CultureInvariant)]
    private static partial Regex VaComNomeRepetido();

    [GeneratedRegex(@"^(?:Anda|Vai|Vamos lá|Vamos)(?=,)", RegexOptions.CultureInvariant)]
    private static partial Regex VaNoComeco();

    [GeneratedRegex(@"\bwith yourself\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VoceMesmo();

    [GeneratedRegex(@"\bconsigo( mesm[oa])?(?=\s*(?:[.,!?]|$))", RegexOptions.CultureInvariant)]
    private static partial Regex Consigo();

    [GeneratedRegex(@"^\s*I(?:'m| am) (?:gonna|going to) go\s*[.!]*\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VouEmbora();

    [GeneratedRegex(@"(?<=\b[Vv])ou (?:sair|ir)\b(?! embora)", RegexOptions.CultureInvariant)]
    private static partial Regex VouSair();

    [GeneratedRegex(@"^\s*(?:\.\.\.)?\p{L}{2,}ing\b[^?]*(?:,|\.\.\.|…)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex GerundioSolto();

    [GeneratedRegex(@"^(\p{L}{2,})([aei])r\b(?!-)", RegexOptions.CultureInvariant)]
    private static partial Regex InfinitivoNoComeco();

    /// <summary>
    /// "Yes, but you know that's very silly." / "I do.": a resposta repete o verbo da fala anterior ("Eu sei."), que o tradutor,
    /// lendo só "I do.", não acha ("Eu acho.", Superman, 2:09). Só com "you know/think/..." na fala logo antes.
    /// </summary>
    internal static string RespostaCurta(string anterior, string original, string texto)
    {
        if (RespostaComDo().Match(original) is not { Success: true } resposta || VoceSabe().Matches(anterior) is not { Count: > 0 } verbos)
        {
            return texto;
        }

        var verbo = verbos[^1].Groups[1].Value.ToLowerInvariant() switch
        {
            "know" => "sei",
            "think" => "acho",
            "believe" => "acredito",
            "remember" => "lembro",
            "understand" => "entendo",
            _ => "quero",
        };
        return (resposta.Groups[1].Success ? "Não, eu não " : "Eu ") + verbo + (original.TrimEnd().EndsWith('?') ? "?" : ".");
    }

    [GeneratedRegex(@"^\s*I do(n't)?\s*[.!?]*\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RespostaComDo();

    [GeneratedRegex(@"\byou (?:really |even )?(know|think|believe|remember|understand|want)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VoceSabe();

    [GeneratedRegex(@"\bmadeiras?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Madeira();

    /// <summary>
    /// "Sozinho" de quem ouve ou de quem fala, pelo reflexivo do original: "You're gonna drag a bear back yourself?" dito
    /// a uma mulher é "sozinha". Só troca para o feminino; com os dois reflexivos, ou nenhum, fica como está.
    /// </summary>
    internal static string Sozinha(string original, string texto, bool ouvinteFeminino, bool? falanteFeminino)
    {
        var palavras = Palavras(original);
        var ouvinte = palavras.Contains("yourself");
        var falante = palavras.Contains("myself");
        return ouvinte != falante && (ouvinte ? ouvinteFeminino : falanteFeminino == true)
            ? SozinhoMasculino().Replace(texto, "$1ozinha")
            : texto;
    }

    [GeneratedRegex(@"\b([Ss])ozinho\b", RegexOptions.CultureInvariant)]
    private static partial Regex SozinhoMasculino();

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

    /// <summary>
    /// Concorda o gênero da fala: a forma dos dois gêneros que o tradutor põe ("tê-lo(a)", "bem-vindo/a", "Ele/Ela") vira a
    /// de quem ouve (a voz lia "tê-lo a"; no Malcolm, "estamos felizes em tê-lo(a) conosco" é dito a uma mulher), e
    /// "obrigado" e o adjetivo depois do verbo na 1ª pessoa viram o de quem fala ("Thank you." da Kelly saía "Obrigado."; no
    /// Derry, 9:25, "I'm curious." de uma mulher saía "Tô curioso."). O tradutor não sabe quem fala nem com quem.
    /// </summary>
    /// <param name="texto">Tradução.</param>
    /// <param name="ouvinteFeminino">Quem ouve é mulher (a pessoa da fala vizinha de outro personagem).</param>
    /// <param name="falanteFeminino">Quem fala é mulher; nulo não mexe na forma de quem fala.</param>
    internal static string Generos(string texto, bool ouvinteFeminino, bool? falanteFeminino)
    {
        var saida = DoisGeneros().Replace(texto, m =>
        {
            var palavra = m.Groups[1].Value;
            var fim = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
            return ouvinteFeminino && fim is "a" or "as" ? Feminina(palavra, fim) : palavra;
        });
        saida = DuasFormas().Replace(saida, m =>
        {
            var (a, b) = (m.Groups[1].Value, m.Groups[2].Value);
            if (!MesmaPalavra(a, b))
            {
                return m.Value;
            }

            var feminina = Terminacao(b) && !Terminacao(a) ? b : Terminacao(a) && !Terminacao(b) ? a : b;
            return ouvinteFeminino ? feminina : feminina == a ? b : a;
        });
        if (falanteFeminino is not { } f)
        {
            return saida;
        }

        saida = Obrigado().Replace(saida, m => m.Groups[1].Value + "brigad" + (f ? "a" : "o") + m.Groups[2].Value);
        saida = DeQuemFala().Replace(saida, m => m.Groups[1].Value + m.Groups[2].Value + (f ? "a" : "o"));
        // "I just told you I wasn't good at relationships." da Lois saía "não sou bom pra relacionamentos" (Superman, 6:25).
        saida = f ? BomDeQuemFala().Replace(saida, "$1boa") : saida;
        return f && ouvinteFeminino ? NosDois().Replace(saida, "$1 duas") : saida;
    }

    /// <summary>"Nós dois" dito por uma mulher a outra é "nós duas" ("The two of us, then.", Derry, 0:26).</summary>
    [GeneratedRegex(@"\b(nós) dois\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NosDois();

    [GeneratedRegex(@"\b((?:sou|tô|estou) (?:muito |tão |bem )?)bom\b(?= (?:em|n[oa]s?|com|pr[ao]s?|para|nisso)\b|\s*[.,!?]|\s*$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BomDeQuemFala();

    private static bool Terminacao(string palavra) => palavra.EndsWith('a') || palavra.EndsWith("as", StringComparison.Ordinal);

    /// <summary>Forma feminina: "tê-lo" + "a" → "tê-la", "obrigados" + "as" → "obrigadas", "senhor" + "a" → "senhora".</summary>
    private static string Feminina(string palavra, string fim) => fim == "a"
        ? (palavra.EndsWith('o') ? palavra[..^1] + "a" : palavra + "a")
        : (palavra.EndsWith("os", StringComparison.Ordinal) ? palavra[..^2] + "as" : palavra + "as");

    /// <summary>Palavra com a terminação dos dois gêneros: "tê-lo(a)", "obrigados(as)", "amigo(s)", "bem-vindo/a".</summary>
    [GeneratedRegex(@"(\p{L}+(?:-\p{L}+)*)(?:\((a|as|o|os|s|es)\)|/(a|as|o|os)\b)", RegexOptions.CultureInvariant)]
    private static partial Regex DoisGeneros();

    /// <summary>"Obrigado", "obrigada", "obrigados", "obrigadas".</summary>
    [GeneratedRegex(@"\b([Oo])brigad[oa](s?)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Obrigado();

    /// <summary>
    /// Adjetivo ou particípio de quem fala, depois de verbo que só serve à 1ª pessoa ("tô", "estou", "sou", "fiquei", "me
    /// sinto"), também com "sendo" no meio ("Como eu tô sendo desonesta?", Superman, 2:18). Só os adjetivos da lista e os terminados em -ado/-ido, para não trocar substantivo ("sou soldado").
    /// </summary>
    [GeneratedRegex(@"\b((?:tô|estou|sou|fiquei|fico|me sinto|me senti) (?:sendo )?(?:(?:muito|tão|bem|meio|mais|só|super|quase|um pouco) )?)(curios|cansad|brav|pront|preocupad|sozinh|ocupad|confus|louc|doid|maluc|mort|séri|segur|nervos|orgulhos|furios|ansios|honest|desonest|sincer|fart|cert|satisfeit|velh|nov|(?!sold|marid|part|pec)\p{L}{2,}[ai]d)[oa]\b(?![-/(])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DeQuemFala();

    /// <summary>Duas palavras separadas por barra ("Ele/Ela", "e/ou", "km/h").</summary>
    [GeneratedRegex(@"\b(\p{L}+)/(\p{L}+)\b", RegexOptions.CultureInvariant)]
    private static partial Regex DuasFormas();

    /// <summary>Formas da mesma palavra: as duas começam igual (2 letras ou mais) e só o fim muda ("ele/ela", "dele/dela").</summary>
    private static bool MesmaPalavra(string a, string b)
    {
        var comum = 0;
        while (comum < Math.Min(a.Length, b.Length) && char.ToLowerInvariant(a[comum]) == char.ToLowerInvariant(b[comum]))
        {
            comum++;
        }

        return comum >= 2 && !a.Equals(b, StringComparison.OrdinalIgnoreCase);
    }
}
