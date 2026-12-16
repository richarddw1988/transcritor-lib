using Transcritor.Core.Modelos;

namespace Transcritor.Arquivo;

/// <summary>
/// Monta as frases do JSON a partir das palavras do motor. Uma frase é uma sentença completa:
/// os segmentos do Whisper cortam sentenças longas no meio, e traduzir pedaços faz o modelo
/// misturar conteúdo da continuação (visto em teste com um audiolivro).
/// <list type="bullet">
/// <item>Termina em pontuação final (. ? ! …), exceto depois de abreviações (Mr., Mrs., St., Sr., Dra. ...),
/// iniciais (J.) e quando a próxima palavra começa com minúscula.</item>
/// <item>Termina também numa pausa longa (<see cref="PausaQueFechaFrase"/>), para fala sem pontuação; mas não quando a
/// frase ainda não acabou: a próxima palavra em minúscula, ou a anterior uma palavra de ligação sem pontuação final ("I" [1,6 s] "never had much faith…", "Just" [3,2 s] "so you know…"), a pausa de até
/// <see cref="PausaQueNaoFechaFraseAberta"/> não fecha (só em transcrição pontuada).</item>
/// <item>Termina antes de palavra comum do inglês com maiúscula no meio da frase, sem pontuação antes ("…doing good" |
/// "Is that really how you feel?"): o Whisper juntou as falas de duas pessoas (<see cref="FalaColada"/>).</item>
/// <item>Termina onde muda a origem das palavras: as do reconhecimento têm confiança, as que vieram do texto de uma
/// legenda (<c>OpcoesArquivo.UsarLegenda</c>) não; a legenda é outra fala ("I think so he put in for a leave" + "Towel!"
/// saía como uma frase só).</item>
/// <item>Título de capítulo ("Chapter Three", "Capítulo 2") fica junto e sozinho numa frase, mesmo quando o narrador
/// pausa entre a palavra e o número ou o Whisper não pontua o fim do título.</item>
/// <item>Pedaço que o Whisper devolve colado à palavra anterior (sem espaço antes) e começando com sinal ("Super" + "-G.",
/// "fazê" + "-lo", "1" + ".400", "U" + ".S.", "d" + "'água", "8" + "%") vira uma palavra só, para a frase não sair
/// "Super -G." nem "1 .400".</item>
/// <item>Sentença mais longa que <see cref="DuracaoMaxima"/> é dividida na última vírgula (ou ; :), para caber na tela.</item>
/// </list>
/// Sem tempo por palavra, cai para os segmentos do motor.
/// </summary>
internal static class MontadorFrases
{
    /// <summary>Muda quando a regra de montagem muda; entra na chave do cache.</summary>
    public const int Versao = 10;

    public static readonly TimeSpan PausaQueFechaFrase = TimeSpan.FromSeconds(1.5);
    public static readonly TimeSpan DuracaoMaxima = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Pausa mais longa que ainda não fecha uma frase aberta (ver o resumo da classe). Malcolm E01–E04: das 46 frases
    /// cortadas no meio pela pausa de 1,5 s, 29 voltam a ficar inteiras com 4 s (36 com 6 s; acima disso são cenas).
    /// </summary>
    public static readonly TimeSpan PausaQueNaoFechaFraseAberta = TimeSpan.FromSeconds(4);

    /// <summary>Fração mínima de palavras com pontuação final para a transcrição contar como pontuada.</summary>
    private const double PontuadaAcima = 0.01;

    /// <summary>Palavras (minúsculas, sem pontuação) depois das quais a frase continua.</summary>
    private static readonly HashSet<string> PalavrasDeLigacao = new(StringComparer.OrdinalIgnoreCase)
    {
        // inglês
        "i", "i'm", "i've", "i'll", "i'd", "and", "but", "so", "just", "the", "a", "an", "to", "of", "or", "because", "that",
        "if", "with", "my", "your", "we", "he", "she", "they", "in", "on", "for", "is", "was", "what", "like",
        "into", "um", "uh",
        // português
        "eu", "e", "mas", "então", "só", "o", "os", "as", "um", "uma", "de", "do", "da", "dos", "das", "em", "no", "na",
        "que", "se", "com", "por", "para", "pra", "meu", "minha", "porque", "é",
    };

    /// <summary>
    /// Palavras do inglês que só levam maiúscula no começo da frase. Sem "I", artigos e preposições, que aparecem em
    /// nomes e títulos.
    /// </summary>
    private static readonly HashSet<string> SoNoComeco = new(StringComparer.OrdinalIgnoreCase)
    {
        "he", "she", "it", "we", "you", "they", "this", "that", "is", "are", "was", "do", "does", "did", "can", "could",
        "will", "would", "should", "have", "has", "what", "why", "how", "where", "when", "who", "no", "yes", "not", "but", "so",
        "if", "because", "well", "okay", "there", "here", "he's", "she's", "it's", "we're", "you're", "they're", "that's",
        "what's", "don't",
    };

    private static readonly char[] PontuacaoFinal = ['.', '?', '!', '…'];
    private static readonly char[] PontuacaoPausa = [',', ';', ':'];
    private static readonly char[] FechamentoIgnorado = ['"', '\'', ')', ']', '»', '”', '’'];

    /// <summary>Abreviações (sem o ponto, minúsculas) que não terminam frase.</summary>
    private static readonly HashSet<string> Abreviacoes = new(StringComparer.OrdinalIgnoreCase)
    {
        // inglês
        // Só títulos e abreviações que quase nunca fecham sentença; palavras comuns ("no", "mar") e
        // abreviações que costumam terminar frase ("p.m.", "U.S.", "etc.") ficam de fora.
        "mr", "mrs", "ms", "dr", "prof", "sr", "jr", "st", "mt", "vs", "vol", "fig", "approx", "dept", "gov", "lt", "capt", "rev", "hon",
        "e.g", "i.e",
        // português
        "sra", "srta", "dra", "profa", "av", "sto", "sta", "nº", "pág", "exmo", "exma", "ilmo", "ilma", "v.exa",
    };

    /// <summary>Palavras (minúsculas) que abrem um título numerado.</summary>
    private static readonly HashSet<string> PalavrasTitulo = new(StringComparer.OrdinalIgnoreCase)
    {
        "chapter", "part", "book", "volume", "capítulo", "capitulo", "parte", "livro",
    };

    /// <summary>Números por extenso (minúsculos) aceitos depois da palavra do título.</summary>
    private static readonly HashSet<string> NumerosPorExtenso = new(StringComparer.OrdinalIgnoreCase)
    {
        "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen",
        "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen", "twenty", "thirty", "forty", "fifty",
        "sixty", "seventy", "eighty", "ninety", "hundred",
        "um", "dois", "três", "tres", "quatro", "cinco", "seis", "sete", "oito", "nove", "dez", "onze", "doze", "treze",
        "catorze", "quatorze", "quinze", "dezesseis", "dezessete", "dezoito", "dezenove", "vinte", "trinta", "quarenta",
        "cinquenta", "sessenta", "setenta", "oitenta", "noventa", "cem",
    };

    /// <summary>
    /// Junta à anterior o pedaço que vem sem espaço antes e começa com sinal ("-G.", "-lo", ".400", ",000", ".S.",
    /// "'água", "%"), quando a anterior termina em letra ou número: o Whisper marca o começo de cada palavra com um espaço,
    /// e o pedaço sem espaço é continuação. O tempo vai do começo da primeira ao fim da segunda; a confiança fica a menor
    /// das duas. Pedaço com espaço antes (" - ", " -aquilo") não junta.
    /// </summary>
    internal static List<Palavra> JuntarColados(IReadOnlyList<Palavra> palavras)
    {
        var resultado = new List<Palavra>(palavras.Count);
        foreach (var p in palavras)
        {
            var texto = p.Texto;
            var anterior = resultado.Count > 0 ? resultado[^1].Texto.TrimEnd() : string.Empty;
            if (texto.Length > 0 && !char.IsWhiteSpace(texto[0]) && !char.IsLetterOrDigit(texto[0])
                && anterior.Length > 0 && char.IsLetterOrDigit(anterior[^1]))
            {
                var a = resultado[^1];
                var confianca = a.Confianca is { } ca && p.Confianca is { } cp ? Math.Min(ca, cp) : a.Confianca ?? p.Confianca;
                resultado[^1] = a with { Texto = anterior + texto.TrimEnd(), Fim = Math.Max(a.Fim, p.Fim), Confianca = confianca };
                continue;
            }

            resultado.Add(p);
        }

        return resultado;
    }

    public static IReadOnlyList<Frase> Montar(TranscricaoBruta bruta)
    {
        var palavras = JuntarColados(bruta.Palavras)
            .Select(p => p with { Texto = p.Texto.Trim() })
            .Where(p => p.Texto.Length > 0)
            .OrderBy(p => p.Inicio)
            .ToList();

        if (palavras.Count == 0)
        {
            return FrasesDosSegmentos(bruta.Segmentos);
        }

        var pontuada = palavras.Count(p => TerminaEmPontuacaoFinal(p.Texto)) >= palavras.Count * PontuadaAcima;
        var frases = new List<Frase>();
        var atual = new List<Palavra>();
        for (var i = 0; i < palavras.Count; i++)
        {
            var palavra = palavras[i];
            var proxima = i + 1 < palavras.Count ? palavras[i + 1] : null;
            atual.Add(palavra);

            var fecha = proxima is null
                || TerminaSentenca(palavra.Texto, proxima.Texto)
                || (proxima.Inicio - palavra.Fim >= PausaQueFechaFrase.TotalSeconds
                    && !(pontuada && FraseAberta(palavra.Texto, proxima.Texto, proxima.Inicio - palavra.Fim)))
                || (palavra.Confianca is null) != (proxima.Confianca is null)
                || FalaColada(atual, proxima.Texto);

            // "Chapter" [pausa] "Three It was...": o número fica com o título, e o título fecha a frase.
            if (proxima is not null && atual.Count == 1 && EPalavraTitulo(palavra.Texto) && ENumero(proxima.Texto))
            {
                fecha = false;
            }
            else if (proxima is not null && atual.Count == 2 && EPalavraTitulo(atual[0].Texto) && ENumero(palavra.Texto)
                && !ComecaMinuscula(proxima.Texto))
            {
                fecha = true;
            }
            if (fecha)
            {
                frases.AddRange(DividirSeLonga(atual));
                atual = [];
            }
        }

        return frases;
    }

    /// <summary>
    /// <paramref name="proxima"/> começa outra fala, colada pelo Whisper na de <paramref name="atual"/> sem pontuação: no
    /// Superman, "…good I don't know doing good Is that really how you feel?" são duas pessoas, e a tradução perdia a
    /// pergunta. Nas 27 transcrições guardadas (6.020 frases, com repetição de mídia) a maiúscula no meio é quase sempre
    /// isso. Ficam de fora a fala toda em maiúsculas (legenda), o trecho entre aspas ou colchetes (título de música), a
    /// palavra repetida ("that That") e a fala de uma palavra só antes ("I" [1,2 s] "Can").
    /// </summary>
    internal static bool FalaColada(IReadOnlyList<Palavra> atual, string proxima)
    {
        static string Limpa(string t) => t.Trim().Trim('"', '\'', '(', ')', '“', '”', '‘', '’', '.', ',', '?', '!', '…', ':', ';').Replace('’', '\'');
        if (atual.Count < 2 || proxima.Length == 0 || !char.IsUpper(proxima[0]) || !SoNoComeco.Contains(Limpa(proxima)))
        {
            return false;
        }

        var anterior = atual[^1].Texto;
        return anterior.Length > 0 && char.IsLetterOrDigit(anterior[^1])
            && !string.Equals(Limpa(anterior), Limpa(proxima), StringComparison.OrdinalIgnoreCase)
            && (proxima.Count(char.IsLetter) < 2 || proxima.Any(char.IsLower))
            && atual.Any(p => p.Texto.Any(char.IsLower))
            && !atual.Any(p => p.Texto.StartsWith('[') || p.Texto.StartsWith('♪') || p.Texto.TrimStart('(').StartsWith('"') || p.Texto.StartsWith('“'));
    }

    private static bool TerminaEmPontuacaoFinal(string texto)
    {
        var t = texto.TrimEnd(FechamentoIgnorado);
        return t.Length > 0 && Array.IndexOf(PontuacaoFinal, t[^1]) >= 0;
    }

    /// <summary>
    /// A frase não acabou na pausa: <paramref name="proxima"/> em minúscula, ou <paramref name="anterior"/> sem pontuação
    /// final e uma palavra de ligação, com a pausa até
    /// <see cref="PausaQueNaoFechaFraseAberta"/>.
    /// </summary>
    internal static bool FraseAberta(string anterior, string proxima, double pausa)
    {
        if (pausa > PausaQueNaoFechaFraseAberta.TotalSeconds)
        {
            return false;
        }

        // "less than a..." [1,6 s] "a decade.": com pontuação, só a minúscula diz que continua (como em TerminaSentenca).
        if (TerminaEmPontuacaoFinal(anterior))
        {
            return ComecaMinuscula(proxima);
        }

        var palavra = anterior.Trim().TrimEnd(FechamentoIgnorado).TrimEnd(PontuacaoPausa).TrimStart('"', '\'', '(', '“', '‘', '«');
        return ComecaMinuscula(proxima) || PalavrasDeLigacao.Contains(palavra);
    }

    /// <summary>Pontuação final que não é abreviação nem inicial, seguida de palavra que não começa com minúscula.</summary>
    internal static bool TerminaSentenca(string texto, string? proximo)
    {
        var t = texto.TrimEnd(FechamentoIgnorado);
        if (t.Length == 0 || Array.IndexOf(PontuacaoFinal, t[^1]) < 0)
        {
            return false;
        }

        if (t[^1] == '.')
        {
            var semPonto = t.TrimEnd('.').TrimStart('(', '"', '\'', '“', '‘', '«');
            if (Abreviacoes.Contains(semPonto))
            {
                return false;
            }

            // Inicial ("J." em "J. R. R. Tolkien").
            if (semPonto.Length == 1 && char.IsUpper(semPonto[0]))
            {
                return false;
            }
        }

        // "e.g. something", "3 p.m. today": a sentença continua.
        var inicioProximo = proximo?.TrimStart('"', '\'', '(', '“', '‘', '«', '¿', '¡');
        return string.IsNullOrEmpty(inicioProximo) || !char.IsLower(inicioProximo[0]);
    }

    private static bool ComecaMinuscula(string texto)
    {
        var t = texto.TrimStart('"', '\'', '(', '“', '‘', '«');
        return t.Length > 0 && char.IsLower(t[0]);
    }

    /// <summary>"Chapter", "Capítulo"..., com maiúscula (não "part of the plan").</summary>
    private static bool EPalavraTitulo(string texto)
    {
        var t = texto.TrimEnd('.', ':', ',');
        return t.Length > 0 && char.IsUpper(t[0]) && PalavrasTitulo.Contains(t);
    }

    /// <summary>"3", "III", "Three", "Twenty-One", "Três" (com ou sem pontuação no fim).</summary>
    internal static bool ENumero(string texto)
    {
        var t = texto.TrimEnd(FechamentoIgnorado).TrimEnd('.', ',', ':', ';', '!', '?');
        if (t.Length == 0)
        {
            return false;
        }

        if (t.All(char.IsDigit) || t.All(c => "IVXLC".Contains(c, StringComparison.Ordinal)))
        {
            return true;
        }

        return t.Split('-').All(NumerosPorExtenso.Contains);
    }

    private static IEnumerable<Frase> DividirSeLonga(List<Palavra> palavras)
    {
        var restantes = palavras;
        while (restantes.Count > 1 && restantes[^1].Fim - restantes[0].Inicio > DuracaoMaxima.TotalSeconds)
        {
            // Último ponto de corte (vírgula, ponto e vírgula, dois-pontos) que ainda cabe na duração máxima.
            var limite = restantes[0].Inicio + DuracaoMaxima.TotalSeconds;
            var corte = -1;
            for (var i = 0; i < restantes.Count - 1 && restantes[i].Fim <= limite; i++)
            {
                var t = restantes[i].Texto.TrimEnd(FechamentoIgnorado);
                if (t.Length > 0 && Array.IndexOf(PontuacaoPausa, t[^1]) >= 0)
                {
                    corte = i;
                }
            }

            if (corte < 0)
            {
                // Sem vírgula: corta na maior pausa entre palavras dentro do limite.
                var maiorPausa = -1d;
                for (var i = 0; i < restantes.Count - 1 && restantes[i].Fim <= limite; i++)
                {
                    var pausa = restantes[i + 1].Inicio - restantes[i].Fim;
                    if (pausa > maiorPausa)
                    {
                        maiorPausa = pausa;
                        corte = i;
                    }
                }
            }

            if (corte < 0)
            {
                corte = 0;
            }

            yield return CriarFrase(restantes.Take(corte + 1).ToList());
            restantes = restantes.Skip(corte + 1).ToList();
        }

        if (restantes.Count > 0)
        {
            yield return CriarFrase(restantes);
        }
    }

    /// <summary>Começo da 1ª palavra da frase (ver <see cref="TempoFala.InicioPalavra"/>).</summary>
    internal static double InicioFrase(Palavra primeira) => TempoFala.InicioPalavra(primeira);

    private static Frase CriarFrase(List<Palavra> palavras)
    {
        var lista = palavras.Select(p => p with { Inicio = Arredondar(p.Inicio), Fim = Arredondar(p.Fim) }).ToList();
        lista[0] = lista[0] with { Inicio = Arredondar(InicioFrase(lista[0])) };
        return new(lista[0].Inicio, lista[^1].Fim, string.Join(' ', palavras.Select(p => p.Texto)), null, lista);
    }

    private static List<Frase> FrasesDosSegmentos(IReadOnlyList<SegmentoBruto> segmentos) =>
        segmentos
            .OrderBy(s => s.Inicio)
            .Where(s => s.Texto.Trim().Length > 0)
            .Select(s => new Frase(Arredondar(s.Inicio), Arredondar(s.Fim), s.Texto.Trim(), null, []))
            .ToList();

    private static double Arredondar(double segundos) => Math.Round(segundos, 3, MidpointRounding.AwayFromZero);
}
