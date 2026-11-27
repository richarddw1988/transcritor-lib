namespace Transcritor.Dublagem;

/// <summary>Impressão da voz de uma fala: vetor ECAPA normalizado, tom mediano e onde a fala começa.</summary>
/// <param name="Vetor">Vetor de 192 números, normalizado (semelhança = produto escalar).</param>
/// <param name="F0">Tom mediano em Hz; nulo sem trecho vozeado.</param>
/// <param name="Inicio">Início da fala (segundos), para saber se dois grupos estão na mesma cena.</param>
internal sealed record Impressao(float[] Vetor, double? F0, double Inicio = 0);

/// <summary>Um personagem achado pelo agrupamento das falas.</summary>
/// <param name="Numero">0, 1, 2... em ordem da primeira fala.</param>
/// <param name="F0">Tom das falas dele (Hz, quartil de baixo: ver <see cref="Falantes.QuantilTom"/>); nulo sem tom medido.</param>
internal sealed record Falante(int Numero, double? F0)
{
    /// <summary>
    /// Atributos da voz no formato do OmniVoice, sem o sotaque ("female" ou "male"). Criança não é detectada: pelo tom
    /// não dá para separar de mulher (no Malcolm uma mulher passou de 400 Hz e ganhou voz de criança).
    /// </summary>
    internal string Atributos => F0 >= Falantes.TomFeminino ? "female" : "male";
}

/// <summary>
/// Agrupa as falas por quem fala, pela impressão da voz (ECAPA), sem saber quantos são. Medido no AMI (400 trechos de 4
/// reuniões, 11 falantes): com <see cref="Limite"/> 0,25 e grupos de menos de <see cref="FracaoMinima"/> das falas
/// juntados ao grupo grande mais parecido do mesmo gênero (ver <see cref="JuncaoPerto"/>), 11 grupos, 99,5% dos trechos no grupo da pessoa certa e 99,5%
/// dos trechos de cada pessoa no grupo principal dela; o gênero pelo tom mediano acertou as 11 pessoas.
/// </summary>
internal static class Falantes
{
    /// <summary>Semelhança média mínima para dois grupos serem a mesma pessoa.</summary>
    internal const double Limite = 0.25;

    /// <summary>Grupo com menos que esta fração das falas é juntado a um grupo grande (sobra da mesma pessoa).</summary>
    internal const double FracaoMinima = 0.05;

    /// <summary>
    /// Semelhança mínima para juntar uma sobra a um grupo grande que não está na mesma cena (nenhuma fala a menos de
    /// <see cref="JanelaCena"/>). No Malcolm a entrevistadora do início (3 falas, 0–28 s) ia para a filha (540 s) com
    /// semelhança 0,22; no AMI as sobras da mesma pessoa ficam entre 0,17 e 0,20, mas sempre na mesma reunião.
    /// </summary>
    internal const double JuncaoDistante = Limite;

    /// <summary>Semelhança mínima para juntar uma sobra a um grupo grande da mesma cena.</summary>
    internal const double JuncaoPerto = 0.15;

    /// <summary>Distância (segundos) até a fala mais próxima do grupo grande para a sobra contar como da mesma cena.</summary>
    internal const double JanelaCena = 60;

    /// <summary>Fala mais curta que isto (segundos) não entra no agrupamento; vai para o grupo mais parecido.</summary>
    internal const double DuracaoMinima = 1.0;

    /// <summary>Tom (quartil de baixo) a partir do qual a voz é feminina (Hz). No AMI: homens 102–115 Hz, mulheres 207–219 Hz.</summary>
    internal const double TomFeminino = 165;

    /// <summary>
    /// Quantil do tom das falas de um personagem usado no gênero. O medidor de tom erra para cima com riso, grito e
    /// música (o homem do 1º minuto do Malcolm foi de 80 a 277 Hz; mediana 202 Hz, voz feminina); o quartil de baixo
    /// (144 Hz) acertou, e no AMI acerta as 11 pessoas como a mediana.
    /// </summary>
    internal const double QuantilTom = 0.25;

    /// <summary>Número do falante de cada fala e os falantes, em ordem da primeira fala.</summary>
    /// <param name="impressoes">Impressão de cada fala, na ordem.</param>
    /// <param name="duracoes">Duração de cada fala (segundos).</param>
    internal static (int[] Rotulos, IReadOnlyList<Falante> Lista) Agrupar(IReadOnlyList<Impressao> impressoes, IReadOnlyList<double> duracoes)
    {
        var n = impressoes.Count;
        if (n == 0)
        {
            return ([], []);
        }

        var longas = Enumerable.Range(0, n).Where(i => duracoes[i] >= DuracaoMinima).ToList();
        if (longas.Count == 0)
        {
            longas = Enumerable.Range(0, n).ToList();
        }

        // Aglomerativo por média: junta enquanto a semelhança média entre dois grupos for >= Limite.
        var grupos = longas.Select(i => new List<int> { i }).ToList();
        while (grupos.Count > 1)
        {
            var (melhor, a, b) = (double.MinValue, -1, -1);
            for (var x = 0; x < grupos.Count; x++)
            {
                for (var y = x + 1; y < grupos.Count; y++)
                {
                    var s = Media(impressoes, grupos[x], grupos[y]);
                    if (s > melhor)
                    {
                        (melhor, a, b) = (s, x, y);
                    }
                }
            }

            if (melhor < Limite)
            {
                break;
            }

            grupos[a].AddRange(grupos[b]);
            grupos.RemoveAt(b);
        }

        // Sobras pequenas vão para o grupo grande mais parecido do mesmo gênero, se forem parecidas o bastante: na mesma
        // cena basta JuncaoPerto; longe dela, JuncaoDistante (senão é um personagem pequeno, que fica com voz própria).
        var minimo = Math.Max(2, (int)(FracaoMinima * longas.Count));
        var proprios = new HashSet<List<int>>();
        while (true)
        {
            var grandes = grupos.Where(g => g.Count >= minimo).ToList();
            var pequeno = grupos.Where(g => g.Count < minimo && !proprios.Contains(g)).OrderBy(g => g.Count).FirstOrDefault();
            if (pequeno is null || grandes.Count == 0)
            {
                break;
            }

            var feminino = Tom(impressoes, pequeno) >= TomFeminino;
            var candidatos = grandes.Where(g => Tom(impressoes, g) >= TomFeminino == feminino).ToList();
            var alvo = (candidatos.Count > 0 ? candidatos : grandes).MaxBy(g => Media(impressoes, g, pequeno))!;
            var semelhanca = Media(impressoes, alvo, pequeno);
            var perto = pequeno.Any(i => alvo.Any(j => Math.Abs(impressoes[i].Inicio - impressoes[j].Inicio) <= JanelaCena));
            if (semelhanca < (perto ? JuncaoPerto : JuncaoDistante))
            {
                proprios.Add(pequeno);
                continue;
            }

            alvo.AddRange(pequeno);
            grupos.Remove(pequeno);
        }

        var rotulos = Enumerable.Repeat(-1, n).ToArray();
        for (var g = 0; g < grupos.Count; g++)
        {
            foreach (var i in grupos[g])
            {
                rotulos[i] = g;
            }
        }

        // Falas curtas: grupo de centroide mais parecido.
        var centroides = grupos.Select(g => Centroide(impressoes, g)).ToList();
        for (var i = 0; i < n; i++)
        {
            if (rotulos[i] < 0)
            {
                var v = impressoes[i].Vetor;
                rotulos[i] = Enumerable.Range(0, centroides.Count).MaxBy(g => Produto(v, centroides[g]));
            }
        }

        // Numera em ordem da primeira fala.
        var ordem = new Dictionary<int, int>();
        foreach (var r in rotulos)
        {
            ordem.TryAdd(r, ordem.Count);
        }

        var finais = rotulos.Select(r => ordem[r]).ToArray();
        var lista = ordem.OrderBy(o => o.Value)
            .Select(o => new Falante(o.Value, Tom(impressoes, Enumerable.Range(0, n).Where(i => finais[i] == o.Value).ToList())))
            .ToList();
        return (finais, lista);
    }

    private static double Media(IReadOnlyList<Impressao> impressoes, List<int> a, List<int> b)
    {
        double soma = 0;
        foreach (var i in a)
        {
            foreach (var j in b)
            {
                soma += Produto(impressoes[i].Vetor, impressoes[j].Vetor);
            }
        }

        return soma / (a.Count * b.Count);
    }

    private static double? Tom(IReadOnlyList<Impressao> impressoes, IReadOnlyList<int> membros)
    {
        var tons = membros.Select(i => impressoes[i].F0).OfType<double>().Order().ToList();
        if (tons.Count == 0)
        {
            return null;
        }

        // Quantil com interpolação linear (como o numpy).
        var pos = QuantilTom * (tons.Count - 1);
        var baixo = (int)Math.Floor(pos);
        var alto = Math.Min(tons.Count - 1, baixo + 1);
        return tons[baixo] + ((tons[alto] - tons[baixo]) * (pos - baixo));
    }

    private static float[] Centroide(IReadOnlyList<Impressao> impressoes, List<int> membros)
    {
        var c = new float[impressoes[membros[0]].Vetor.Length];
        foreach (var i in membros)
        {
            for (var k = 0; k < c.Length; k++)
            {
                c[k] += impressoes[i].Vetor[k] / membros.Count;
            }
        }

        return c;
    }

    private static double Produto(float[] a, float[] b)
    {
        double s = 0;
        for (var k = 0; k < Math.Min(a.Length, b.Length); k++)
        {
            s += a[k] * b[k];
        }

        return s;
    }
}
