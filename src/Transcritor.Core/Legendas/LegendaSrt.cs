using System.Globalization;
using System.Text;
using Transcritor.Core.Modelos;

namespace Transcritor.Core.Legendas;

/// <summary>Uma legenda: número, tempos em segundos (precisão de milissegundos) e até duas linhas.</summary>
public sealed record ItemLegenda(int Numero, double Inicio, double Fim, IReadOnlyList<string> Linhas);

/// <summary>Regras de corte e tempo da legenda (padrão parecido com o das plataformas de streaming).</summary>
public sealed class OpcoesLegenda
{
    /// <summary>Caracteres por linha.</summary>
    public int CaracteresPorLinha { get; set; } = 42;

    /// <summary>Linhas por legenda.</summary>
    public int Linhas { get; set; } = 2;

    /// <summary>Tempo mínimo na tela (segundos).</summary>
    public double DuracaoMinima { get; set; } = 0.833;

    /// <summary>Tempo máximo na tela (segundos).</summary>
    public double DuracaoMaxima { get; set; } = 7;

    /// <summary>Intervalo mínimo entre uma legenda e a seguinte (segundos; 2 quadros a 24 fps).</summary>
    public double Intervalo { get; set; } = 0.083;

    /// <summary>
    /// Quanto a legenda fica na tela depois de a fala acabar (segundos). Na legenda profissional inglesa do Malcolm (E01,
    /// 345 legendas), mediana de 0,32 s depois do fim da fala.
    /// </summary>
    public double FolgaFim { get; set; } = 0.3;

    /// <summary>
    /// Velocidade de leitura (caracteres por segundo): a legenda fica pelo menos o tempo de ler. Com 0,3 s de folga e 20
    /// caracteres por segundo, o fim ficou a menos de 0,25 s do da legenda profissional em 61% (erro típico 0,20 s).
    /// </summary>
    public double CaracteresPorSegundo { get; set; } = 20;
}

/// <summary>
/// Monta legendas no formato SRT (<c>00:01:18,579 --> 00:01:21,207</c>) a partir do JSON da transcrição: cada frase
/// vira uma ou mais legendas de até <see cref="OpcoesLegenda.Linhas"/> linhas; a frase longa é cortada pelo tempo das
/// palavras (de preferência depois de pontuação). Na tradução, que não tem tempo por palavra, o texto é cortado nos
/// mesmos tempos, na proporção dos caracteres.
/// </summary>
public static class LegendaSrt
{
    /// <summary>
    /// Lê um arquivo SRT: número, tempos (<c>00:01:18,579 --> 00:01:21,207</c>, também com ponto) e linhas. Bloco sem
    /// tempo válido é ignorado; tags de formatação (<c>&lt;i&gt;</c>, <c>{\an8}</c>) são tiradas.
    /// </summary>
    public static IReadOnlyList<ItemLegenda> Ler(string conteudo)
    {
        ArgumentNullException.ThrowIfNull(conteudo);
        var itens = new List<ItemLegenda>();
        var blocos = System.Text.RegularExpressions.Regex.Split(conteudo.Replace("\r\n", "\n", StringComparison.Ordinal).Trim('\uFEFF', '\n', ' '), @"\n\s*\n");
        foreach (var bloco in blocos)
        {
            var linhas = bloco.Split('\n').Select(l => l.Trim()).ToList();
            var indiceTempo = linhas.FindIndex(l => l.Contains("-->", StringComparison.Ordinal));
            if (indiceTempo < 0)
            {
                continue;
            }

            var partes = linhas[indiceTempo].Split("-->", StringSplitOptions.TrimEntries);
            if (partes.Length != 2 || LerTempo(partes[0]) is not { } inicio || LerTempo(partes[1].Split(' ')[0]) is not { } fim)
            {
                continue;
            }

            var numero = indiceTempo > 0 && int.TryParse(linhas[indiceTempo - 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
                ? n : itens.Count + 1;
            var texto = linhas.Skip(indiceTempo + 1)
                .Select(l => System.Text.RegularExpressions.Regex.Replace(l, @"<[^>]*>|\{[^}]*\}", string.Empty).Trim())
                .Where(l => l.Length > 0)
                .ToList();
            itens.Add(new ItemLegenda(numero, inicio, fim, texto));
        }

        return itens;
    }

    /// <summary>
    /// O que é falado na legenda: sem descrição de som ("[door slams]", "(laughs)"), música (linha com ♪), nome de quem fala
    /// ("LOIS: Come here.") e travessão de diálogo. Vazio se a legenda não tem fala.
    /// </summary>
    public static string TextoFalado(ItemLegenda item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var partes = new List<string>();
        foreach (var linha in item.Linhas)
        {
            if (linha.Contains('♪', StringComparison.Ordinal) || linha.Contains('#', StringComparison.Ordinal))
            {
                continue;
            }

            var t = System.Text.RegularExpressions.Regex.Replace(linha, @"\[[^\]]*\]|\([^)]*\)", " ");
            t = System.Text.RegularExpressions.Regex.Replace(t, @"^[\s\-–—]*[A-Z][A-Z0-9 .'’]*:\s*", string.Empty);
            t = t.Trim().TrimStart('-', '–', '—').Trim();
            if (t.Any(char.IsLetter))
            {
                partes.Add(t);
            }
        }

        return string.Join(' ', partes);
    }

    private static double? LerTempo(string texto)
    {
        var m = System.Text.RegularExpressions.Regex.Match(texto.Trim(), @"^(\d+):(\d{1,2}):(\d{1,2})[,.](\d{1,3})$");
        if (!m.Success)
        {
            return null;
        }

        var milis = m.Groups[4].Value.PadRight(3, '0');
        return (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 3600) + (int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) * 60)
            + int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) + (int.Parse(milis, CultureInfo.InvariantCulture) / 1000.0);
    }

    /// <summary>Legendas do texto falado (<paramref name="traducao"/> falso) ou da tradução.</summary>
    public static IReadOnlyList<ItemLegenda> Montar(ResultadoTranscricao transcricao, bool traducao = false, OpcoesLegenda? opcoes = null)
    {
        ArgumentNullException.ThrowIfNull(transcricao);
        opcoes ??= new OpcoesLegenda();
        var blocos = new List<(double Inicio, double Fim, string Texto)>();
        foreach (var frase in transcricao.Frases)
        {
            var texto = (traducao ? frase.Traducao : frase.Texto)?.Trim();
            if (string.IsNullOrEmpty(texto))
            {
                continue;
            }

            var partes = Partes(Corrigida(frase), opcoes.CaracteresPorLinha, opcoes.Linhas, opcoes.DuracaoMaxima);
            if (partes.Count == 1 || !traducao)
            {
                blocos.AddRange(partes.Select(p => (p.Inicio, p.Fim, traducao ? texto : p.Texto)));
                continue;
            }

            // Tradução: corta o texto nos mesmos tempos, na proporção dos caracteres do original.
            var cortes = CortesProporcionais(texto, partes.Select(p => p.Texto.Length).ToList());
            for (var k = 0; k < partes.Count; k++)
            {
                blocos.Add((partes[k].Inicio, partes[k].Fim, cortes[k]));
            }
        }

        var itens = new List<ItemLegenda>(blocos.Count);
        for (var i = 0; i < blocos.Count; i++)
        {
            var (inicio, fim, texto) = blocos[i];
            var proximo = i + 1 < blocos.Count ? blocos[i + 1].Inicio - opcoes.Intervalo : double.MaxValue;
            // Fica a folga depois da fala, o tempo de ler e o mínimo na tela, mas sai antes da seguinte entrar (e nunca
            // passa do máximo).
            var leitura = inicio + (texto.Length / opcoes.CaracteresPorSegundo);
            fim = Math.Max(Math.Max(fim + opcoes.FolgaFim, leitura), inicio + opcoes.DuracaoMinima);
            fim = Math.Min(Math.Min(fim, proximo), inicio + opcoes.DuracaoMaxima);
            fim = Math.Max(fim, inicio + 0.1);
            itens.Add(new ItemLegenda(itens.Count + 1, Math.Round(inicio, 3), Math.Round(fim, 3), Quebrar(texto, opcoes.CaracteresPorLinha)));
        }

        return itens;
    }

    /// <summary>Texto SRT das legendas.</summary>
    public static string Srt(IReadOnlyList<ItemLegenda> itens)
    {
        ArgumentNullException.ThrowIfNull(itens);
        var sb = new StringBuilder();
        foreach (var item in itens)
        {
            sb.Append(item.Numero.ToString(CultureInfo.InvariantCulture)).Append('\n')
                .Append(Tempo(item.Inicio)).Append(" --> ").Append(Tempo(item.Fim)).Append('\n');
            foreach (var linha in item.Linhas)
            {
                sb.Append(linha).Append('\n');
            }

            sb.Append('\n');
        }

        return sb.ToString();
    }

    /// <summary>Tempo no formato do SRT: <c>hh:mm:ss,mmm</c>.</summary>
    public static string Tempo(double segundos)
    {
        var ms = (long)Math.Round(Math.Max(0, segundos) * 1000, MidpointRounding.AwayFromZero);
        return string.Create(CultureInfo.InvariantCulture, $"{ms / 3_600_000:00}:{ms / 60_000 % 60:00}:{ms / 1000 % 60:00},{ms % 1000:000}");
    }

    /// <summary>Frase com o começo da 1ª palavra corrigido (<see cref="TempoFala.InicioPalavra"/>; JSON antigo).</summary>
    private static Frase Corrigida(Frase frase)
    {
        if (frase.Palavras.Count == 0)
        {
            return frase;
        }

        var inicio = Math.Min(frase.Fim, Math.Max(frase.Inicio, TempoFala.InicioPalavra(frase.Palavras[0])));
        return frase with { Inicio = inicio };
    }

    /// <summary>Pedaços da frase que cabem numa legenda, cortados entre palavras (de preferência depois de pontuação).</summary>
    private static List<(double Inicio, double Fim, string Texto)> Partes(Frase frase, int porLinha, int linhas, double duracaoMaxima)
    {
        bool Cabe(string texto) => Quebrar(texto, porLinha) is var l && l.Count <= linhas && l.All(x => x.Length <= porLinha);

        var palavras = frase.Palavras;
        if (palavras.Count == 0 || (Cabe(frase.Texto) && frase.Fim - frase.Inicio <= duracaoMaxima))
        {
            return [(frase.Inicio, frase.Fim, frase.Texto)];
        }

        var partes = new List<(double, double, string)>();
        var de = 0;
        while (de < palavras.Count)
        {
            var ate = de;
            var melhor = -1;
            for (var i = de; i < palavras.Count; i++)
            {
                var texto = string.Join(' ', palavras.Skip(de).Take(i - de + 1).Select(p => p.Texto));
                if (i > de && (!Cabe(texto) || palavras[i].Fim - palavras[de].Inicio > duracaoMaxima))
                {
                    break;
                }

                ate = i;
                if (palavras[i].Texto.Length > 0 && ",.;:!?…".Contains(palavras[i].Texto[^1], StringComparison.Ordinal))
                {
                    melhor = i;
                }
            }

            // Corta depois da última pontuação, se ela não deixar o pedaço curto demais; senão onde coube.
            if (ate < palavras.Count - 1 && melhor >= de && melhor - de >= (ate - de) / 2)
            {
                ate = melhor;
            }

            var inicio = de == 0 ? frase.Inicio : palavras[de].Inicio;
            var fim = ate == palavras.Count - 1 ? frase.Fim : palavras[ate].Fim;
            partes.Add((inicio, fim, string.Join(' ', palavras.Skip(de).Take(ate - de + 1).Select(p => p.Texto))));
            de = ate + 1;
        }

        return partes;
    }

    /// <summary>Corta o texto em pedaços com a mesma proporção de tamanhos, sempre entre palavras.</summary>
    private static List<string> CortesProporcionais(string texto, List<int> tamanhos)
    {
        var palavras = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var total = (double)tamanhos.Sum();
        var resultado = new List<string>();
        var usadas = 0;
        var acumulado = 0.0;
        for (var k = 0; k < tamanhos.Count; k++)
        {
            acumulado += tamanhos[k] / total;
            var ate = k == tamanhos.Count - 1 ? palavras.Length : (int)Math.Round(acumulado * palavras.Length);
            ate = Math.Clamp(ate, Math.Min(usadas + 1, palavras.Length), palavras.Length - (tamanhos.Count - k - 1));
            resultado.Add(string.Join(' ', palavras.Skip(usadas).Take(Math.Max(0, ate - usadas))));
            usadas = Math.Max(usadas, ate);
        }

        return resultado;
    }

    /// <summary>Quebra em duas linhas equilibradas quando passa de <paramref name="porLinha"/> caracteres.</summary>
    private static List<string> Quebrar(string texto, int porLinha)
    {
        if (texto.Length <= porLinha)
        {
            return [texto];
        }

        // O espaço que deixa a linha mais longa o mais curta possível; empate: logo depois de pontuação.
        var melhor = -1;
        var maior = int.MaxValue;
        for (var i = 1; i < texto.Length; i++)
        {
            if (texto[i] != ' ')
            {
                continue;
            }

            var esta = Math.Max(i, texto.Length - i - 1);
            if (esta < maior || (esta == maior && ",.;:!?".Contains(texto[i - 1], StringComparison.Ordinal)))
            {
                (melhor, maior) = (i, esta);
            }
        }

        return melhor < 0 ? [texto] : [texto[..melhor], texto[(melhor + 1)..]];
    }
}
