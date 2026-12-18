using System.Text.RegularExpressions;
using Transcritor.Core.Legendas;
using Transcritor.Core.Modelos;

namespace Transcritor.Dublagem;

/// <summary>
/// Tradução tirada da legenda embutida no idioma da dublagem, quando a mídia tem uma: feita por gente que viu a cena, acerta o que o
/// tradutor erra lendo a fala solta ("I do." → "Eu sei?", "I can feed you." → "Eu posso alimentar vocês."). A legenda não segue as
/// frases do reconhecimento: ela é cortada em frases, e as duas listas são casadas em ordem, pelo tempo, pelas letras em comum
/// com a tradução automática e pelo tamanho. Onde não casa, ou onde a legenda resume demais, fica a tradução automática.
/// </summary>
internal static partial class TraducaoLegenda
{
    /// <summary>Distância máxima (segundos) entre a fala e a frase da legenda.</summary>
    internal const double DistanciaMaxima = 2.5;

    /// <summary>Com menos que esta fração das frases casadas, a legenda é de outra versão do vídeo e não serve.</summary>
    internal const double CoberturaMinima = 0.4;

    /// <summary>Palavras a partir das quais a fala é longa: precisa ter letras em comum e tamanho parecido com a legenda.</summary>
    internal const int FalaLonga = 6;

    /// <summary>Letras em comum (trigramas, 0 a 1) que a fala longa precisa ter com a tradução automática.</summary>
    internal const double SemelhancaLonga = 0.3;

    /// <summary>Parte comum do tempo a partir da qual a fala longa aceita a legenda sem letras em comum ("O que seria brevemente?").</summary>
    internal const double MesmoMomento = 0.6;

    /// <summary>Legenda de fala longa com menos que esta fração do tamanho da tradução automática resumiu a fala.</summary>
    internal const double TamanhoMinimo = 0.5;

    /// <summary>Quantas frases da fala e da legenda se juntam num par, e o peso dele.</summary>
    private static readonly (int Falas, int Legendas, double Peso)[] Pares =
        [(1, 0, 0), (0, 1, 0), (1, 1, 1), (1, 2, 1.15), (2, 1, 1.15), (1, 3, 1.25), (3, 1, 1.25)];

    /// <summary>Valor de deixar uma frase sem par.</summary>
    private const double SemPar = 0.12;

    /// <param name="Inicio">Início, em segundos.</param>
    /// <param name="Fim">Fim, em segundos.</param>
    /// <param name="Texto">A frase.</param>
    /// <param name="OutraPessoa">A frase abre com travessão: é a fala de outra pessoa.</param>
    /// <param name="Troca">O travessão não é o primeiro da legenda: quem fala não é quem disse a frase anterior.</param>
    /// <param name="MesmaLegenda">A frase vem depois de outra na mesma legenda, sem travessão: é a mesma pessoa.</param>
    /// <param name="PorCima">Dita no meio de uma frase que o outro não parou de dizer ("-…problemas." / "-…a mim mesmo.").</param>
    internal sealed record Sentenca(
        double Inicio, double Fim, string Texto, bool OutraPessoa = false, bool Troca = false, bool MesmaLegenda = false, bool PorCima = false);

    /// <param name="Frases">As frases, com a tradução da legenda onde ela serve.</param>
    /// <param name="DaLegenda">Índices das frases com a tradução da legenda.</param>
    /// <param name="Trocas">Índices das frases ditas por outra pessoa que não a da frase anterior, pelo travessão.</param>
    /// <param name="Juntas">Índices das frases ditas pela mesma pessoa que a anterior: dividem uma frase da legenda, ou a mesma legenda sem travessão.</param>
    internal sealed record Resultado(IReadOnlyList<Frase> Frases, IReadOnlySet<int> DaLegenda, IReadOnlySet<int> Trocas, IReadOnlySet<int> Juntas)
    {
        /// <summary>Falas ditas por cima de outra, que só a legenda tem: não estão em <see cref="Frases"/>.</summary>
        public IReadOnlyList<Sentenca> PorCima { get; init; } = [];

        public static Resultado Sem(IReadOnlyList<Frase> frases) => new(frases, new HashSet<int>(), new HashSet<int>(), new HashSet<int>());
    }

    /// <summary>
    /// As frases com a tradução da legenda onde ela serve, e os índices dessas frases. A frase em que o reconhecimento juntou
    /// duas pessoas ("I flew him out to the desert and I... And you?") é cortada onde a legenda muda de pessoa. Nada muda
    /// quando a legenda não acompanha a transcrição (<see cref="CoberturaMinima"/>).
    /// </summary>
    public static Resultado Aplicar(IReadOnlyList<ItemLegenda> itens, IReadOnlyList<Frase> frases)
    {
        ArgumentNullException.ThrowIfNull(itens);
        ArgumentNullException.ThrowIfNull(frases);
        var todas = frases;

        // A fala por cima que o reconhecimento não ouviu sai da lista: entre as duas metades da frase do outro, impedia o par dela.
        // Ouvida ("Espera aí."), ela cortou a frase do outro também na transcrição, e as metades ficam separadas.
        bool Ouvida(Sentenca s) => frases.Any(f =>
            Math.Min(f.Fim, s.Fim) - Math.Max(f.Inicio, s.Inicio) > -0.5 && Semelhanca(f.Traducao ?? string.Empty, s.Texto) >= SemelhancaLonga);
        var lidas = Sentencas(itens, Ouvida);
        IReadOnlyList<Sentenca> sentencas = [.. lidas.Where(s => !s.PorCima)];
        frases = JuntarRepetidas(frases, sentencas);
        var pares = Alinhar(frases, sentencas).ToDictionary(p => p.Fala);
        var saida = new List<Frase>();
        var daLegenda = new HashSet<int>();
        var trocas = new HashSet<int>();
        var mesmas = new HashSet<int>();
        var casadas = 0;
        var seguinte = -1; // a frase da legenda logo depois da que casou com a fala anterior
        for (var i = 0; i < frases.Count; i++)
        {
            var f = frases[i];
            if (!pares.TryGetValue(i, out var par))
            {
                seguinte = -1;
                saida.Add(f);
                continue;
            }

            if (par.Falas > 1)
            {
                // "Depois que eu impedi a guerra, fui falar com o Ghurkos." para "After I stopped the war..." + "I went to see Gurkos."
                var juntas = frases.Skip(i).Take(par.Falas).ToList();
                var pedacos = DepoisDaVirgula().Split(sentencas[par.Legenda].Texto);
                var textos = juntas.Select((x, k) => pedacos.Length == juntas.Count ? Aceitar(x.Texto, x.Traducao ?? string.Empty, pedacos[k]) : null).ToList();
                var servem = textos.TrueForAll(t => t is not null);
                if (!servem)
                {
                    textos = SemVirgula(juntas, sentencas[par.Legenda].Texto);
                    servem = textos.TrueForAll(t => t is not null);
                }

                if (servem && juntas.Count == 2 && juntas[1].Inicio - juntas[0].Fim is >= -0.05 and < PausaColada 
                    && RevisaoTraducao.Palavras(textos[0]!).Count == 1 && RevisaoTraducao.Palavras(juntas[0].Texto).Count <= 2)
                {
                    // "Right. Come on then." para "Então, vamos.": a palavra gerada sozinha saía partida e solta da outra (Derry, 1:28).
                    // A frase curta logo antes na legenda, sem fala, é a da palavra da frente: "Tá. Então, vamos.".
                    var k = par.Legenda - 1;
                    var frente = k >= 0 && !pares.Values.Any(p => k >= p.Legenda && k < p.Legenda + p.Quantas)
                        && sentencas[k] is var antes && RevisaoTraducao.Palavras(antes.Texto).Count <= 2
                        && antes.Fim >= juntas[0].Inicio - FrenteSemFala && antes.Inicio <= juntas[0].Fim
                        ? Aspas().Replace(antes.Texto, string.Empty).Trim() + " "
                        : string.Empty;
                    casadas += 2;
                    daLegenda.Add(saida.Count);
                    saida.Add(juntas[1] with
                    {
                        Inicio = juntas[0].Inicio,
                        Texto = $"{juntas[0].Texto} {juntas[1].Texto}",
                        Traducao = $"{frente}{textos[0]} {textos[1]}",
                        Palavras = [.. juntas[0].Palavras, .. juntas[1].Palavras],
                    });
                    i++;
                    seguinte = par.Legenda + 1;
                    continue;
                }

                foreach (var (x, pedaco) in juntas.Zip(textos))
                {
                    if (pedaco is not null)
                    {
                        if (servem && x != juntas[0])
                        {
                            mesmas.Add(saida.Count);
                        }

                        casadas++;
                        daLegenda.Add(saida.Count);
                    }

                    saida.Add(pedaco is not null ? x with { Traducao = pedaco } : x);
                }

                i += par.Falas - 1;
                seguinte = par.Legenda + 1;
                continue;
            }

            if (par.Legenda == seguinte && sentencas[seguinte].Troca)
            {
                trocas.Add(saida.Count);
            }
            else if (par.Legenda == seguinte && sentencas[seguinte].MesmaLegenda)
            {
                mesmas.Add(saida.Count);
            }

            seguinte = par.Legenda + par.Quantas;

            var partes = sentencas.Skip(par.Legenda).Take(par.Quantas).ToList();
            if (Cortar(f, partes) is { } duas)
            {
                casadas++;
                if (partes.Exists(p => p.Troca))
                {
                    trocas.Add(saida.Count + 1);
                }

                foreach (var parte in duas)
                {
                    daLegenda.Add(saida.Count);
                    saida.Add(parte);
                }

                continue;
            }

            var automatica = f.Traducao ?? string.Empty;
            if (Aceitar(f.Texto, automatica, Aparar(automatica, [.. partes.Select(s => s.Texto)]), Juntos(f.Inicio, f.Fim, partes[0].Inicio, partes[^1].Fim) >= MesmoMomento) is { } texto)
            {
                casadas++;
                if (i > 0 && !pares.ContainsKey(i - 1) && saida.Count > 0 && saida[^1] is var antes && antes == frases[i - 1]
                    && f.Inicio - antes.Fim is >= -0.05 and < PausaColada && RevisaoTraducao.Palavras(antes.Texto).Count <= 2
                    && partes[0].Inicio <= antes.Fim && texto.Split(' ', 2) is [var primeira, _] && primeira.EndsWith(',')
                    && f.Texto.Count(c => c == ',') < texto.Count(c => c == ','))
                {
                    // "Right." sem par e "Come on then." com "Então, vamos.": a palavra da frente é a fala curta colada (Derry, 1:28). A vírgula a
                    // mais na legenda é a do pedaço da anterior: em "Chase it! Wait, Jade.", "Espera, Jade." é só da segunda.
                    daLegenda.Add(saida.Count - 1);
                    saida[^1] = f with { Inicio = antes.Inicio, Texto = $"{antes.Texto} {f.Texto}", Traducao = texto, Palavras = [.. antes.Palavras, .. f.Palavras] };
                    continue;
                }

                if (i > 0 && !pares.ContainsKey(i - 1) && saida.Count > 0 && saida[^1] == frases[i - 1]
                    && f.Inicio - frases[i - 1].Fim < PausaDividida && DividirComAnterior(frases[i - 1], f, texto) is { } divididas)
                {
                    casadas++;
                    daLegenda.Add(saida.Count - 1);
                    saida[^1] = saida[^1] with { Traducao = divididas.Antes };
                    mesmas.Add(saida.Count);
                    texto = divididas.Depois;
                }

                daLegenda.Add(saida.Count);
                saida.Add(f with { Traducao = texto });
                continue;
            }

            saida.Add(f);
        }

        if (casadas < CoberturaMinima * frases.Count)
        {
            return Resultado.Sem(todas);
        }

        // Só por cima de uma frase que veio da legenda: sem ela, a interrupção pode não ser onde a legenda diz.
        RepetirPalavra(saida, daLegenda);
        return new(saida, daLegenda, trocas, mesmas)
        {
            PorCima = [.. lidas.Where(s => s.PorCima && !s.Texto.EndsWith('…') && daLegenda.Any(i => saida[i].Inicio < s.Inicio && saida[i].Fim > s.Inicio))],
        };
    }

    /// <summary>
    /// Pausa (segundos) abaixo da qual duas falas de uma frase só da legenda são uma fala, se a primeira é curta ("Right.", "Oi!") e
    /// vira uma palavra (a palavra solta no fim, como "Yeah.", costuma ser a resposta de outra pessoa). Medida nos
    /// tempos da transcrição: "Right." e "Come on then." têm 0,25 s entre elas (Derry, 1:28).
    /// </summary>
    internal const double PausaColada = 0.3;

    /// <summary>Distância (segundos) até a palavra da frente para a frase curta sem fala da legenda ser dela ("Tá." de "Tá. Então, vamos.").</summary>
    internal const double FrenteSemFala = 0.5;

    /// <summary>
    /// A mesma palavra dita de novo logo depois ("Eat. Eat. eat.") tem a mesma tradução: traduzida sozinha, a repetição sem legenda
    /// saía "Come! Come! comer." (Derry, 8:43). Vale só para a fala de uma palavra sem legenda, até <see cref="PausaPalavraRepetida"/>
    /// depois da anterior com a mesma palavra.
    /// </summary>
    private static void RepetirPalavra(List<Frase> saida, HashSet<int> daLegenda)
    {
        for (var k = 1; k < saida.Count; k++)
        {
            if (!daLegenda.Contains(k) && saida[k].Inicio - saida[k - 1].Fim < PausaPalavraRepetida
                && RevisaoTraducao.PalavraRepetida(saida[k - 1].Texto, saida[k - 1].Traducao, saida[k].Texto, saida[k].Traducao) is { } igual)
            {
                saida[k] = saida[k] with { Traducao = igual };
            }
        }
    }

    /// <summary>Pausa máxima (segundos) entre a palavra solta e a fala que a repete.</summary>
    internal const double PausaRepetida = 0.5;

    /// <summary>
    /// Pausa máxima (segundos) entre a palavra e a mesma palavra repetida sozinha, que fica com a mesma tradução
    /// (<see cref="RevisaoTraducao.PalavraRepetida"/>). Com 0,5 s o "eat." do Derry (8:43) ficava de fora: o tempo da fala
    /// anterior, posto no som dela, deixava 0,85 s entre as duas, e a tradução sozinha dava "comer.". Nas 29 transcrições
    /// de dados/, 18 repetições de uma palavra entre 0,5 e 1,5 s, todas a mesma palavra dita de novo ("Mom? / Mom!", "No. / No.").
    /// </summary>
    internal const double PausaPalavraRepetida = 1.2;

    /// <summary>
    /// "No." + "No, it's just a thing..." numa fala só, quando a legenda diz "Não" uma vez: a palavra solta tem 0,1 s, saía com a voz
    /// do outro personagem e repetida (Superman, 3:57 e 5:48). Também "Here?" + "Where?", que a legenda escreve "Aqui onde?": a frase
    /// inteira ia para a primeira, e a segunda repetia o "Onde?" (4:50).
    /// </summary>
    private static List<Frase> JuntarRepetidas(IReadOnlyList<Frase> frases, IReadOnlyList<Sentenca> sentencas)
    {
        var saida = new List<Frase>();
        foreach (var f in frases)
        {
            if (saida.Count > 0 && saida[^1] is var solta && f.Inicio - solta.Fim is >= 0 and < PausaRepetida
                && RevisaoTraducao.Palavras(solta.Texto) is [var palavra] && RevisaoTraducao.Palavras(f.Texto) is { Count: > 1 } outras && outras[0] == palavra
                && RevisaoTraducao.Palavras(solta.Traducao ?? string.Empty) is [var dita]
                && sentencas.Where(s => s.Inicio > solta.Inicio - 1 && s.Inicio < f.Fim && RevisaoTraducao.Palavras(s.Texto) is [var p, ..] && p == dita).ToList() is [var unica]
                && RevisaoTraducao.Palavras(unica.Texto) is { Count: > 2 } daLegenda && daLegenda[1] != dita)
            {
                saida[^1] = f with { Inicio = solta.Inicio, Texto = $"{solta.Texto} {f.Texto}", Palavras = [.. solta.Palavras, .. f.Palavras] };
                continue;
            }

            if (saida.Count > 0 && saida[^1] is var uma && f.Inicio - uma.Fim is >= 0 and < PausaRepetida
                && RevisaoTraducao.Palavras(uma.Traducao ?? string.Empty) is [var primeira] && RevisaoTraducao.Palavras(f.Traducao ?? string.Empty) is [var segunda]
                && sentencas.Any(s => Math.Min(s.Fim, f.Fim) > Math.Max(s.Inicio, uma.Inicio) && RevisaoTraducao.Palavras(s.Texto) is [var a, var b] && a == primeira && b == segunda))
            {
                saida[^1] = f with
                {
                    Inicio = uma.Inicio,
                    Texto = $"{uma.Texto} {f.Texto}",
                    Traducao = $"{uma.Traducao} {f.Traducao}",
                    Palavras = [.. uma.Palavras, .. f.Palavras],
                };
                continue;
            }

            saida.Add(f);
        }

        return saida;
    }

    /// <summary>
    /// A frase da legenda que cobre mais de uma fala e não se divide na vírgula: dividida onde cada lado mais se parece com a fala
    /// ("Não é você" / "pegando suas coisas e fugindo de uma entrevista?"), ou inteira para a fala com que se parece, se as outras são
    /// uma palavra só ("Hm?" + "Vai se referir a si mesmo na terceira pessoa?"). Nulo em quem fica com a tradução automática.
    /// </summary>
    private static List<string?> SemVirgula(List<Frase> juntas, string legenda)
    {
        if (juntas.Count == 2 && DividirComAnterior(juntas[0], juntas[1], legenda) is { } duas)
        {
            return [duas.Antes, duas.Depois];
        }

        var dona = juntas.MaxBy(f => Semelhanca(f.Traducao ?? string.Empty, legenda))!;
        return [.. juntas.Select(f => f == dona && juntas.TrueForAll(o => o == dona || RevisaoTraducao.Palavras(o.Traducao ?? string.Empty).Count <= 1)
            ? Aceitar(f.Texto, f.Traducao ?? string.Empty, legenda)
            : null)];
    }

    /// <summary>Pausa máxima (segundos) entre duas falas que dividem a mesma frase da legenda.</summary>
    internal const double PausaDividida = 1.5;

    /// <summary>
    /// A frase da legenda dividida com a fala anterior, que ficou sem par: "Ele vai levá-los da pior maneira que possam imaginar." é
    /// de "It'll take you." e "In the worst way that you could imagine." (Derry, 9:45), e saía "Ele vai te pegar." antes dela inteira. O
    /// corte é onde cada lado mais se parece com a tradução automática da fala dele; nulo se a fala já casa melhor com a frase inteira.
    /// </summary>
    private static (string Antes, string Depois)? DividirComAnterior(Frase anterior, Frase fala, string legenda)
    {
        var (antes, depois) = (anterior.Traducao ?? string.Empty, fala.Traducao ?? string.Empty);
        var palavras = legenda.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (palavras.Length < 5 || antes.Length == 0 || depois.Length == 0)
        {
            return null;
        }

        var melhor = Enumerable.Range(2, palavras.Length - 3)
            .Select(k => (Antes: string.Join(' ', palavras.Take(k)), Depois: string.Join(' ', palavras.Skip(k))))
            .Select(p => (p.Antes, p.Depois, A: Semelhanca(antes, p.Antes), D: Semelhanca(depois, p.Depois)))
            .MaxBy(p => p.A + p.D);
        return melhor.A >= SemelhancaLonga && melhor.D > Semelhanca(depois, legenda) && char.IsLower(melhor.Depois[0])
            ? (melhor.Antes, melhor.Depois)
            : null;
    }

    /// <summary>
    /// A frase em duas, onde a legenda muda de pessoa, quando o original tem o mesmo número de frases que a legenda; nulo se
    /// não é o caso.
    /// </summary>
    private static IReadOnlyList<Frase>? Cortar(Frase f, List<Sentenca> partes)
    {
        // Sem travessão, a pergunta depois de uma fala interrompida também é do outro ("...e eu..." / "E você, o quê?"); se não
        // for, a conferência das vozes junta as duas no mesmo personagem.
        var troca = Enumerable.Range(1, partes.Count - 1).FirstOrDefault(k =>
            partes[k].OutraPessoa || (partes[k - 1].Texto.EndsWith('…') && partes[k].Texto.EndsWith('?')));
        var fins = f.Palavras.Select((p, k) => (p, k)).Where(x => Acabou().IsMatch(x.p.Texto.Trim())).Select(x => x.k).ToList();
        if (troca <= 0 || !Acabou().IsMatch(partes[troca - 1].Texto) || fins.Count != partes.Count || fins[^1] != f.Palavras.Count - 1)
        {
            return null;
        }

        Frase? Parte(int de, int ate, IEnumerable<Sentenca> legenda)
        {
            var palavras = f.Palavras.Skip(de).Take(ate - de + 1).ToList();
            var original = string.Join(' ', palavras.Select(p => p.Texto.Trim()));
            return Aceitar(original, string.Empty, string.Join(' ', legenda.Select(s => s.Texto))) is { } texto
                ? new Frase(palavras[0].Inicio, palavras[^1].Fim, original, texto, palavras)
                : null;
        }

        var corte = fins[troca - 1];
        return Parte(0, corte, partes.Take(troca)) is { } antes && Parte(corte + 1, f.Palavras.Count - 1, partes.Skip(troca)) is { } depois
            ? [antes, depois]
            : null;
    }

    /// <summary>
    /// Frases da legenda, com o tempo dividido pelas letras. O travessão abre a fala de outra pessoa; sem ele, a frase que não
    /// acabou segue na linha ou na legenda seguinte.
    /// </summary>
    internal static IReadOnlyList<Sentenca> Sentencas(IReadOnlyList<ItemLegenda> itens, Func<Sentenca, bool>? ouvida = null)
    {
        var saida = new List<Sentenca>();
        foreach (var item in itens)
        {
            var partes = new List<(bool Nova, string Texto)>();
            foreach (var linha in item.Linhas)
            {
                var falado = LegendaSrt.TextoFalado(item with { Linhas = [linha] });
                var nova = Travessao().IsMatch(linha);
                foreach (Match m in Frases().Matches(Abreviacao().Replace(falado, "$1\u2024")))
                {
                    partes.Add((nova, m.Value.Trim().Replace('\u2024', '.')));
                    nova = false;
                }
            }

            var letras = Math.Max(1, partes.Sum(p => p.Texto.Length));
            var t = item.Inicio;
            var seguiram = new HashSet<int>();
            foreach (var (nova, texto) in partes)
            {
                var fim = t + ((item.Fim - item.Inicio) * texto.Length / letras);

                // "-dos EUA causará…" / "-Só representei…" e depois "-…problemas." / "-…a mim mesmo.": duas falas ao mesmo tempo, cada
                // uma segue a sua.
                if (texto[0] == '…' && texto.Length > 1)
                {
                    var aberta = Enumerable.Range(Math.Max(0, saida.Count - 3), Math.Min(3, saida.Count))
                        .Where(k => saida[k].Texto.EndsWith('…') && !seguiram.Contains(k) && item.Inicio - saida[k].Fim < DistanciaMaxima)
                        .Append(-1).First();
                    if (aberta >= 0 && (nova || aberta < saida.Count - 1) && !saida.Skip(aberta + 1).Any(s => ouvida?.Invoke(s) == true))
                    {
                        seguiram.Add(aberta);
                        saida[aberta] = saida[aberta] with { Fim = fim, Texto = $"{saida[aberta].Texto.TrimEnd('…')} {texto.TrimStart('…').TrimStart()}" };
                        for (var k = aberta + 1; k < saida.Count; k++)
                        {
                            saida[k] = saida[k] with { PorCima = saida[k].OutraPessoa };
                        }

                        t = fim;
                        continue;
                    }
                }

                // "É isso que faz" / "-diante de conflitos.": o travessão separa as pessoas da legenda, e a 1ª continua a frase.
                if ((!nova || char.IsLower(texto[0])) && saida.Count > 0 && !Acabou().IsMatch(saida[^1].Texto) && item.Inicio - saida[^1].Fim < DistanciaMaxima)
                {
                    saida[^1] = saida[^1] with { Fim = fim, Texto = $"{saida[^1].Texto} {texto}" };
                }
                else
                {
                    // A pergunta depois da fala interrompida pode ser do outro, como em Cortar.
                    var mesma = !nova && t > item.Inicio && !(saida[^1].Texto.EndsWith('…') && texto.EndsWith('?'));
                    saida.Add(new(t, fim, texto, nova, nova && t > item.Inicio, mesma));
                }

                t = fim;
            }
        }

        return saida;
    }

    /// <summary>Pares de uma fala com uma a três frases da legenda, ou de duas ou três falas com uma.</summary>
    private static List<(int Fala, int Falas, int Legenda, int Quantas)> Alinhar(IReadOnlyList<Frase> frases, IReadOnlyList<Sentenca> sentencas)
    {
        var (n, m) = (frases.Count, sentencas.Count);
        var valor = new double[n + 1, m + 1];
        var passo = new int[n + 1, m + 1];
        for (var i = 0; i <= n; i++)
        {
            for (var j = 0; j <= m; j++)
            {
                (valor[i, j], passo[i, j]) = (i + j == 0 ? 0 : double.NegativeInfinity, -1);
            }
        }

        for (var i = 0; i <= n; i++)
        {
            for (var j = 0; j <= m; j++)
            {
                for (var p = 0; p < Pares.Length; p++)
                {
                    var (a, b, peso) = Pares[p];
                    if (i + a > n || j + b > m)
                    {
                        continue;
                    }

                    var v = valor[i, j] + (a * b == 0 ? SemPar : peso * Nota(frases, i, a, sentencas, j, b));
                    if (v > valor[i + a, j + b])
                    {
                        (valor[i + a, j + b], passo[i + a, j + b]) = (v, p);
                    }
                }
            }
        }

        var pares = new List<(int, int, int, int)>();
        for (var (i, j) = (n, m); i + j > 0;)
        {
            var (a, b, _) = Pares[passo[i, j]];
            (i, j) = (i - a, j - b);
            if (a * b > 0)
            {
                pares.Add((i, a, j, b));
            }
        }

        pares.Reverse();
        return pares;
    }

    /// <summary>Parte comum de dois trechos sobre o tempo total deles (0 a 1).</summary>
    private static double Juntos(double inicio, double fim, double outroInicio, double outroFim) =>
        Math.Max(0, Math.Min(fim, outroFim) - Math.Max(inicio, outroInicio)) / Math.Max(0.1, Math.Max(fim, outroFim) - Math.Min(inicio, outroInicio));

    private static double Nota(IReadOnlyList<Frase> frases, int i, int a, IReadOnlyList<Sentenca> sentencas, int j, int b)
    {
        var (inicio, fim) = (frases[i].Inicio, frases[i + a - 1].Fim);
        var (inicioLegenda, fimLegenda) = (sentencas[j].Inicio, sentencas[j + b - 1].Fim);
        var distancia = Math.Max(0, Math.Max(inicio, inicioLegenda) - Math.Min(fim, fimLegenda));
        if (distancia > DistanciaMaxima)
        {
            return double.NegativeInfinity;
        }

        // Frase de outra pessoa só entra na mesma fala se o original também tem mais de uma frase.
        if (a == 1 && sentencas.Skip(j + 1).Take(b - 1).Any(s => s.OutraPessoa) && FimNoTexto().Count(frases[i].Texto) < 2)
        {
            return double.NegativeInfinity;
        }

        var automatica = string.Join(' ', frases.Skip(i).Take(a).Select(f => f.Traducao ?? f.Texto));
        var legenda = string.Join(' ', sentencas.Skip(j).Take(b).Select(s => s.Texto));
        var tamanho = Math.Min(automatica.Length, legenda.Length) / (double)Math.Max(1, Math.Max(automatica.Length, legenda.Length));
        return (1.2 * Semelhanca(automatica, legenda)) + (0.8 * Juntos(inicio, fim, inicioLegenda, fimLegenda)) + (0.3 * tamanho) - (0.1 * (a + b - 2)) - (0.1 * distancia);
    }

    /// <summary>
    /// Tira da ponta a frase que não é desta fala ("É isso que faz diante de conflitos. Não fiz nada.": a segunda é do outro),
    /// enquanto o resto ficar mais parecido com a tradução automática.
    /// </summary>
    internal static string Aparar(string automatica, IReadOnlyList<string> partes)
    {
        var melhor = string.Join(' ', partes);
        for (var de = 0; de < partes.Count; de++)
        {
            for (var quantas = 1; quantas <= partes.Count - de; quantas++)
            {
                var texto = string.Join(' ', partes.Skip(de).Take(quantas));
                if (Semelhanca(automatica, texto) > Semelhanca(automatica, melhor))
                {
                    melhor = texto;
                }
            }
        }

        return melhor;
    }

    /// <summary>O texto da legenda pronto para ser a tradução da fala, ou nulo se ela não diz a fala inteira.</summary>
    internal static string? Aceitar(string original, string automatica, string legenda, bool mesmoMomento = false)
    {
        var texto = Aspas().Replace(legenda, string.Empty).Replace("…", "...", StringComparison.Ordinal).Trim();
        var interrompida = Interrompida().IsMatch(original);
        var palavras = RevisaoTraducao.Palavras(texto).Count;
        if (palavras == 0)
        {
            return null;
        }

        // A legenda que se divide entre duas pessoas falando ao mesmo tempo ("Um super..." / "homem.") não é a fala inteira.
        if (texto.EndsWith("...", StringComparison.Ordinal) && !interrompida)
        {
            if (palavras < 4)
            {
                return null;
            }

            texto = texto.TrimEnd('.') + ".";
        }

        if (!original.TrimStart().StartsWith("...", StringComparison.Ordinal) && texto.StartsWith("...", StringComparison.Ordinal))
        {
            texto = texto.TrimStart('.');
        }

        // Frase da legenda com a fala vizinha junto.
        if (automatica.Length > 0 && texto.Length > (1.4 * automatica.Length) + 10)
        {
            return null;
        }

        if (RevisaoTraducao.Palavras(automatica).Count >= FalaLonga
            && ((!mesmoMomento && Semelhanca(automatica, texto) < SemelhancaLonga) || texto.Length < TamanhoMinimo * automatica.Length))
        {
            return null;
        }

        // Uma vogal sozinha ("E?") a voz não fala.
        return texto.Trim('?', '.') is "E" ? null : texto;
    }

    /// <summary>Trigramas de letras em comum (coeficiente de Dice, 0 a 1).</summary>
    internal static double Semelhanca(string a, string b)
    {
        static HashSet<string> Trigramas(string texto)
        {
            var s = $" {ForaDeLetras().Replace(texto.ToLowerInvariant(), string.Empty)} ";
            return [.. Enumerable.Range(0, Math.Max(0, s.Length - 2)).Select(i => s.Substring(i, 3))];
        }

        var (x, y) = (Trigramas(a), Trigramas(b));
        return x.Count == 0 || y.Count == 0 ? 0 : 2.0 * x.Count(y.Contains) / (x.Count + y.Count);
    }

    [GeneratedRegex(@"(?<=,) ", RegexOptions.CultureInvariant)]
    private static partial Regex DepoisDaVirgula();

    [GeneratedRegex(@"^\s*[-–—]", RegexOptions.CultureInvariant)]
    private static partial Regex Travessao();

    [GeneratedRegex(@"\b(Srta|Srtas|Sras|Srs|Sra|Sr|Dra|Dr|St)\.", RegexOptions.CultureInvariant)]
    private static partial Regex Abreviacao();

    [GeneratedRegex(@"\S.*?(?:[.!?…]+[""”]?(?=\s|$)|$)", RegexOptions.CultureInvariant)]
    private static partial Regex Frases();

    [GeneratedRegex(@"[.!?…][""”]?$", RegexOptions.CultureInvariant)]
    private static partial Regex Acabou();

    [GeneratedRegex(@"[.!?…]+(?=\s|$)", RegexOptions.CultureInvariant)]
    private static partial Regex FimNoTexto();

    [GeneratedRegex(@"(?:\.\.\.|…|[,\p{L}])\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex Interrompida();

    [GeneratedRegex(@"[""“”]", RegexOptions.CultureInvariant)]
    private static partial Regex Aspas();

    [GeneratedRegex(@"[^\p{L}\p{N} ]", RegexOptions.CultureInvariant)]
    private static partial Regex ForaDeLetras();
}
