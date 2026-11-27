namespace Transcritor.Dublagem;

/// <summary>Impressão da voz de uma fala: vetor ECAPA normalizado, tom mediano e onde a fala começa.</summary>
/// <param name="Vetor">Vetor de 192 números, normalizado (semelhança = produto escalar).</param>
/// <param name="F0">Tom mediano em Hz; nulo sem trecho vozeado.</param>
/// <param name="Inicio">Início da fala (segundos), para saber se dois grupos estão na mesma cena.</param>
/// <param name="Genero">Chances de mulher, homem e criança pelo modelo de idade e gênero; nulo sem o modelo.</param>
internal sealed record Impressao(float[] Vetor, double? F0, double Inicio = 0, Core.Contratos.GeneroVoz? Genero = null);

/// <summary>Um personagem achado pelo agrupamento das falas.</summary>
/// <param name="Numero">0, 1, 2... em ordem da primeira fala.</param>
/// <param name="F0">Tom das falas dele (Hz, quartil de baixo: ver <see cref="Falantes.QuantilTom"/>); nulo sem tom medido.</param>
/// <param name="Genero">Média das chances de mulher, homem e criança das falas dele; nula sem o modelo de idade e gênero.</param>
internal sealed record Falante(int Numero, double? F0, Core.Contratos.GeneroVoz? Genero = null)
{
    /// <summary>
    /// Atributos da voz no formato do OmniVoice, sem o sotaque: "female" ou "male", e ", child" quando criança é o mais
    /// provável. Pelo modelo de idade e gênero quando há; senão pelo tom, que não separa criança de mulher nem homem
    /// gritando de mulher (o Hal gritando "What are you looking at?" a 300 Hz ganhava voz de mulher).
    /// </summary>
    internal string Atributos => Genero is { } g
        ? (g.Mulher >= g.Homem ? "female" : "male") + (g.Crianca > Math.Max(g.Mulher, g.Homem) ? ", child" : string.Empty)
        : F0 >= Falantes.TomFeminino ? "female" : "male";

    /// <summary>A voz do personagem é feminina (pelo modelo ou pelo tom).</summary>
    internal bool Feminino => Atributos.StartsWith("female", StringComparison.Ordinal);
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

    /// <summary>
    /// Tom abaixo disto (Hz) é erro do medidor, não voz (o piso dele é 60 Hz): "Okay, let's tidy up.", baixinha, saiu a
    /// 62 Hz, e a personagem dela ganhou voz de homem.
    /// </summary>
    internal const double TomMinimo = 75;

    /// <summary>Fala com tom a partir disto (Hz) conta como voz alta ao procurar grupo que mistura homem e mulher.</summary>
    internal const double TomAlto = 200;

    /// <summary>Fala com tom até isto (Hz) conta como voz baixa ao procurar grupo que mistura homem e mulher.</summary>
    internal const double TomBaixo = 155;

    /// <summary>
    /// Semelhança média abaixo da qual as falas de voz alta e as de voz baixa de um grupo são de pessoas diferentes. No
    /// Malcolm S01E01 (10 min), nos grupos que misturavam homem e mulher (um com 65 falas: "Is this showing off?!" a
    /// 433 Hz com voz de homem), a semelhança entre os dois lados ficou de 0,14 a 0,27; dentro de cada lado, de 0,36 a 0,54.
    /// </summary>
    internal const double SeparacaoGenero = 0.28;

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

        // Grupo que juntou homem e mulher vira dois antes das sobras: a parte separada pequena vai, como sobra, para o
        // personagem mais parecido do mesmo gênero.
        SepararGeneros(impressoes, grupos, duracoes);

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

            var feminino = Feminino(impressoes, pequeno, duracoes);
            var candidatos = grandes.Where(g => Feminino(impressoes, g, duracoes) == feminino).ToList();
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

        double? TomDe(IReadOnlyList<int> membros) => Tom(impressoes, membros, duracoes);
        Core.Contratos.GeneroVoz? GeneroDe(IReadOnlyList<int> membros) => Genero(impressoes, membros, duracoes);

        var rotulos = Enumerable.Repeat(-1, n).ToArray();
        for (var g = 0; g < grupos.Count; g++)
        {
            foreach (var i in grupos[g])
            {
                rotulos[i] = g;
            }
        }

        // Falas curtas: grupo de centroide mais parecido, do mesmo gênero quando o modelo de idade e gênero está claro:
        // homem com ChanceClara ou mais, ou homem com 1 - ChanceClara ou menos (mulher ou criança). Em trechos de 0,5 s do
        // AMI: 218 de 219 e 162 de 167. Pela impressão de voz só, o Hal gritando "What are you looking at?" (0,95 s, homem
        // 0,98) ia para um grupo de mulheres, e o menino gritando "Whee!" (homem 0,15), para o grupo do Hal.
        var centroides = grupos.Select(g => Centroide(impressoes, g)).ToList();
        var femininos = grupos.Select(g => Feminino(impressoes, g, duracoes)).ToList();
        for (var i = 0; i < n; i++)
        {
            if (rotulos[i] < 0)
            {
                var v = impressoes[i].Vetor;
                var todos = Enumerable.Range(0, centroides.Count).ToList();
                var mesmos = impressoes[i].Genero is { } genero && (genero.Homem >= ChanceClara || genero.Homem <= 1 - ChanceClara)
                    ? todos.Where(g => femininos[g] == genero.Homem < ChanceClara).ToList()
                    : todos;
                rotulos[i] = (mesmos.Count > 0 ? mesmos : todos).MaxBy(g => Produto(v, centroides[g]));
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
            .Select(o =>
            {
                var membros = Enumerable.Range(0, n).Where(i => finais[i] == o.Value).ToList();
                return new Falante(o.Value, TomDe(membros), GeneroDe(membros));
            })
            .ToList();
        return (finais, lista);
    }

    /// <summary>
    /// Grupo que juntou homem e mulher vira dois. Com o modelo de idade e gênero: falas de 1 s ou mais com chance de
    /// mulher de <see cref="ChanceClara"/> ou mais de um lado e de homem do outro (o modelo acerta o gênero bem mais que a
    /// impressão de voz: no Malcolm, o Hal gritando "What are you looking at?", homem 0,98, ficava num grupo de mulheres
    /// porque voz gritada se parece). Sem o modelo: falas de voz alta (<see cref="TomAlto"/>) e de voz baixa
    /// (<see cref="TomBaixo"/>) cujas vozes não se parecem (<see cref="SeparacaoGenero"/>); a mesma pessoa gritando (tom
    /// alto, voz parecida) fica junta. As falas que não estão claras vão para o lado de voz mais parecida.
    /// </summary>
    private static void SepararGeneros(IReadOnlyList<Impressao> impressoes, List<List<int>> grupos, IReadOnlyList<double> duracoes)
    {
        foreach (var grupo in grupos.ToList())
        {
            var comModelo = grupo.Any(i => impressoes[i].Genero is not null);
            var altas = comModelo
                ? grupo.Where(i => duracoes[i] >= DuracaoMinima && impressoes[i].Genero is { Mulher: >= ChanceClara }).ToList()
                : grupo.Where(i => impressoes[i].F0 >= TomAlto).ToList();
            var baixas = comModelo
                ? grupo.Where(i => duracoes[i] >= DuracaoMinima && impressoes[i].Genero is { Homem: >= ChanceClara }).ToList()
                : grupo.Where(i => impressoes[i].F0 is { } f && f is >= TomMinimo and <= TomBaixo).ToList();
            if (altas.Count == 0 || baixas.Count == 0 || (!comModelo && Media(impressoes, altas, baixas) >= SeparacaoGenero))
            {
                continue;
            }

            var centroAlto = Centroide(impressoes, altas);
            var centroBaixo = Centroide(impressoes, baixas);
            var novo = grupo.Where(i => altas.Contains(i)
                || (!baixas.Contains(i) && Produto(impressoes[i].Vetor, centroAlto) > Produto(impressoes[i].Vetor, centroBaixo))).ToList();
            grupo.RemoveAll(novo.Contains);
            grupos.Add(novo);
        }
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

    /// <summary>Chance a partir da qual o modelo de idade e gênero conta como claro para uma fala.</summary>
    internal const double ChanceClara = 0.8;

    /// <summary>
    /// Média das chances de mulher, homem e criança das falas de <see cref="DuracaoMinima"/> ou mais (as curtas só sem
    /// nenhuma longa); nula sem o modelo. No AMI (400 trechos, 11 pessoas) o modelo acertou o gênero de todos os trechos
    /// (o tom, 96,5%); no Malcolm, o Hal gritando a 300 Hz saiu homem (0,98).
    /// </summary>
    private static Core.Contratos.GeneroVoz? Genero(IReadOnlyList<Impressao> impressoes, IReadOnlyList<int> membros, IReadOnlyList<double> duracoes)
    {
        var comGenero = membros.Where(i => impressoes[i].Genero is not null).ToList();
        var longos = comGenero.Where(i => duracoes[i] >= DuracaoMinima).ToList();
        var usados = longos.Count > 0 ? longos : comGenero;
        if (usados.Count == 0)
        {
            return null;
        }

        return new Core.Contratos.GeneroVoz(
            usados.Average(i => impressoes[i].Genero!.Mulher), usados.Average(i => impressoes[i].Genero!.Homem),
            usados.Average(i => impressoes[i].Genero!.Crianca));
    }

    /// <summary>O grupo tem voz feminina: pelo modelo de idade e gênero quando há, senão pelo tom.</summary>
    private static bool Feminino(IReadOnlyList<Impressao> impressoes, IReadOnlyList<int> membros, IReadOnlyList<double> duracoes) =>
        new Falante(0, Tom(impressoes, membros, duracoes), Genero(impressoes, membros, duracoes)).Feminino;

    /// <summary>
    /// Tom do grupo: o quantil <see cref="QuantilTom"/> do tom das falas de <see cref="DuracaoMinima"/> ou mais (as curtas
    /// só sem nenhuma longa), sem os abaixo de <see cref="TomMinimo"/>. O medidor erra uma oitava para baixo em fala
    /// curta: no Malcolm, uma mulher com duas frases a 214 e 229 Hz e um "The middle?" de 0,5 s a 93 Hz ficou com quartil
    /// de 153 Hz e voz de homem.
    /// </summary>
    private static double? Tom(IReadOnlyList<Impressao> impressoes, IReadOnlyList<int> membros, IReadOnlyList<double> duracoes)
    {
        var validos = membros.Where(i => impressoes[i].F0 >= TomMinimo).ToList();
        var longos = validos.Where(i => duracoes[i] >= DuracaoMinima).ToList();
        var tons = (longos.Count > 0 ? longos : validos).Select(i => impressoes[i].F0!.Value).Order().ToList();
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
