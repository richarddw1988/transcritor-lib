using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Transcritor.Core;
using Transcritor.Core.Contratos;
using Transcritor.Traducao.Ollama;

namespace Transcritor.Traducao;

/// <summary>
/// Reescreve a tradução mais curta para a dublagem caber no tempo, ou mais longa para durar o tempo da boca, com um
/// modelo de instrução do Ollama (<see cref="OpcoesTraducao.ModeloDublagem"/>) e JSON Schema. Corta muletas e
/// repetições, nunca termos técnicos; ao alongar, não acrescenta informação.
/// </summary>
internal sealed class AdaptadorDublagemOllama(ClienteOllama ollama, IOptions<OpcoesTraducao> opcoes) : IAdaptadorDublagem, IDescarregavel
{
    /// <summary>Mudar o prompt exige subir a versão (entra na chave do cache).</summary>
    public const int Versao = 4;

    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
    };

    private static readonly JsonElement Esquema = JsonDocument.Parse("""
        {"type":"object","properties":{"curta":{"type":"string"}},"required":["curta"]}
        """).RootElement.Clone();

    private static readonly JsonElement EsquemaOpcoes = JsonDocument.Parse("""
        {"type":"object","properties":{"curtas":{"type":"array","items":{"type":"string"},"minItems":5,"maxItems":5}},"required":["curtas"]}
        """).RootElement.Clone();

    private static readonly JsonElement EsquemaSentido = JsonDocument.Parse("""
        {"type":"object","properties":{"acao_original":{"type":"string"},"acao_curta":{"type":"string"},"acao_igual":{"type":"boolean"}},"required":["acao_original","acao_curta","acao_igual"]}
        """).RootElement.Clone();

    private static readonly JsonElement EsquemaLonga = JsonDocument.Parse("""
        {"type":"object","properties":{"longa":{"type":"string"}},"required":["longa"]}
        """).RootElement.Clone();

    private static readonly JsonElement EsquemaPartes = JsonDocument.Parse("""
        {"type":"object","properties":{"partes":{"type":"array","items":{"type":"string"}}},"required":["partes"]}
        """).RootElement.Clone();

    private readonly OpcoesTraducao _opcoes = opcoes.Value;

    public string Identificador => $"ollama:{_opcoes.ModeloDublagem}:d{Versao}";

    public async Task<string> EncurtarAsync(PedidoEncurtar pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var idioma = Idiomas.Normalizar(pedido.Destino) == Idiomas.Portugues ? "Brazilian Portuguese" : "English";

        // "You know, I can call back later." virou "Posso te retornar depois, sabia?": a lib recusa muleta nova e a fala
        // completa saiu cortada no fim ("…retornar a ligação mais", no Malcolm). A proibição vai só na nova tentativa,
        // depois da recusa: posta no pedido de todas as falas, ela mudou 11 de 30 encurtamentos que estavam bons e alguns
        // pioraram ("vamos às compras logo" → "vamos às compras tarde", "Ah, tem ouro aqui." → "Ah, ouro! (Tem)").
        var recusa = pedido.Recusada is null
            ? string.Empty
            : $" A previous answer was rejected: \"{pedido.Recusada}\". Never add a tag or question at the end (né?, sabia?, " +
              "viu?, certo?, right?, you know?), keep every idea of the translation and keep its verbs (do not change what " +
              "is done, seen or asked)." +
              (pedido.MinimoCaracteres is { } minimo ? $" It was too short: the new line must have at least {minimo} characters." : string.Empty) +
              (pedido.Perdidas is { Count: > 0 } perdidas
                  ? $" It lost what these words of the translation say: {string.Join(", ", perdidas)}. Say all of it, or a short synonym of each."
                  : string.Empty);
        var sistema =
            $"You adapt a {idioma} translation for DUBBING: the new line must be spoken in less time, so it must have at most " +
            $"{pedido.MaximoCaracteres} characters. Keep the full meaning of the original. Remove only filler words (so, okay, " +
            "alright, you know, I mean, basically, actually, então, né, tipo), repetitions and redundant words; prefer shorter " +
            "synonyms. Never drop or change names, numbers, commands, file names or technical terms (keep " +
            $"them exactly as in the translation). Natural spoken {idioma}.{recusa} Answer only the JSON.";
        var usuario = JsonSerializer.Serialize(
            new { original = pedido.Original, translation = pedido.Traducao, max_characters = pedido.MaximoCaracteres }, Json);
        var resposta = await ollama.ConversarAsync(
            _opcoes.ModeloDublagem,
            [new MensagemChat("system", sistema), new MensagemChat("user", usuario)],
            Esquema,
            maxTokens: 400,
            cancellationToken).ConfigureAwait(false);
        try
        {
            var curta = SemContagem(JsonSerializer.Deserialize<Resposta>(resposta, Json)?.Curta);
            return string.IsNullOrWhiteSpace(curta) ? pedido.Traducao : curta;
        }
        catch (JsonException)
        {
            return pedido.Traducao;
        }
    }

    public async Task<IReadOnlyList<string>> EncurtarOpcoesAsync(PedidoOpcoesCurtas pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var (idioma, pessoa) = Falantes(pedido.Destino);
        var sistema =
            $"You adapt a {idioma} translation for DUBBING: the new line must be spoken in less time, at most " +
            $"{pedido.MaximoCaracteres} characters. Write 5 different versions. Each must keep the full meaning of the " +
            "original (same subject, same action, same sentence type), fit the lines before and after, and be what " +
            $"{pessoa} would really say aloud in that moment: complete words (never abbreviations), correct grammar. Remove " +
            "only filler words, repetitions and redundant words; prefer shorter synonyms. Never drop or change names, " +
            "numbers or technical terms. Answer only the JSON.";
        var usuario = JsonSerializer.Serialize(
            new
            {
                before = Vizinhas(pedido.Antes),
                original = pedido.Original,
                translation = pedido.Traducao,
                after = Vizinhas(pedido.Depois),
                max_characters = pedido.MaximoCaracteres,
            }, Json);
        var resposta = await ollama.ConversarAsync(
            _opcoes.ModeloDublagem,
            [new MensagemChat("system", sistema), new MensagemChat("user", usuario)],
            EsquemaOpcoes,
            maxTokens: 600,
            cancellationToken).ConfigureAwait(false);
        return LerOpcoes(resposta);
    }

    /// <summary>As versões da resposta, sem vazias, repetidas nem contagem no fim; vazio se a resposta não se lê.</summary>
    internal static IReadOnlyList<string> LerOpcoes(string? resposta)
    {
        try
        {
            var curtas = JsonSerializer.Deserialize<RespostaOpcoes>(resposta ?? "{}", Json)?.Curtas ?? [];
            return [.. curtas.Select(SemContagem).OfType<string>().Where(c => c.Length > 0).Distinct(StringComparer.Ordinal)];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public async Task<double?> NotaNoContextoAsync(PedidoNotaCurta pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var (idioma, pessoa) = Falantes(pedido.Destino);
        var sistema =
            $"You review one line of a {idioma} dubbing script. Given the original line and the lines before and after, rate " +
            $"the line from 1 to 5: 5 = exactly what {pessoa} would naturally say there, correct grammar, full meaning of the " +
            "original, same subject; 3 = understandable but odd or missing something; 1 = broken grammar, abbreviation, or " +
            "another meaning. Answer only the digit.";
        var usuario = JsonSerializer.Serialize(
            new { before = Vizinhas(pedido.Antes), original = pedido.Original, line = pedido.Curta, after = Vizinhas(pedido.Depois) }, Json);
        return LerNota(await ollama.ChancesPrimeiroTokenAsync(
            _opcoes.ModeloDublagem,
            [new MensagemChat("system", sistema), new MensagemChat("user", usuario)],
            topo: 20,
            cancellationToken).ConfigureAwait(false));
    }

    internal const string InstrucaoNaturalizar =
        "Você é diretor de dublagem no Brasil. A fala (line) soa pouco natural em português do Brasil. Reescreva-a como um ator brasileiro diria em voz alta, " +
        "MEXENDO O MÍNIMO: troque só o que é construção de Portugal, forma só de texto escrito ou tradução ao pé da letra, e conserte concordância, palavra faltando " +
        "ou palavra sobrando; mantenha todas as outras palavras e a ordem. Mesmo sentido do original em inglês, em no máximo max_characters. Sem gíria, sem muleta " +
        "(né, viu, sabe, cara), sem informação nova e sem tirar nome nem ideia. Se não há nada disso para consertar, devolva a fala igual. Responda só o JSON.";

    internal const string InstrucaoPreferir =
        "Você é diretor de dublagem no Brasil. Para a fala original em inglês há duas versões, A e B, com o mesmo sentido. Qual delas um brasileiro diria " +
        "naturalmente em voz alta, numa conversa de hoje? Perde a versão com construção de Portugal, jeito de texto escrito, tradução ao pé da letra, concordância " +
        "errada ou palavra faltando. Responda só com A ou B.";

    private static readonly JsonElement EsquemaNatural = JsonDocument.Parse("""
        {"type":"object","properties":{"fala":{"type":"string"}},"required":["fala"]}
        """).RootElement.Clone();

    public async Task<string?> NaturalizarAsync(PedidoNatural pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (Idiomas.Normalizar(pedido.Destino) != Idiomas.Portugues)
        {
            return null;
        }

        var usuario = JsonSerializer.Serialize(
            new
            {
                before = Vizinhas(pedido.Antes), original = pedido.Original, line = pedido.Texto, after = Vizinhas(pedido.Depois),
                max_characters = pedido.MaximoCaracteres,
            }, Json);
        var resposta = await ollama.ConversarAsync(
            _opcoes.ModeloDublagem,
            [new MensagemChat("system", InstrucaoNaturalizar), new MensagemChat("user", usuario)],
            EsquemaNatural,
            maxTokens: 400,
            cancellationToken).ConfigureAwait(false);
        try
        {
            return SemContagem(JsonSerializer.Deserialize<RespostaNatural>(resposta, Json)?.Fala);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task<double?> PreferirAsync(PedidoPreferir pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (Idiomas.Normalizar(pedido.Destino) != Idiomas.Portugues)
        {
            return null;
        }

        // Nas duas ordens: o modelo tende a uma das letras, e a média tira essa tendência (versões equivalentes dão 0,5).
        var novaPrimeiro = await ChanceAAsync(pedido.Nova, pedido.Atual).ConfigureAwait(false);
        var atualPrimeiro = await ChanceAAsync(pedido.Atual, pedido.Nova).ConfigureAwait(false);
        return novaPrimeiro is { } n && atualPrimeiro is { } a ? (n + 1 - a) / 2 : null;

        async Task<double?> ChanceAAsync(string versaoA, string versaoB) => LerChanceA(await ollama.ChancesPrimeiroTokenAsync(
            _opcoes.ModeloDublagem,
            [
                new MensagemChat("system", InstrucaoPreferir),
                new MensagemChat("user", JsonSerializer.Serialize(new { original = pedido.Original, A = versaoA, B = versaoB }, Json)),
            ],
            topo: 20,
            cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Chance da letra A contra a B no primeiro token; nula se nenhuma apareceu.</summary>
    internal static double? LerChanceA(IReadOnlyDictionary<string, double> logprobs)
    {
        double Chance(string letra) => logprobs.TryGetValue(letra, out var lp) ? Math.Exp(lp) : 0;
        var (a, b) = (Chance("A"), Chance("B"));
        return a + b > 0 ? a / (a + b) : null;
    }

    /// <summary>Nota esperada: média dos dígitos 1 a 5 pesada pela chance de cada um; nula se nenhum apareceu.</summary>
    internal static double? LerNota(IReadOnlyDictionary<string, double> logprobs)
    {
        double soma = 0, total = 0;
        for (var nota = 1; nota <= 5; nota++)
        {
            if (logprobs.TryGetValue(nota.ToString(System.Globalization.CultureInfo.InvariantCulture), out var lp))
            {
                soma += nota * Math.Exp(lp);
                total += Math.Exp(lp);
            }
        }

        return total > 0 ? soma / total : null;
    }

    private static (string Idioma, string Pessoa) Falantes(string destino) =>
        Idiomas.Normalizar(destino) == Idiomas.Portugues ? ("Brazilian Portuguese", "a Brazilian") : ("English", "an English speaker");

    private static IEnumerable<object> Vizinhas(IReadOnlyList<FalaVizinha> falas) =>
        falas.Select(f => new { original = f.Original, translation = f.Traducao });

    public async Task<bool?> MesmoSentidoAsync(PedidoConferirCurta pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);

        // Medido com o gemma3:12b em 20 pares (14 curtas boas, 6 com sentido trocado), 2 vezes cada (2026-11-29). Só a
        // pergunta da ação: 17 de 20, nenhuma curta boa recusada; passam só as que perdem o objeto ou o sujeito
        // ("Ela quebrou." de "She broke my phone."). Pedir "o mesmo sentido" direto: 12 de 16, aceitava "Feche" por
        // "Open". Pedir também pessoas e coisas, ou o tipo de frase: recusava curtas boas (14 a 23 de 40 respostas), pelo
        // sujeito que o português deixa no verbo e por não achar "chaves" para "keys". Escrever a ação antes de decidir
        // ajuda o modelo. Só o original e a curta: a tradução completa junto faria comparar as duas traduções. Os
        // exemplos do prompt não são casos da medida.
        const string sistema =
            "You check a shortened line of a DUBBING script against the original line. Fill the fields in order. " +
            "acao_original and acao_curta: what happens in each line, in a few English words. " +
            "acao_igual: true if both lines describe the same happening, even with other words or an implied verb (\"the car is " +
            "being towed\" and \"carro no guincho\" are the same; \"where did you put it\" and \"where is it\" are the same); false " +
            "if the action is different or opposite (\"listening to\" is not \"hear\", \"push\" is not \"pull\"), or if the short " +
            "line no longer says what was done to what. Answer only the JSON.";
        var usuario = JsonSerializer.Serialize(new { original = pedido.Original, short_line = pedido.Curta }, Json);
        var resposta = await ollama.ConversarAsync(
            _opcoes.ModeloDublagem,
            [new MensagemChat("system", sistema), new MensagemChat("user", usuario)],
            EsquemaSentido,
            maxTokens: 150,
            cancellationToken).ConfigureAwait(false);
        try
        {
            return JsonSerializer.Deserialize<RespostaSentido>(resposta, Json)?.AcaoIgual;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Medido com o gemma3:12b em 251 pares rotulados antes (docs/modelos.md), junto com as palavras que somem
    /// (<c>RevisaoTraducao.IdeiasPerdidas</c>): pega 21 das 33 ruins e recusa 9 das 178 boas. Perguntar em português, ou
    /// por cada palavra que sumiu, separou pior.
    /// </summary>
    internal const string InstrucaoPerdeuIdeia =
        "You check a shortened dubbing line in Brazilian Portuguese. Does 'new' lose or change any action, object, person, quantity, place or comparison " +
        "that 'full' says? Synonyms, another tense, dropped pronouns, articles, fillers or emphasis are fine. Answer only Yes or No.";

    public async Task<double?> PerdeuIdeiaAsync(PedidoConferirCurta pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (Idiomas.Normalizar(pedido.Destino) != Idiomas.Portugues)
        {
            return null;
        }

        var chances = await ollama.ChancesPrimeiroTokenAsync(
            _opcoes.ModeloDublagem,
            [
                new MensagemChat("system", InstrucaoPerdeuIdeia),
                new MensagemChat("user", JsonSerializer.Serialize(new { original = pedido.Original, full = pedido.Traducao, @new = pedido.Curta }, Json)),
            ],
            topo: 20,
            cancellationToken).ConfigureAwait(false);
        double Soma(params string[] respostas) =>
            chances.Where(c => respostas.Contains(c.Key, StringComparer.OrdinalIgnoreCase)).Sum(c => Math.Exp(c.Value));
        var (sim, nao) = (Soma("yes", "sim"), Soma("no", "não"));
        return sim + nao > 0 ? sim / (sim + nao) : null;
    }

    public async Task<string> AlongarAsync(PedidoAlongar pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var portugues = Idiomas.Normalizar(pedido.Destino) == Idiomas.Portugues;
        var idioma = portugues ? "Brazilian Portuguese" : "English";
        var marcas = portugues ? "né, viu, aí, hein, sabe, realmente, não é mesmo?" : "right?, okay, really, huh, isn't it?";

        // Só proibir não bastou: em frase curta o modelo não tinha outro jeito e punha "realmente" ("Eles realmente querem
        // vir?", "Estou realmente feliz, sim."). Com os exemplos, "Será que eles querem vir?" e "Será que isso é se exibir?".
        var exemplos = portugues
            ? "Good ways to make it longer: the subject pronoun ('Estou feliz.' -> 'Eu estou feliz.'), 'será que' in a yes/no " +
              "question ('Eles querem vir?' -> 'Será que eles querem vir?'), a word the situation already implies ('vir' -> " +
              "'vir junto', 'ir' -> 'ir com a gente'), the longer form of a word ('logo' -> 'mais tarde'). Never use 'realmente', " +
              "'muito', 'mesmo', 'de verdade', 'sim' or a question tag at the end. "
            : "Good ways to make it longer: the full form instead of the contraction ('I'm happy.' -> 'I am happy.'), a word the " +
              "situation already implies ('come' -> 'come along'). Never use 'really', 'very', 'indeed' or a question tag at the end. ";
        var ator = portugues ? "a Brazilian actor would naturally say it in a dubbed TV show" : "an actor would naturally say it in an English dub";

        // Medido no Malcolm (30 falas curtas): pedir caracteres fazia o modelo passar do tamanho e mudar o sentido; pedir
        // "só inserir" punha muleta no meio ("Estou, então, feliz, sabe?"); sem proibir, quase toda fala começava com "Olha".
        // Com muleta no fim permitida, saíam "Eles realmente querem vir, né?" e "tudo em mim é bem diferente, viu.", que o
        // usuário ouviu como fala estranha: agora são proibidas, e a fala cresce só pela forma mais completa.
        var sistema =
            $"You adapt a {idioma} translation for DUBBING. The actor on screen takes longer to say this line than the " +
            $"translation takes, so rewrite it a little longer: use between {pedido.MinimoPalavrasNovas} and " +
            $"{pedido.MaximoPalavrasNovas} more words than the translation. Say exactly the same thing, the way {ator}: the " +
            "subject pronoun when the language allows it, complete forms instead of short ones. Never add tags or " +
            $"intensifiers ({marcas}). Do not start the line with an interjection unless the original starts with one. " +
            "Keep every important word of the translation and keep the line unfinished if it is unfinished (it is one part of a " +
            "longer sentence). Never add facts, names, places, opinions, feelings or details that are not in the original line, " +
            "never add a new sentence, never put fillers in the middle of a phrase, never repeat a word, never abbreviate. " +
            exemplos + "Answer only the JSON.";
        var usuario = JsonSerializer.Serialize(
            new
            {
                original = pedido.Original, translation = pedido.Traducao, min_more_words = pedido.MinimoPalavrasNovas,
                max_more_words = pedido.MaximoPalavrasNovas,
            },
            Json);
        var resposta = await ollama.ConversarAsync(
            _opcoes.ModeloDublagem,
            [new MensagemChat("system", sistema), new MensagemChat("user", usuario)],
            EsquemaLonga,
            maxTokens: 400,
            cancellationToken).ConfigureAwait(false);
        try
        {
            var longa = SemContagem(JsonSerializer.Deserialize<RespostaLonga>(resposta, Json)?.Longa);
            return string.IsNullOrWhiteSpace(longa) ? pedido.Traducao : longa;
        }
        catch (JsonException)
        {
            return pedido.Traducao;
        }
    }

    public async Task<IReadOnlyList<string>?> FalarAsync(PedidoFalado pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (Idiomas.Normalizar(pedido.Destino) != Idiomas.Portugues || pedido.Traducoes.Count == 0
            || pedido.Traducoes.Count != pedido.Originais.Count)
        {
            return null;
        }

        // Medido no Malcolm (10 min) contra a dublagem profissional da mídia: pedir para reescrever "como um estúdio de
        // dublagem" deixava tudo coloquial demais (112 marcas faladas contra 43 da profissional), encurtava e trocava
        // sentido ("Beneath me." → "Lá embaixo."); "mexendo o mínimo", 57 marcas faladas e 7 formais (profissional 13,
        // tradução 42), com o chrF contra a profissional igual (45,7 contra 46,0).
        const string sistema =
            "You adapt the Brazilian Portuguese translation of a TV scene for DUBBING. You get the lines of one scene in " +
            "order, each with the English original and its current translation. Make each translation sound like everyday " +
            "spoken Brazilian Portuguese, as a Brazilian dubbing studio writes it, CHANGING AS LITTLE AS POSSIBLE: replace " +
            "written or formal forms with the spoken ones (\"Olá\" -> \"Oi\", \"está\" -> \"tá\", \"estou\" -> \"tô\", " +
            "\"para\" -> \"pra\", \"nós vamos\" -> \"a gente vai\", \"Como está a escola?\" -> \"E a escola?\", " +
            "\"Não poderei ir\" -> \"Não vou poder ir\", \"conosco\" -> \"com a gente\", \"De qualquer forma\" -> " +
            "\"Enfim\"), and drop stiff words that nobody says (\"apenas\" -> \"só\", \"solicitou\" -> \"pediu\"). Keep " +
            "the meaning, the words that carry it and about the same length as the current translation (it must fit the " +
            "actor's mouth). Keep names. Keep every line separate and in the same order. Never add words that are not " +
            "needed: no \"né\", \"viu\", \"sabe\", \"tá?\", \"cara\", \"não\" at the end, no \"realmente\" or " +
            "\"mesmo\". If a line already sounds spoken, return it unchanged. When a word depends on the gender of the " +
            "person spoken to and the scene does not tell it, keep the form with \"(a)\". Answer only the JSON.";
        var intencoes = pedido.Intencoes is { } li && li.Count == pedido.Originais.Count && li.Any(x => x is not null) ? li : null;
        // Só a fala com intenção leva o campo "intent": a cena sem intenção vai exatamente como antes.
        var linhas = pedido.Originais.Select((o, i) =>
        {
            var linha = new Dictionary<string, object> { ["n"] = i + 1, ["original"] = o.Trim(), ["traducao"] = pedido.Traducoes[i].Trim() };
            if (intencoes?[i] is { } it)
            {
                linha["intent"] = DescreverIntencao(it);
            }

            return linha;
        }).ToList();
        var usuario = JsonSerializer.Serialize(
            new { lines = linhas, answer_with = $"{linhas.Count} lines in 'dublagem', one per line, in order" }, Json);
        var instrucao = intencoes is null ? sistema : sistema + InstrucaoIntencao;
        var esquema = JsonDocument.Parse($$$"""
            {"type":"object","properties":{"dublagem":{"type":"array","items":{"type":"string"},"minItems":{{{linhas.Count}}},"maxItems":{{{linhas.Count}}}}},"required":["dublagem"]}
            """).RootElement.Clone();
        var resposta = await ollama.ConversarAsync(
            _opcoes.ModeloDublagem,
            [new MensagemChat("system", instrucao), new MensagemChat("user", usuario)],
            esquema,
            maxTokens: 200 + (120 * linhas.Count),
            cancellationToken).ConfigureAwait(false);
        try
        {
            var falas = JsonSerializer.Deserialize<RespostaFalado>(resposta, Json)?.Dublagem;
            return falas is { Count: > 0 } && falas.Count == pedido.Traducoes.Count ? falas : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Acrescentado ao pedido do jeito falado só quando alguma fala da cena tem intenção não literal (cena sem ela vai com
    /// o pedido de antes, igual): a fala irônica pode mudar mais para o tom chegar ao português.
    /// </summary>
    internal const string InstrucaoIntencao =
        " Some lines have an \"intent\" read from the scene (irony, sarcasm, mockery or provocation, with how sure it is): " +
        "the speaker does not mean those words literally. For those lines only, keep that intent clear in Portuguese, the " +
        "way a Brazilian dubbing studio writes a sarcastic or ironic line: keep or choose the words that carry the irony, " +
        "never turn it into a sincere statement, never explain the irony, never write the intent or any note in the line " +
        "(no \"(ironia)\", no brackets), never add words that are not needed. You may change those lines more than the " +
        "others, keeping the meaning and about the same length.";

    /// <summary>"sarcasm (sure: 0.82)": o tipo em inglês e a chance de não literal, para o pedido do jeito falado.</summary>
    internal static string DescreverIntencao(IntencaoTexto intencao) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{intencao.Tipo switch
        {
            IntencaoPragmatica.Ironia => "irony",
            IntencaoPragmatica.Sarcasmo => "sarcasm",
            IntencaoPragmatica.Deboche => "mockery",
            IntencaoPragmatica.Provocacao => "provocation",
            var t => t.ToString().ToLowerInvariant(),
        }} (sure: {intencao.ChanceNaoLiteral:0.00})");

    public async Task<IReadOnlyList<string>?> DividirAsync(PedidoDividir pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var idioma = Idiomas.Normalizar(pedido.Destino) == Idiomas.Portugues ? "Brazilian Portuguese" : "English";
        var sistema =
            $"An original sentence was spoken in {pedido.PartesOriginal.Count} parts, with pauses between them. Split its " +
            $"{idioma} translation into exactly {pedido.PartesOriginal.Count} consecutive parts, so that each part matches the " +
            "meaning of the original part with the same number. Use every word of the translation exactly once, in the same " +
            "order, without adding, removing or changing any word; only choose where to cut. Answer only the JSON.";
        var usuario = JsonSerializer.Serialize(new { original_parts = pedido.PartesOriginal, translation = pedido.Traducao }, Json);
        var resposta = await ollama.ConversarAsync(
            _opcoes.ModeloDublagem,
            [new MensagemChat("system", sistema), new MensagemChat("user", usuario)],
            EsquemaPartes,
            maxTokens: 800,
            cancellationToken).ConfigureAwait(false);
        try
        {
            return JsonSerializer.Deserialize<RespostaPartes>(resposta, Json)?.Partes;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Emoções possíveis, as mesmas do treino do adaptador de emoção do OmniVoice (scripts/treino/emocao/etiquetar.py).
    /// </summary>
    internal static readonly string[] Emocoes = ["neutral", "happy", "sad", "angry", "scared", "surprised"];

    /// <summary>Entregas possíveis (como a fala foi dita), as mesmas do treino.</summary>
    internal static readonly string[] Entregas = ["normal", "shouting", "whisper"];

    /// <summary>
    /// Instrução da etiqueta de emoção. É a mesma de scripts/treino/emocao/etiquetar.py, com que as falas do treino foram
    /// etiquetadas: mudar uma exige mudar a outra e treinar de novo.
    /// </summary>
    internal const string InstrucaoEmocao =
        "You label how each line of a film or TV dialogue is acted, for dubbing it into another language. The user sends " +
        "JSON with numbered lines (\"falas\") and a few lines before and after for context. Each numbered line has its text " +
        "and measurements of how the actor said it: \"volume_db\" and \"tom_st\" are the loudness (dB) and pitch " +
        "(semitones) relative to the same actor's usual voice, \"ritmo\" is the speed relative to normal speech (1 = " +
        "normal); null means not measured. For each numbered line choose \"emocao\": neutral, happy, sad, angry, scared or " +
        "surprised; and \"entrega\": normal, shouting or whisper. The mix is compressed, so loudness varies little: use " +
        "shouting only when the words are a yell and the volume is above the actor's usual (+2 dB or more) or the pitch is " +
        "clearly higher; whisper only when the words fit and it is clearly quieter (-4 dB or less). Most lines of a " +
        "conversation are neutral and normal: choose another emotion only when the words, " +
        "the context or the measurements show it. Reply only with JSON: {\"falas\": [{\"n\": 1, \"emocao\": \"...\", " +
        "\"entrega\": \"...\"}, ...]} with one item per numbered line.";

    private static readonly JsonElement EsquemaEmocao = JsonDocument.Parse("""
        {"type":"object","properties":{"falas":{"type":"array","items":{"type":"object","properties":{"n":{"type":"integer"},"emocao":{"type":"string","enum":["neutral","happy","sad","angry","scared","surprised"]},"entrega":{"type":"string","enum":["normal","shouting","whisper"]}},"required":["n","emocao","entrega"]}}},"required":["falas"]}
        """).RootElement.Clone();

    public async Task<IReadOnlyList<EmocaoFala?>?> EmocoesAsync(PedidoEmocao pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (pedido.Falas.Count == 0)
        {
            return null;
        }

        var usuario = JsonSerializer.Serialize(
            new
            {
                antes = pedido.Antes,
                falas = pedido.Falas.Select((f, i) => new { n = i + 1, texto = f.Texto, volume_db = f.VolumeDb, tom_st = f.TomSemitons, ritmo = f.Ritmo }),
                depois = pedido.Depois,
            },
            Json);
        var resposta = await ollama.ConversarAsync(
            _opcoes.ModeloDublagem,
            [new MensagemChat("system", InstrucaoEmocao), new MensagemChat("user", usuario)],
            EsquemaEmocao,
            maxTokens: 100 + (40 * pedido.Falas.Count),
            cancellationToken).ConfigureAwait(false);
        return LerEmocoes(resposta, pedido.Falas.Count);
    }

    /// <summary>Etiquetas da resposta do modelo, na ordem das falas; item fora do esquema fica nulo.</summary>
    internal static IReadOnlyList<EmocaoFala?>? LerEmocoes(string resposta, int quantas)
    {
        try
        {
            var itens = JsonSerializer.Deserialize<RespostaEmocao>(resposta, Json)?.Falas;
            if (itens is null)
            {
                return null;
            }

            var saida = new EmocaoFala?[quantas];
            foreach (var item in itens)
            {
                if (item.N is >= 1 && item.N <= quantas && Emocoes.Contains(item.Emocao) && Entregas.Contains(item.Entrega))
                {
                    saida[item.N - 1] = new EmocaoFala(item.Emocao!, item.Entrega!);
                }
            }

            return saida;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Instrução para conferir o sentido da fala dublada (avaliação da dublagem; só texto).</summary>
    internal const string InstrucaoSentido =
        "You check a film dub. Given an original line and the line that was dubbed in another language, decide whether the " +
        "dubbed line keeps the meaning and intent of the original: the same speech act (question, order, insult, joke...) " +
        "and the same content. It may be shorter, colloquial or drop filler words. It fails if it says something " +
        "different, asks a different question, inverts the meaning or loses the main point. " +
        "Reply only JSON: {\"same_meaning\": true|false, \"reason\": \"<a few words>\"}.";

    private static readonly JsonElement EsquemaConferirSentido = JsonDocument.Parse("""
        {"type":"object","properties":{"same_meaning":{"type":"boolean"},"reason":{"type":"string"}},"required":["same_meaning","reason"]}
        """).RootElement.Clone();

    public async Task<bool?> ConferirSentidoAsync(PedidoSentido pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var usuario = JsonSerializer.Serialize(
            new { original_language = pedido.Origem, original = pedido.Original, dub_language = pedido.Destino, dub = pedido.Texto }, Json);
        var resposta = await ollama.ConversarAsync(
            _opcoes.ModeloDublagem,
            [new MensagemChat("system", InstrucaoSentido), new MensagemChat("user", usuario)],
            EsquemaConferirSentido,
            maxTokens: 80,
            cancellationToken).ConfigureAwait(false);
        return LerSentido(resposta);
    }

    /// <summary>"same_meaning" da resposta; nulo se ela não se lê.</summary>
    internal static bool? LerSentido(string? resposta)
    {
        if (string.IsNullOrWhiteSpace(resposta))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(resposta);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("same_meaning", out var v)
                && v.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? v.GetBoolean()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public Task DescarregarAsync(CancellationToken cancellationToken) => ollama.DescarregarAsync(_opcoes.ModeloDublagem, cancellationToken);

    /// <summary>
    /// Tira a contagem de caracteres que o modelo às vezes põe no fim ("... este estágio. (71)": 4 de 80 falas encurtadas
    /// no Malcolm; "... de tudo. (67 characters)" no Thunderbolts, 2026-12-10), que a voz leria.
    /// </summary>
    internal static string? SemContagem(string? texto) =>
        texto is null ? null : System.Text.RegularExpressions.Regex.Replace(texto, @"\s*[(\[]\d+(\s*(characters?|caracteres|chars?))?[)\]]\s*$", string.Empty).Trim();

    private sealed record Resposta(string? Curta);

    private sealed record RespostaOpcoes(IReadOnlyList<string>? Curtas);

    private sealed record RespostaNatural(string? Fala);

    private sealed record RespostaLonga(string? Longa);

    private sealed record RespostaSentido([property: System.Text.Json.Serialization.JsonPropertyName("acao_igual")] bool? AcaoIgual);

    private sealed record RespostaPartes(IReadOnlyList<string>? Partes);

    private sealed record RespostaFalado(IReadOnlyList<string>? Dublagem);

    private sealed record RespostaEmocao(IReadOnlyList<ItemEmocao>? Falas);

    private sealed record ItemEmocao(int N, string? Emocao, string? Entrega);
}
