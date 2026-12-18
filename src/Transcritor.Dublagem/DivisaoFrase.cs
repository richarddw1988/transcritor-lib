using Transcritor.Core.Modelos;

namespace Transcritor.Dublagem;

/// <summary>
/// Onde cortar uma frase longa para a dublagem acompanhar o original por partes: só depois de pontuação (vírgula,
/// ponto e vírgula, dois-pontos, fim de oração) ou numa pausa de <see cref="PausaMinima"/> ou mais entre palavras.
/// Sem isso a voz dublada segue o próprio ritmo do começo ao fim da frase, e numa frase de 12 s chega a ficar mais de
/// 1 s adiantada ou atrasada no meio (medido no 1º minuto do curso: a 1ª frase terminou 1,4 s antes do original).
/// </summary>
internal static class DivisaoFrase
{
    /// <summary>Parte de uma frase: índices das palavras (inclusive) e, quando vêm de uma pausa da boca, os tempos dela.</summary>
    /// <param name="De">Índice da 1ª palavra.</param>
    /// <param name="Ate">Índice da última palavra.</param>
    /// <param name="Inicio">Onde a boca volta a abrir depois da pausa anterior; nulo = o começo da 1ª palavra.</param>
    /// <param name="Fim">Onde a boca fecha na pausa seguinte; nulo = o fim da última palavra.</param>
    internal readonly record struct ParteFrase(int De, int Ate, double? Inicio, double? Fim);

    /// <summary>Pausa entre palavras que já serve de corte, mesmo sem pontuação (segundos).</summary>
    internal const double PausaMinima = 0.3;

    /// <summary>Menor parte aceitável (segundos): menos que isso a voz fica picada.</summary>
    internal const double ParteMinima = 1.5;

    /// <summary>
    /// Partes da frase, como intervalos de índices de palavras (inclusive). Corta no primeiro ponto possível depois de
    /// <paramref name="alvo"/> segundos, desde que sobre pelo menos <see cref="ParteMinima"/>. Uma parte só = não divide.
    /// </summary>
    internal static IReadOnlyList<(int De, int Ate)> Partes(IReadOnlyList<Palavra> palavras, double alvo)
    {
        var partes = new List<(int, int)>();
        if (palavras.Count == 0)
        {
            return partes;
        }

        var inicio = 0;
        for (var i = 0; i < palavras.Count - 1; i++)
        {
            var duracao = palavras[i].Fim - palavras[inicio].Inicio;
            var resto = palavras[^1].Fim - palavras[i + 1].Inicio;
            if (duracao >= alvo && resto >= ParteMinima && Corte(palavras[i], palavras[i + 1]))
            {
                partes.Add((inicio, i));
                inicio = i + 1;
            }
        }

        partes.Add((inicio, palavras.Count - 1));
        return partes;
    }

    /// <summary>
    /// Partes cortadas onde a boca para (pausas achadas na energia do áudio). O Whisper estica a palavra vizinha por
    /// cima da pausa ("quer" de 115,25 a 116,49 s com a boca parada de 115,44 a 116,49 s, no Malcolm), então cada palavra
    /// fica do lado da pausa onde tem mais tempo com voz, e a parte começa e termina onde a pausa diz, não onde a palavra
    /// diz. Uma parte só = não divide.
    /// </summary>
    internal static IReadOnlyList<ParteFrase> NasPausas(IReadOnlyList<Palavra> palavras, IReadOnlyList<(double Inicio, double Fim)> pausas)
    {
        var cortes = new SortedDictionary<int, (double Inicio, double Fim)>();
        foreach (var pausa in pausas)
        {
            var ultima = -1;
            for (var i = 0; i < palavras.Count; i++)
            {
                var antes = Math.Max(0, Math.Min(palavras[i].Fim, pausa.Inicio) - palavras[i].Inicio);
                var depois = Math.Max(0, palavras[i].Fim - Math.Max(palavras[i].Inicio, pausa.Fim));
                if (antes > 0 && antes >= depois)
                {
                    ultima = i;
                }
            }

            if (ultima >= 0 && ultima < palavras.Count - 1)
            {
                cortes[ultima] = pausa;
            }
        }

        var partes = new List<ParteFrase>();
        var de = 0;
        double? inicio = null;
        foreach (var (corte, pausa) in cortes)
        {
            partes.Add(new ParteFrase(de, corte, inicio, pausa.Inicio));
            de = corte + 1;
            inicio = pausa.Fim;
        }

        if (palavras.Count > 0)
        {
            partes.Add(new ParteFrase(de, palavras.Count - 1, inicio, null));
        }

        return partes;
    }

    /// <summary>Pausa sem pontuação antes dela que corta a fala mesmo quando ela caberia inteira (segundos).</summary>
    internal const double PausaSemPontuacao = 1.0;

    /// <summary>
    /// Junta de novo as partes cortadas numa pausa curta (menos de <see cref="PausaSemPontuacao"/>) no meio da oração
    /// (palavra antes dela sem pontuação), se juntas não passam de <paramref name="maximo"/> segundos; se passam, a parte
    /// de antes vai até o começo da seguinte, sem silêncio entre elas. Cada parte é gerada sozinha e termina com
    /// entonação de fim de frase: no Malcolm, "…para integrar seus | softwares…" e "…eles vão | para pessoas…", com a
    /// pausa de 0,35 e 0,55 s do original, soavam como palavra comida, e "Do... them want to come?" virou "Eles"
    /// arrastado e depois "eles querem vir?".
    /// </summary>
    internal static IReadOnlyList<ParteFrase> JuntarPausasCurtas(IReadOnlyList<Palavra> palavras, IReadOnlyList<ParteFrase> partes, double maximo)
    {
        var saida = new List<ParteFrase>(partes.Count);
        foreach (var p in partes)
        {
            if (saida.Count > 0)
            {
                var a = saida[^1];
                var texto = palavras[a.Ate].Texto.TrimEnd();
                var pontuada = texto.Length > 0 && char.IsPunctuation(texto[^1]);
                var inicioSeguinte = p.Inicio ?? palavras[p.De].Inicio;
                if (!pontuada && inicioSeguinte - (a.Fim ?? palavras[a.Ate].Fim) < PausaSemPontuacao)
                {
                    var juntas = (p.Fim ?? palavras[p.Ate].Fim) - (a.Inicio ?? palavras[a.De].Inicio);
                    if (maximo <= 0 || juntas <= maximo)
                    {
                        saida[^1] = new ParteFrase(a.De, p.Ate, a.Inicio, p.Fim);
                        continue;
                    }

                    saida[^1] = a with { Fim = inicioSeguinte };
                }
            }

            saida.Add(p);
        }

        return saida;
    }

    /// <summary>
    /// Corta entre palavras, sem pontuação nem pausa, a parte que ainda passa de <paramref name="maximo"/> segundos, em
    /// pedaços de perto de <paramref name="alvo"/>: a transcrição de fala corrida às vezes vem sem vírgula nenhuma (no
    /// Malcolm, uma fala de 8,7 s ficou inteira e a voz chegou fora da boca no fim dela).
    /// </summary>
    internal static IReadOnlyList<ParteFrase> Forcar(
        IReadOnlyList<Palavra> palavras, IReadOnlyList<(int De, int Ate)> partes, double alvo, double maximo)
    {
        var saida = new List<ParteFrase>();
        foreach (var (de, ate) in partes)
        {
            var duracao = palavras[ate].Fim - palavras[de].Inicio;
            var pedacos = duracao > maximo ? Math.Max(2, (int)Math.Round(duracao / alvo)) : 1;
            var inicio = de;
            for (var k = 1; k < pedacos && inicio < ate; k++)
            {
                var tempo = palavras[de].Inicio + (duracao * k / pedacos);
                var corte = inicio;
                for (var i = inicio; i < ate; i++)
                {
                    if (Math.Abs(palavras[i].Fim - tempo) < Math.Abs(palavras[corte].Fim - tempo))
                    {
                        corte = i;
                    }
                }

                saida.Add(new ParteFrase(inicio, corte, null, null));
                inicio = corte + 1;
            }

            saida.Add(new ParteFrase(inicio, ate, null, null));
        }

        return saida;
    }

    /// <summary>
    /// Pedaços de até <paramref name="maximo"/> segundos de uma frase que veio longa e sem pontuação (várias falas numa
    /// frase só: no Malcolm, 22 s com 4 pessoas falando). Corta na maior pausa entre palavras, com preferência por fim de
    /// oração, vírgula e palavra seguinte com maiúscula, e repete em cada lado até caber.
    /// </summary>
    internal static IReadOnlyList<(int De, int Ate)> Oracoes(IReadOnlyList<Palavra> palavras, double maximo)
    {
        var pedacos = new List<(int, int)>();
        if (palavras.Count > 0)
        {
            Cortar(0, palavras.Count - 1);
        }

        return pedacos;

        void Cortar(int de, int ate)
        {
            if (ate <= de || palavras[ate].Fim - palavras[de].Inicio <= maximo)
            {
                pedacos.Add((de, ate));
                return;
            }

            var melhor = -1;
            var nota = double.MinValue;
            for (var i = de; i < ate; i++)
            {
                var antes = palavras[i].Fim - palavras[de].Inicio;
                var depois = palavras[ate].Fim - palavras[i + 1].Inicio;
                var texto = palavras[i].Texto.TrimEnd();
                var seguinte = palavras[i + 1].Texto.TrimStart();
                var n = (palavras[i + 1].Inicio - palavras[i].Fim)
                    + (texto.EndsWith('.') || texto.EndsWith('?') || texto.EndsWith('!') ? 1 : 0)
                    + (texto.EndsWith(',') || texto.EndsWith(';') || texto.EndsWith(':') ? 0.2 : 0)
                    + (Maiuscula(seguinte) ? 0.3 : 0)
                    - (antes < ParteMinima || depois < ParteMinima ? 10 : 0);
                if (n > nota)
                {
                    (melhor, nota) = (i, n);
                }
            }

            Cortar(de, melhor);
            Cortar(melhor + 1, ate);
        }

        // "I", "I'm", "I've" têm maiúscula no meio da oração em inglês: não contam como começo de oração.
        static bool Maiuscula(string t) =>
            t.Length > 0 && char.IsUpper(t[0]) && !(t[0] == 'I' && (t.Length == 1 || !char.IsLetter(t[1])));
    }

    /// <summary>
    /// Reparte a tradução entre as partes na proporção do tempo de boca de cada uma, cortando entre palavras (com
    /// preferência por pontuação perto do ponto certo). Nulo se a tradução tem menos palavras que partes.
    /// </summary>
    internal static IReadOnlyList<string>? Proporcional(string traducao, IReadOnlyList<double> tempos)
    {
        var palavras = traducao.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tempos.Count < 2 || palavras.Length < tempos.Count)
        {
            return null;
        }

        var acumulado = new double[palavras.Length];
        double soma = 0;
        for (var i = 0; i < palavras.Length; i++)
        {
            soma += palavras[i].Count(char.IsLetterOrDigit) + 1;
            acumulado[i] = soma;
        }

        var total = tempos.Sum();
        var partes = new List<string>(tempos.Count);
        var de = 0;
        double tempo = 0;
        for (var k = 0; k < tempos.Count - 1; k++)
        {
            tempo += tempos[k];
            var alvo = soma * tempo / total;
            var folga = soma / tempos.Count * 0.15;
            var ultima = palavras.Length - (tempos.Count - k); // sobra pelo menos uma palavra para cada parte seguinte
            var corte = de;
            var menor = double.MaxValue;
            for (var i = de; i <= ultima; i++)
            {
                var p = palavras[i];
                var erro = Math.Abs(acumulado[i] - alvo) - (p.EndsWith(',') || p.EndsWith('.') || p.EndsWith('?') || p.EndsWith('!') || p.EndsWith(';') ? folga : 0);
                if (erro < menor)
                {
                    (corte, menor) = (i, erro);
                }
            }

            partes.Add(string.Join(' ', palavras[de..(corte + 1)]));
            de = corte + 1;
        }

        partes.Add(string.Join(' ', palavras[de..]));
        return partes;
    }

    /// <summary>
    /// Quanto a vírgula ou o ponto da tradução pode ficar longe do ponto correspondente do original (fração das letras da
    /// frase) para valer como o mesmo corte, em <see cref="NaPontuacao"/>.
    /// </summary>
    internal const double DesvioPontuacao = 0.2;

    /// <summary>
    /// Reparte a tradução na pontuação que corresponde à do original: quando toda parte do original termina em vírgula,
    /// ponto ou parecido, a da tradução termina na pontuação dela mais perto da mesma altura da frase (em letras, até
    /// <see cref="DesvioPontuacao"/>). Nulo se uma parte do original não termina em pontuação ou a tradução não tem uma
    /// por perto. Repartir pelo tempo quebrava a oração: "Mitig, | what were those things?" saía "Mitig, o que eram |
    /// aquelas coisas?" (a pausa do ator depois do nome dá a ele mais tempo do que letras); no Derry, no Malcolm e no
    /// Superman (2026-12-12), 11 dos 32 cortes eram assim ("mais paciente, menos | irritadiço").
    /// </summary>
    internal static IReadOnlyList<string>? NaPontuacao(IReadOnlyList<string> originais, string traducao)
    {
        static double Letras(string t) => t.Count(char.IsLetterOrDigit);
        static bool Pontuada(string t) => t.TrimEnd().TrimEnd('"', '\'', '”', '’') is { Length: > 0 } f && ",.;:!?…".Contains(f[^1], StringComparison.Ordinal);

        var palavras = traducao.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var totalOriginal = originais.Sum(Letras);
        var totalTraducao = Letras(traducao);
        if (originais.Count < 2 || totalOriginal <= 0 || totalTraducao <= 0)
        {
            return null;
        }

        var partes = new List<string>(originais.Count);
        var de = 0;
        double antes = 0;
        for (var k = 0; k < originais.Count - 1; k++)
        {
            antes += Letras(originais[k]);
            if (!Pontuada(originais[k]))
            {
                return null;
            }

            var corte = -1;
            var menor = DesvioPontuacao;
            var letras = Letras(string.Concat(palavras.Take(de)));
            for (var i = de; i < palavras.Length - 1; i++)
            {
                letras += Letras(palavras[i]);
                var desvio = Math.Abs((letras / totalTraducao) - (antes / totalOriginal));
                if (Pontuada(palavras[i]) && desvio <= menor)
                {
                    (corte, menor) = (i, desvio);
                }
            }

            if (corte < 0)
            {
                return null;
            }

            partes.Add(string.Join(' ', palavras[de..(corte + 1)]));
            de = corte + 1;
        }

        partes.Add(string.Join(' ', palavras[de..]));
        return partes;
    }

    /// <summary>
    /// A repartição dá a cada parte um pedaço da tradução compatível com o tempo de boca dela: a fatia de letras de
    /// cada parte fica entre <paramref name="minimo"/> e <paramref name="maximo"/> vezes a fatia de tempo. No Malcolm o
    /// modelo deu 39% do texto a uma parte com 90% do tempo: ela sobrou muda no fim e a outra teve de ser encurtada.
    /// </summary>
    internal static bool Proporcionada(IReadOnlyList<string> partes, IReadOnlyList<double> tempos, double minimo = 0.6, double maximo = 1.6)
    {
        var letras = partes.Select(p => (double)p.Count(char.IsLetterOrDigit)).ToList();
        var totalLetras = letras.Sum();
        var totalTempo = tempos.Sum();
        if (totalLetras <= 0 || totalTempo <= 0)
        {
            return false;
        }

        for (var k = 0; k < partes.Count; k++)
        {
            var razao = letras[k] / totalLetras / (tempos[k] / totalTempo);
            if (razao < minimo || razao > maximo)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Palavras que ligam à seguinte (preposição, artigo, conjunção): parte de fala não termina nelas.</summary>
    private static readonly HashSet<string> Ligacoes = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "o", "as", "os", "um", "uma", "uns", "umas", "de", "da", "do", "das", "dos", "em", "na", "no", "nas", "nos",
        "num", "numa", "pra", "pro", "pras", "pros", "para", "por", "pela", "pelo", "pelas", "pelos", "com", "sem", "ao",
        "aos", "à", "às", "e", "ou", "mas", "nem", "que", "se", "porque", "como", "quando", "meu", "minha", "seu", "sua",
        "seus", "suas", "nosso", "nossa", "the", "an", "to", "of", "in", "on", "at", "for", "with", "and", "or", "but",
        "that", "if", "from", "by", "my", "your", "his", "her", "their", "our", "its",
    };

    /// <summary>
    /// Passa para o começo da parte seguinte a palavra de ligação que ficou no fim de uma parte ("…empresas de alimentos
    /// pra | integrar os softwares…" vira "…empresas de alimentos | pra integrar os softwares…"). Cada parte é gerada
    /// sozinha e termina com entonação de fim de frase: no Malcolm o "pra" solto no fim soou "como se não tivesse conexão
    /// com a frase". A parte fica com pelo menos uma palavra. Pelo mesmo motivo, o fim da frase anterior (até duas palavras e o
    /// ponto) que ficou no começo da parte seguinte volta para a anterior.
    /// </summary>
    internal static IReadOnlyList<string> SemLigacaoNoFim(IReadOnlyList<string> partes)
    {
        var palavras = partes.Select(p => p.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList()).ToList();
        for (var k = 0; k < palavras.Count - 1; k++)
        {
            // O fim da frase anterior no começo da parte ("…vai causar | problemas. Mais do que…", Superman, 3:11): volta
            // para a parte dela, que é gerada sozinha e terminava no meio da oração.
            var fim = palavras[k + 1].FindIndex(FimDeFrase);
            if (fim is 0 or 1 && fim < palavras[k + 1].Count - 1 && palavras[k].Count > 0 && !FimDeFrase(palavras[k][^1])
                && char.IsLower(palavras[k + 1][0][0]))
            {
                palavras[k].AddRange(palavras[k + 1].Take(fim + 1));
                palavras[k + 1].RemoveRange(0, fim + 1);
            }

            var sujeito = SujeitoPendurado(palavras[k], palavras[k + 1]);
            palavras[k + 1].InsertRange(0, palavras[k][^sujeito..]);
            palavras[k].RemoveRange(palavras[k].Count - sujeito, sujeito);
            while (palavras[k].Count > 1 && Ligacoes.Contains(palavras[k][^1]))
            {
                palavras[k + 1].Insert(0, palavras[k][^1]);
                palavras[k].RemoveAt(palavras[k].Count - 1);
            }
        }

        return palavras.Select(p => string.Join(' ', p)).ToList();
    }

    private static bool FimDeFrase(string palavra) => palavra.TrimEnd('"', '\'', '”', '’') is { Length: > 0 } p && ".!?…".Contains(p[^1], StringComparison.Ordinal);

    /// <summary>
    /// Quantas palavras do fim da parte são a ligação com o sujeito do verbo da parte seguinte ("…antes de você | assumir", "…mas eu |
    /// questiono"): cortado ali, o verbo fica sem dono e o encurtamento mudava a forma dele ("antes de você | assumiu e decidiu…",
    /// Superman, 2:58). "Tanto amor pra ela | que…" não conta: ali o pronome fecha a oração. 0 = nada a passar.
    /// </summary>
    private static int SujeitoPendurado(List<string> parte, List<string> seguinte)
    {
        if (parte.Count < 3 || seguinte.Count == 0 || !char.IsLower(seguinte[0][0]) || Ligacoes.Contains(seguinte[0])
            || parte[^1].ToLowerInvariant() is not ("eu" or "você" or "vocês" or "nós" or "ele" or "ela" or "eles" or "elas"))
        {
            return 0;
        }

        var antes = parte[^2].ToLowerInvariant();
        var quantas = antes is "que" or "se" or "quando" or "mas" or "porque" or "e" or "enquanto" ? 2
            : antes == "de" && parte[^3].ToLowerInvariant() is ("antes" or "depois") ? 3
            : 0;
        return quantas < parte.Count ? quantas : 0;
    }

    /// <summary>
    /// Devolve à versão curta a palavra de ligação com que a completa começa (a parte que continua a anterior: "pra
    /// integrar os softwares…"): no Malcolm o encurtamento tirou o "pra" e ficou "…empresas de alimentos | integrar
    /// softwares…".
    /// </summary>
    internal static string ComLigacaoDoComeco(string completa, string curta)
    {
        var primeira = completa.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        var t = curta.Trim();
        if (primeira is null || t.Length == 0 || !Ligacoes.Contains(primeira) || !char.IsLower(primeira[0])
            || t.Split(' ', 2)[0].Equals(primeira, StringComparison.OrdinalIgnoreCase))
        {
            return curta;
        }

        // Maiúscula que o modelo pôs no começo sai ("e Culpe o governo…" no Thunderbolts), a não ser que a palavra venha
        // com maiúscula também na completa (nome: "pra Dewey ver…").
        var inicio = t.Split(' ', 2)[0];
        var nome = completa.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1)
            .Any(p => p.Trim(Pontuacao).Equals(inicio.Trim(Pontuacao), StringComparison.Ordinal));
        var minuscula = char.ToLowerInvariant(inicio[0]) + inicio[1..];
        return $"{primeira} {(nome ? t : minuscula + t[inicio.Length..])}";
    }

    private static readonly char[] Pontuacao = ['.', ',', '!', '?', ';', ':', '"', '…'];

    private static bool Corte(Palavra palavra, Palavra seguinte) =>
        palavra.Texto.TrimEnd().EndsWith(',') || palavra.Texto.TrimEnd().EndsWith(';') || palavra.Texto.TrimEnd().EndsWith(':')
        || palavra.Texto.TrimEnd().EndsWith('.') || palavra.Texto.TrimEnd().EndsWith('?') || palavra.Texto.TrimEnd().EndsWith('!')
        || seguinte.Inicio - palavra.Fim >= PausaMinima;

    /// <summary>As partes usam as mesmas palavras da tradução, na mesma ordem (o modelo só cortou, não reescreveu).</summary>
    internal static bool MesmasPalavras(string traducao, IReadOnlyList<string> partes) =>
        partes.All(p => !string.IsNullOrWhiteSpace(p))
        && RevisaoTraducao.Palavras(traducao).SequenceEqual(partes.SelectMany(RevisaoTraducao.Palavras));
}
