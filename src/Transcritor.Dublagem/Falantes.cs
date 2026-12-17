using System.Text.RegularExpressions;
using Transcritor.Core.Contratos;
using Transcritor.Core.Erros;
using Transcritor.Core.Legendas;

namespace Transcritor.Dublagem;

/// <summary>Impressão da voz de uma fala: vetor ECAPA normalizado, tom mediano e onde a fala começa.</summary>
/// <param name="Vetor">Vetor de 192 números, normalizado (semelhança = produto escalar).</param>
/// <param name="F0">Tom mediano em Hz; nulo sem trecho vozeado.</param>
/// <param name="Inicio">Início da fala (segundos), para saber se dois grupos estão na mesma cena.</param>
/// <param name="Genero">Chances de mulher, homem e criança pelo modelo de idade e gênero; nulo sem o modelo.</param>
/// <param name="Idade">Idade estimada pelo mesmo modelo (anos); nula sem ele.</param>
internal sealed record Impressao(float[] Vetor, double? F0, double Inicio = 0, Core.Contratos.GeneroVoz? Genero = null, double? Idade = null);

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

    /// <summary>Trecho da voz original dele (WAV 16 kHz mono, a fala mais longa de 3 a 10 s), referência da conversão de timbre; nulo sem fala assim.</summary>
    internal byte[]? VozAtor { get; init; }

    /// <summary>Impressão média (ECAPA, normalizada) da voz original dele: o timbre do ator; nula sem falas.</summary>
    internal float[]? Vetor { get; init; }

    /// <summary>Idade mediana estimada nas falas dele (anos; as de 1 s ou mais, se houver); nula sem o modelo.</summary>
    internal double? Idade { get; init; }

    /// <summary>
    /// Faixa de idade no formato do OmniVoice ("teenager", "young adult", "middle-aged", "elderly") pela
    /// <see cref="Idade"/>; nula sem idade ou quando a voz já é de criança. No Malcolm (v22, 2026-11-29) a voz criada só
    /// com o gênero saiu jovem para o Hal (ator estimado em 62 anos, voz dublada em 40, 5 a 9 semitons acima) e velha
    /// para a estagiária (24 anos, dublada em 60): o usuário ouviu "não é a mesma voz do personagem".
    /// </summary>
    internal string? FaixaIdade => Idade is not { } i || Atributos.EndsWith(", child", StringComparison.Ordinal)
        ? null
        : i < Falantes.IdadeJovem ? "teenager" : i < Falantes.IdadeMeia ? "young adult" : i < Falantes.IdadeIdosa ? "middle-aged" : "elderly";

    /// <summary>A voz do personagem é feminina (pelo modelo ou pelo tom).</summary>
    internal bool Feminino => Atributos.StartsWith("female", StringComparison.Ordinal);

    /// <summary>Tom mediano das falas dele na voz original (Hz; as de 1 s ou mais, se houver); nulo sem tom medido.</summary>
    internal double? TomMediano { get; init; }
}

/// <summary>
/// Agrupa as falas por quem fala, pela impressão da voz (ECAPA), sem saber quantos são. Medido no AMI (400 trechos de 4
/// reuniões, 11 falantes): com <see cref="Limite"/> 0,25 e grupos de menos de <see cref="FracaoMinima"/> das falas
/// juntados ao grupo grande mais parecido do mesmo gênero (ver <see cref="JuncaoPerto"/>), 11 grupos, 99,5% dos trechos no grupo da pessoa certa e 99,5%
/// dos trechos de cada pessoa no grupo principal dela; o gênero pelo tom mediano acertou as 11 pessoas.
/// </summary>
internal static class Falantes
{
    /// <summary>Idade (anos) a partir da qual a voz é "young adult" (abaixo, "teenager").</summary>
    internal const double IdadeJovem = 20;

    /// <summary>Idade (anos) a partir da qual a voz é "middle-aged".</summary>
    internal const double IdadeMeia = 35;

    /// <summary>Idade (anos) a partir da qual a voz é "elderly".</summary>
    internal const double IdadeIdosa = 55;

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

    /// <summary>
    /// O mesmo limite para o grupo de só duas falas, uma de cada gênero: não há maioria que diga qual leitura errou, e a
    /// semelhança de um par só é ruidosa. No Derry (10 min), "Those yellow eyes." (homem sussurrando, 6:55) ficou com "You gotta
    /// be kidding me." (mulher, 0:18) por 0,30 e ganhou voz de mulher. Não vale para os grupos maiores: com 0,33 em todos, o
    /// velho do Derry perdia falas para um grupo de mulher por uma leitura errada (2026-12-16).
    /// </summary>
    internal const double SeparacaoGeneroPar = 0.33;

    /// <summary>Número do falante de cada fala e os falantes, em ordem da primeira fala.</summary>
    /// <param name="impressoes">Impressão de cada fala, na ordem.</param>
    /// <param name="duracoes">Duração de cada fala (segundos).</param>
    /// <param name="mesmaPessoa">
    /// Para cada fala curta, a fala longa da mesma pessoa pela legenda (<see cref="MesmaPessoaPelaLegenda"/>), ou -1; nulo
    /// sem legenda.
    /// </param>
    /// <param name="juntar">
    /// Falas do mesmo personagem apontadas por quem ouviu (<see cref="Ligacoes"/>): as candidatas ao momento apontado,
    /// a mais perto primeiro, e a fala do personagem que fica. Vale a 1ª candidata de outro personagem, que passa a ser o
    /// da fala que fica; nulo = nenhum.
    /// </param>
    /// <param name="trocas">Índices das falas ditas por outra pessoa que não a da anterior, pela legenda (<see cref="SepararPelaTroca"/>).</param>
    /// <param name="juntas">Índices das falas ditas pela mesma pessoa que a anterior, pela legenda (<see cref="JuntarPelaLegenda"/>).</param>
    internal static (int[] Rotulos, IReadOnlyList<Falante> Lista) Agrupar(
        IReadOnlyList<Impressao> impressoes, IReadOnlyList<double> duracoes, IReadOnlyList<int>? mesmaPessoa = null,
        IReadOnlyList<(IReadOnlyList<int> Falas, int Com)>? juntar = null, IReadOnlyList<int>? trocas = null,
        IReadOnlyList<int>? juntas = null)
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

        JuntarPequenos(impressoes, grupos, proprios, duracoes);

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

        // Falas curtas: grupo de centroide mais parecido; quando o modelo de idade e gênero está claro (homem com
        // ChanceClara ou mais, ou com 1 - ChanceClara ou menos) e a impressão de voz está em dúvida (o grupo do mesmo
        // gênero fica a menos de MargemGenero do mais parecido), o do mesmo gênero. Em trechos de 0,5 s do AMI o modelo
        // acertou 218 de 219 e 162 de 167; pela impressão só, o Hal gritando "What are you looking at?" (0,95 s, homem 0,98,
        // semelhança 0,12 com um grupo de mulheres e 0,13 com o dele) ia para as mulheres. Mas no Malcolm o modelo dá
        // mulher a ele ("You wanna know how I did it?", 0,87; semelhança 0,30 com o grupo dele e 0,12 com o de mulher).
        var centroides = grupos.Select(g => Centroide(impressoes, g)).ToList();
        var femininos = grupos.Select(g => Feminino(impressoes, g, duracoes)).ToList();
        var ligadas = Enumerable.Range(0, n).Where(i => rotulos[i] < 0 && mesmaPessoa is { } m && m[i] >= 0 && m[i] != i).ToList();
        // Entre falas curtas da mesma legenda, decide a de voz mais clara, não a mais longa: "In training. I'm curious." (Derry,
        // 9:23) é da curandeira (0,43 com outra fala dela em "I'm curious."), e "In training.", 0,01 s mais longa e parecida
        // com ninguém (0,14), levava as duas para quem perguntou. Pares com fala curta: Derry 0,79 → 0,81, Malcolm 0,91 → 0,91.
        for (var i = 0; i < n; i++)
        {
            if (rotulos[i] < 0 && !ligadas.Contains(i))
            {
                rotulos[i] = DaVoz(ligadas.Where(j => mesmaPessoa![j] == i).Append(i).MaxBy(j => centroides.Max(c => Produto(impressoes[j].Vetor, c))));
            }
        }

        int DaVoz(int i)
        {
            var v = impressoes[i].Vetor;
            var todos = Enumerable.Range(0, centroides.Count).ToList();
            var perto = todos.MaxBy(g => Produto(v, centroides[g]));
            var mesmos = impressoes[i].Genero is { } genero && (genero.Homem >= ChanceClara || genero.Homem <= 1 - ChanceClara)
                ? todos.Where(g => femininos[g] == genero.Homem < ChanceClara).ToList()
                : [];
            var mesmo = mesmos.Count > 0 ? mesmos.MaxBy(g => Produto(v, centroides[g])) : perto;
            var semelhanca = Produto(v, centroides[perto]);
            var margem = semelhanca < SemelhancaFraca && impressoes[i].Genero is { Homem: <= GeneroCerto or >= 1 - GeneroCerto } ? MargemGeneroCerto : MargemGenero;
            return Produto(v, centroides[mesmo]) >= semelhanca - margem ? mesmo : perto;
        }

        // As ligadas pela legenda herdam o personagem da fala delas (que pode ser curta e só agora ter personagem).
        for (var volta = 0; volta < ligadas.Count && ligadas.Any(i => rotulos[i] < 0); volta++)
        {
            foreach (var i in ligadas.Where(i => rotulos[i] < 0 && rotulos[mesmaPessoa![i]] >= 0))
            {
                rotulos[i] = rotulos[mesmaPessoa![i]];
            }
        }

        // Ligação em ciclo (não deveria acontecer): a fala fica no grupo mais parecido.
        foreach (var i in ligadas.Where(i => rotulos[i] < 0))
        {
            rotulos[i] = Enumerable.Range(0, centroides.Count).MaxBy(g => Produto(impressoes[i].Vetor, centroides[g]));
        }

        JuntarSoCurtas(impressoes, rotulos, duracoes);
        TrazerParaPresentes(impressoes, rotulos, duracoes);
        SepararPelaTroca(impressoes, rotulos, duracoes, trocas ?? []);
        JuntarPelaLegenda(impressoes, rotulos, duracoes, juntas ?? []);

        // Quem ouviu manda: a mesma pessoa gritando ou sussurrando não se junta pela impressão de voz. O momento apontado
        // pode cair no fim da fala vizinha do próprio personagem (na v24, 7:22 caiu em "Yeah, your sex takes me to
        // paradise", do Hal, e "GET YOUR STICK", de 7:22,6, ficou de fora): vale a fala mais perto de outro personagem.
        foreach (var (falas, com) in juntar ?? [])
        {
            var para = rotulos[com];
            if (falas.Where(f => rotulos[f] != para).Select(f => (int?)f).FirstOrDefault() is not { } fala)
            {
                continue;
            }

            var de = rotulos[fala];
            for (var i = 0; i < n; i++)
            {
                if (rotulos[i] == de)
                {
                    rotulos[i] = para;
                }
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
                return new Falante(o.Value, TomDe(membros), GeneroDe(membros)) {
                    TomMediano = Mediano(impressoes, membros, duracoes), Idade = IdadeMediana(impressoes, membros, duracoes),
                    Vetor = Normalizado(Centroide(impressoes, [.. membros])),
                };
            })
            .ToList();
        return (finais, lista);
    }

    /// <summary>Fala mais curta que isto (segundos) pode ir para quem está na cena (<see cref="TrazerParaPresentes"/>).</summary>
    internal const double CurtaAusente = 0.35;

    /// <summary>Fala a partir disto (segundos) mostra que o personagem está na cena.</summary>
    internal const double LongaPresente = 0.8;

    /// <summary>A fala parecida com o personagem dela a partir disto fica com ele, mesmo longe das outras dele.</summary>
    internal const double SemelhancaAusente = 0.45;

    /// <summary>Distância (segundos) até uma fala longa do personagem para ele contar como presente na cena.</summary>
    internal const double JanelaPresente = 60;

    /// <summary>
    /// Fala curta de um personagem que não tem fala longa por perto, e pouco parecida com ele, vai para o mais parecido do
    /// mesmo gênero que tem. No Superman, "How?", "And?", "So..." e "No?" da Lois saíam com a voz de uma mulher que só aparece
    /// minutos depois, e quatro falas curtas de homem, com a do robô. A voz média é pesada pela duração: sem o peso, as próprias
    /// curtas puxavam a média do personagem errado para perto delas (0,43 a 0,58 no lugar de 0,27 a 0,40) e nada mudava. Com
    /// falas de até 0,8 s, o Derry trocava "We have to go." de mulher (ouvido pela IA em 2026-12-17); só com o gênero claro
    /// contra o do personagem o limite continua 0,8 s ("Super shit?", do Superman, saía com voz de mulher).
    /// </summary>
    internal static void TrazerParaPresentes(IReadOnlyList<Impressao> impressoes, int[] rotulos, IReadOnlyList<double> duracoes)
    {
        var grupos = Enumerable.Range(0, rotulos.Length).GroupBy(i => rotulos[i]).ToDictionary(g => g.Key, g => g.ToList());
        var vozes = grupos.ToDictionary(g => g.Key, g => Normalizado(VozPesada(impressoes, g.Value, duracoes)));
        var femininos = grupos.ToDictionary(g => g.Key, g => Feminino(impressoes, g.Value, duracoes));
        var antes = rotulos.ToArray();
        for (var i = 0; i < antes.Length; i++)
        {
            var feminino = impressoes[i].Genero is { Homem: >= ChanceClara or <= 1 - ChanceClara } g ? g.Homem < ChanceClara : femininos[antes[i]];
            var limite = feminino == femininos[antes[i]] ? CurtaAusente : LongaPresente;
            if (duracoes[i] >= limite || Produto(impressoes[i].Vetor, vozes[antes[i]]) >= SemelhancaAusente)
            {
                continue;
            }

            var presentes = Enumerable.Range(0, antes.Length)
                .Where(j => j != i && duracoes[j] >= LongaPresente && Math.Abs(impressoes[j].Inicio - impressoes[i].Inicio) < JanelaPresente)
                .Select(j => antes[j]).ToHashSet();
            var candidatos = presentes.Where(p => femininos[p] == feminino).ToList();
            if (!presentes.Contains(antes[i]) && candidatos.Count > 0)
            {
                rotulos[i] = candidatos.MaxBy(p => Produto(impressoes[i].Vetor, vozes[p]));
            }
        }
    }

    /// <summary>Distância (segundos) até a fala de outro personagem para ele ser o interlocutor (<see cref="SepararPelaTroca"/>).</summary>
    internal const double JanelaInterlocutor = 15;

    /// <summary>
    /// Fala que a legenda marca com travessão como de outra pessoa que não a da anterior, e as duas saíram com a mesma voz: a
    /// mais curta, se for menor que <see cref="DuracaoMinima"/>, vai para o outro personagem que fala mais perto. No Superman, "I do."
    /// ("Eu sei?") da Lois saía com a voz dele e "No, no." dele, com a dela; nas outras 12 trocas do Superman e nas 6 do Derry as
    /// vozes já eram diferentes.
    /// </summary>
    internal static void SepararPelaTroca(
        IReadOnlyList<Impressao> impressoes, int[] rotulos, IReadOnlyList<double> duracoes, IReadOnlyList<int> trocas)
    {
        foreach (var i in trocas.Where(i => i > 0 && rotulos[i] == rotulos[i - 1]))
        {
            var curta = duracoes[i] <= duracoes[i - 1] ? i : i - 1;
            var outro = Enumerable.Range(0, rotulos.Length)
                .Where(j => rotulos[j] != rotulos[curta] && Math.Abs(impressoes[j].Inicio - impressoes[curta].Inicio) <= JanelaInterlocutor)
                .OrderBy(j => Math.Abs(impressoes[j].Inicio - impressoes[curta].Inicio)).Select(j => (int?)rotulos[j]).FirstOrDefault();
            if (duracoes[curta] < DuracaoMinima && outro is { } novo)
            {
                rotulos[curta] = novo;
            }
        }
    }

    /// <summary>
    /// Fala que está na mesma legenda da anterior, sem travessão, e saiu com outra voz: das duas, a menos parecida com o próprio
    /// personagem vai para o da outra, se for menor que <see cref="DuracaoMinima"/> e o gênero dela não disser o contrário. No
    /// Superman, "Supermerda?" saía com a voz do robô e "Qual é!", logo depois, com a dele; no Derry, "Kino," e "nossa aldeia precisa
    /// de carne.", com duas vozes.
    /// </summary>
    internal static void JuntarPelaLegenda(
        IReadOnlyList<Impressao> impressoes, int[] rotulos, IReadOnlyList<double> duracoes, IReadOnlyList<int> juntas)
    {
        foreach (var i in juntas.Where(i => i > 0 && rotulos[i] != rotulos[i - 1]))
        {
            var grupos = Enumerable.Range(0, rotulos.Length).GroupBy(k => rotulos[k]).ToDictionary(g => g.Key, g => g.ToList());
            double Parecida(int k) => Produto(impressoes[k].Vetor, Normalizado(VozPesada(impressoes, grupos[rotulos[k]], duracoes)));
            var (sai, fica) = Parecida(i) <= Parecida(i - 1) ? (i, i - 1) : (i - 1, i);
            var contra = impressoes[sai].Genero is { Homem: >= ChanceClara or <= 1 - ChanceClara } g
                && g.Homem < ChanceClara != Feminino(impressoes, grupos[rotulos[fica]], duracoes);
            if (duracoes[sai] < DuracaoMinima && !contra)
            {
                rotulos[sai] = rotulos[fica];
            }
        }
    }

    /// <summary>Personagem só de falas mais curtas que isto (segundos) pode ser pedaço de outro (<see cref="JuntarSoCurtas"/>).</summary>
    internal const double SoCurtas = 1.6;

    /// <summary>Semelhança das vozes médias a partir da qual o personagem só de falas curtas se junta ao outro.</summary>
    internal const double JuncaoSoCurtas = 0.35;

    /// <summary>Quanto o mais parecido precisa passar do segundo, para não escolher entre dois quase iguais.</summary>
    internal const double FolgaSoCurtas = 0.1;

    /// <summary>
    /// Personagem com poucas falas, todas curtas, vai para o do mesmo gênero de voz média parecida, se nenhum outro chega
    /// perto. No Superman, "Okay.", "What did you mean by that?" e mais quatro da Lois formavam outra mulher (0,40 com a Lois, 0,21
    /// com a seguinte). No Derry e no Malcolm não junta ninguém: o mais perto disso, no Derry, empata entre duas mulheres
    /// (0,35 e 0,34).
    /// </summary>
    private static void JuntarSoCurtas(IReadOnlyList<Impressao> impressoes, int[] rotulos, IReadOnlyList<double> duracoes)
    {
        var grupos = Enumerable.Range(0, rotulos.Length).GroupBy(i => rotulos[i]).ToDictionary(g => g.Key, g => g.ToList());
        var vozes = grupos.ToDictionary(g => g.Key, g => Normalizado(Centroide(impressoes, g.Value)));
        var pequenos = grupos.Where(g => g.Value.Count <= FracaoMinima * rotulos.Length && g.Value.All(i => duracoes[i] < SoCurtas)).Select(g => g.Key).ToList();
        foreach (var p in pequenos)
        {
            var feminino = Feminino(impressoes, grupos[p], duracoes);
            var outros = grupos.Keys.Where(g => !pequenos.Contains(g) && Feminino(impressoes, grupos[g], duracoes) == feminino)
                .Select(g => (Grupo: g, Semelhanca: Produto(vozes[p], vozes[g]))).OrderByDescending(x => x.Semelhanca).ToList();
            if (outros.Count > 0 && outros[0].Semelhanca >= JuncaoSoCurtas
                && (outros.Count == 1 || outros[0].Semelhanca - outros[1].Semelhanca >= FolgaSoCurtas))
            {
                foreach (var i in grupos[p])
                {
                    rotulos[i] = outros[0].Grupo;
                }
            }
        }
    }

    /// <summary>Distância máxima (segundos) de um momento apontado por quem ouviu até a fala dele.</summary>
    internal const double ToleranciaMomento = 2;

    /// <summary>
    /// Falas de cada <see cref="MesmoPersonagem"/>: as candidatas ao momento <see cref="MesmoPersonagem.Fala"/> (a até
    /// <see cref="ToleranciaMomento"/> s, a que o contém ou a mais perto primeiro) e a fala do momento
    /// <see cref="MesmoPersonagem.Com"/> (a mais perto).
    /// </summary>
    /// <param name="trechos">Início e fim de cada fala (segundos), na ordem do agrupamento.</param>
    /// <param name="pedidos">Falas do mesmo personagem.</param>
    /// <exception cref="TranscritorException">Momento sem fala perto.</exception>
    internal static IReadOnlyList<(IReadOnlyList<int> Falas, int Com)> Ligacoes(
        IReadOnlyList<(double Inicio, double Fim)> trechos, IReadOnlyList<MesmoPersonagem>? pedidos)
    {
        List<int> Candidatas(double momento)
        {
            double Distancia(int k) =>
                momento < trechos[k].Inicio ? trechos[k].Inicio - momento : momento > trechos[k].Fim ? momento - trechos[k].Fim : 0;
            var perto = Enumerable.Range(0, trechos.Count).Where(k => Distancia(k) <= ToleranciaMomento)
                .OrderBy(Distancia).ThenBy(k => Math.Abs(trechos[k].Inicio - momento)).ToList();
            return perto.Count > 0
                ? perto
                : throw new TranscritorException(
                    $"Nenhuma fala perto de {TimeSpan.FromSeconds(momento):m\\:ss} para juntar personagens (até {ToleranciaMomento} s).");
        }

        return [.. (pedidos ?? []).Select(p => ((IReadOnlyList<int>)Candidatas(p.Fala), Candidatas(p.Com)[0]))];
    }

    /// <summary>
    /// Grupo que juntou homem e mulher vira dois: falas de um gênero de um lado e do outro cujas vozes não se parecem
    /// (<see cref="SeparacaoGenero"/>). O gênero de cada fala de 1 s ou mais é o do modelo de idade e gênero quando ele dá
    /// <see cref="ChanceClara"/> ou mais; sem o modelo, voz alta (<see cref="TomAlto"/>) ou baixa (<see cref="TomBaixo"/>).
    /// A voz também precisa diferir porque o modelo erra a mesma pessoa: no Malcolm S01E01 (10 min) ele deu mulher (0,85 a
    /// 0,99) a 7 falas do Malcolm (o monólogo para a câmera, a 120–184 Hz, e os gritos "Is this showing off?!") e homem
    /// (0,88) à Lois em "Guys, the moment was magical."; separado só pelo modelo, o Malcolm trocava de voz no meio do
    /// monólogo. A semelhança entre os dois lados foi de 0,36 e 0,37, com 0,46 a 0,50 dentro de cada lado; nos grupos de
    /// pessoas diferentes, de 0,14 a 0,27. O que se perde: "Well, it was just a little weird..." (Lois, mulher 0,88,
    /// semelhança 0,38 com o grupo do Hal) fica com a voz dele. As falas que não estão claras vão para o lado de voz mais
    /// parecida.
    /// </summary>
    /// <summary>
    /// Personagens pequenos (sobras que não se juntaram a nenhum grande) do mesmo gênero e da mesma cena
    /// (<see cref="JanelaCena"/>) viram um só quando as vozes se parecem (<see cref="JuncaoPerto"/>), os mais parecidos
    /// primeiro. Personagem de poucas falas longas não chega a grupo grande, e a regra das sobras só junta a um grande:
    /// no Malcolm S01E01 (10 min), a Kelly tem 4 falas longas e o grito "All right, all right, all right." (semelhança
    /// 0,21 com elas; 0,06 com a Lois) ficava com voz própria entre "Toalha!" e "Crise evitada.". No episódio, foi a
    /// única junção.
    /// </summary>
    private static void JuntarPequenos(IReadOnlyList<Impressao> impressoes, List<List<int>> grupos, HashSet<List<int>> pequenos, IReadOnlyList<double> duracoes)
    {
        while (true)
        {
            var lista = grupos.Where(pequenos.Contains).ToList();
            var pares = from a in lista
                        from b in lista
                        where grupos.IndexOf(a) < grupos.IndexOf(b)
                            && Feminino(impressoes, a, duracoes) == Feminino(impressoes, b, duracoes)
                            && a.Any(i => b.Any(j => Math.Abs(impressoes[i].Inicio - impressoes[j].Inicio) <= JanelaCena))
                        select (A: a, B: b, S: Media(impressoes, a, b));
            var melhor = pares.Where(p => p.S >= JuncaoPerto).OrderByDescending(p => p.S).FirstOrDefault();
            if (melhor.A is null)
            {
                return;
            }

            melhor.A.AddRange(melhor.B);
            grupos.Remove(melhor.B);
        }
    }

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
            if (altas.Count == 0 || baixas.Count == 0 || Media(impressoes, altas, baixas) >= (grupo.Count == 2 ? SeparacaoGeneroPar : SeparacaoGenero))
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

    /// <summary>
    /// Fração mínima das palavras da legenda que a fala longa precisa ter: palavras soltas em comum não bastam. No Malcolm,
    /// "Well, it was just a little weird two weeks before the anniversary" (perto no tempo) tinha "it", "was", "before" e
    /// "the" das legendas vizinhas da Lois ("It was lovely. Hal, thank you.", "No! Before or after the party.") e levava as
    /// falas curtas dela para o grupo do Hal; com metade das palavras, só a fala certa entra.
    /// </summary>
    internal const double CoberturaLegenda = 0.5;

    /// <summary>Folga (segundos) entre o tempo da fala e o da legenda: a legenda entra e sai um pouco antes ou depois.</summary>
    internal const double FolgaLegenda = 0.5;

    /// <summary>
    /// Para cada fala curta (menos de <see cref="DuracaoMinima"/>), a fala da mesma pessoa pela legenda, ou -1: a longa, quando as
    /// duas estão na mesma legenda (perto no tempo; a curta com todas as palavras escritas nela e a longa com pelo menos
    /// <see cref="CoberturaLegenda"/> delas) e a legenda não tem travessão de diálogo, então é uma pessoa só; sem longa,
    /// a mais longa das curtas da mesma legenda ("Trauma averted. Thank you."). Na fala curta a impressão de voz é fraca (semelhança de 0,12 a 0,30 com os grupos) e
    /// muda com o recorte: no Malcolm, "I'm happy." (de "I'm happy, I'm successful,"), "It's not that hard." (de "and do
    /// the exact opposite. It's not that hard.") e "We agreed." (de "We agreed. You can do anything you want,") iam para
    /// personagens de outro gênero.
    /// </summary>
    /// <param name="frases">Início, fim e texto original de cada fala.</param>
    /// <param name="legenda">Legenda no idioma falado.</param>
    internal static int[] MesmaPessoaPelaLegenda(IReadOnlyList<(double Inicio, double Fim, string Texto)> frases, IReadOnlyList<ItemLegenda> legenda)
    {
        var n = frases.Count;
        var resultado = Enumerable.Repeat(-1, n).ToArray();
        var palavras = frases.Select(f => PalavrasLegenda(f.Texto)).ToList();
        foreach (var item in legenda)
        {
            var escritas = new HashSet<string>(PalavrasLegenda(LegendaSrt.TextoFalado(item)), StringComparer.Ordinal);
            if (escritas.Count == 0 || Dialogo(item))
            {
                continue;
            }

            bool Perto(int i) => frases[i].Inicio < item.Fim + FolgaLegenda && frases[i].Fim > item.Inicio - FolgaLegenda;
            var longa = Enumerable.Range(0, n)
                .Where(j => frases[j].Fim - frases[j].Inicio >= DuracaoMinima && Perto(j))
                .Select(j => (J: j, Comuns: escritas.Count(palavras[j].Contains)))
                .Where(x => x.Comuns >= 2 && x.Comuns >= CoberturaLegenda * escritas.Count)
                .OrderByDescending(x => x.Comuns)
                .FirstOrDefault(x => x.Comuns > 0);
            var curtas = Enumerable.Range(0, n)
                .Where(i => frases[i].Fim - frases[i].Inicio < DuracaoMinima && Perto(i) && palavras[i].Count > 0 && palavras[i].All(escritas.Contains))
                .ToList();

            // Sem fala longa na legenda, as curtas dela ficam juntas, com a mais longa delas ("Trauma averted." e "Thank
            // you.", da Kelly, iam para dois personagens).
            var alvo = longa.Comuns > 0 ? longa.J : curtas.Count >= 2 ? curtas.MaxBy(i => frases[i].Fim - frases[i].Inicio) : -1;
            foreach (var i in curtas.Where(i => i != alvo && resultado[i] < 0 && alvo >= 0))
            {
                resultado[i] = alvo;
            }
        }

        return resultado;
    }

    /// <summary>Legenda com travessão de diálogo numa linha ("- Stand up straight. - I am stood straight."): mais de uma pessoa.</summary>
    private static bool Dialogo(ItemLegenda item) =>
        item.Linhas.Any(l => Regex.Replace(l, @"^(\s|\{[^}]*\}|<[^>]*>)+", string.Empty) is { Length: > 0 } t && t[0] is '-' or '–' or '—');

    private static List<string> PalavrasLegenda(string texto) =>
        [.. Regex.Matches(texto.ToLowerInvariant().Replace('’', '\''), @"[\p{L}\p{N}']+").Select(m => m.Value.Trim('\''))
            .Where(p => p.Length > 0)];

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
    /// Fala curta com gênero claro pelo modelo vai para o grupo mais parecido do mesmo gênero só se ele ficar a menos
    /// disto (semelhança) do grupo mais parecido de todos. No Malcolm S01E01 (10 min), onde o modelo acertou a diferença
    /// ficou de 0,01 a 0,05 (Hal gritando, o menino do "Whee!", a Lois no "No!"); onde errou ("You wanna know how I did
    /// it?" e "It's not that hard.", do Malcolm, "BE!", do coro de homens), de 0,10 a 0,24.
    /// </summary>
    internal const double MargemGenero = 0.07;

    /// <summary>
    /// A margem quando o modelo tem quase certeza do gênero (<see cref="GeneroCerto"/>) e a fala não se parece de verdade com
    /// ninguém (<see cref="SemelhancaFraca"/>). No Derry, "You gotta be kidding me." (mulher, homem 0,008; semelhança 0,17 com
    /// o velho) ia para ele. Nas falas curtas do Derry e do Malcolm, de 10 min cada, só ela muda (2026-12-16).
    /// </summary>
    internal const double MargemGeneroCerto = 0.15;

    /// <summary>Chance de homem (ou de não ser homem) até a qual o modelo tem quase certeza do gênero da fala.</summary>
    internal const double GeneroCerto = 0.03;

    /// <summary>Semelhança com o grupo mais parecido abaixo da qual a impressão de uma fala curta diz pouco.</summary>
    internal const double SemelhancaFraca = 0.3;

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

    /// <summary>Tom mediano das falas de <see cref="DuracaoMinima"/> ou mais (as curtas só sem nenhuma longa), sem os abaixo de <see cref="TomMinimo"/>.</summary>
    private static double? Mediano(IReadOnlyList<Impressao> impressoes, IReadOnlyList<int> membros, IReadOnlyList<double> duracoes)
    {
        var validos = membros.Where(i => impressoes[i].F0 >= TomMinimo).ToList();
        var longos = validos.Where(i => duracoes[i] >= DuracaoMinima).ToList();
        var tons = (longos.Count > 0 ? longos : validos).Select(i => impressoes[i].F0!.Value).Order().ToList();
        return tons.Count == 0 ? null : tons.Count % 2 == 1 ? tons[tons.Count / 2] : (tons[(tons.Count / 2) - 1] + tons[tons.Count / 2]) / 2;
    }

    /// <summary>Idade mediana das falas de <see cref="DuracaoMinima"/> ou mais (as curtas só sem nenhuma longa); nula sem idade.</summary>
    private static double? IdadeMediana(IReadOnlyList<Impressao> impressoes, IReadOnlyList<int> membros, IReadOnlyList<double> duracoes)
    {
        var comIdade = membros.Where(i => impressoes[i].Idade is not null).ToList();
        var longos = comIdade.Where(i => duracoes[i] >= DuracaoMinima).ToList();
        var idades = (longos.Count > 0 ? longos : comIdade).Select(i => impressoes[i].Idade!.Value).Order().ToList();
        return idades.Count == 0 ? null : idades.Count % 2 == 1 ? idades[idades.Count / 2] : (idades[(idades.Count / 2) - 1] + idades[idades.Count / 2]) / 2;
    }

    private static float[] Normalizado(float[] v)
    {
        var n = Math.Sqrt(v.Sum(x => (double)x * x));
        return n == 0 ? v : [.. v.Select(x => (float)(x / n))];
    }

    /// <summary>Soma das impressões, cada uma pesada pela duração da fala.</summary>
    private static float[] VozPesada(IReadOnlyList<Impressao> impressoes, List<int> membros, IReadOnlyList<double> duracoes)
    {
        var c = new float[impressoes[membros[0]].Vetor.Length];
        foreach (var i in membros)
        {
            for (var k = 0; k < c.Length; k++)
            {
                c[k] += (float)(impressoes[i].Vetor[k] * duracoes[i]);
            }
        }

        return c;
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
