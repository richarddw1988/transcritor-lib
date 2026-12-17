using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Transcritor.Core;
using Transcritor.Core.Contratos;

namespace Transcritor.Dublagem;

/// <summary>
/// Notas de 0 a 10 de uma fala dublada a partir das medidas locais (<see cref="MedidasFala"/>), e o que é problema grave.
/// Os limites abaixo são o ponto de partida; a calibração com a escuta do usuário (docs/modelos.md, "Avaliação automática
/// da dublagem") é que diz se valem. Nenhuma nota aqui é de emoção: variação de tom e de volume entra em entonação,
/// intensidade e monotonia, nunca em emoção (pedido do usuário, 2026-11-29).
/// </summary>
internal static partial class CriterioAvaliacao
{
    /// <summary>Muda com qualquer limite abaixo; entra no identificador do resultado (o que foi calibrado).</summary>
    internal const int Versao = 13;

    /// <summary>UTMOS (1 a 5) que vale 0 e que vale 10: nota = (UTMOS − 1) × 2,5; 8 = UTMOS 4,2.</summary>
    internal const double UtmosZero = 1, UtmosDez = 5;

    /// <summary>
    /// Voz com menos que isto (s) não tem entonação, intensidade nem monotonia medidas: o tom de uma fala curta ("Ei!")
    /// quase não varia, em nenhum idioma.
    /// </summary>
    internal const double VozMinimaProsodia = 0.8;

    /// <summary>
    /// A faixa de tom esperada na dublada é esta fração da do ator, entre <see cref="TomAlvoMinimo"/> e
    /// <see cref="TomAlvoMaximo"/> semitons: português e inglês sobem e descem a voz de jeitos diferentes, então a
    /// dublada só perde nota quando varia bem menos que o ator, nunca por variar diferente.
    /// </summary>
    internal const double FracaoDoAtor = 0.6;

    /// <summary>Faixa de tom esperada (semitons): limites, e o valor sem a medida do ator.</summary>
    internal const double TomAlvoMinimo = 2.5, TomAlvoMaximo = 8, TomSemAtor = 4;

    /// <summary>Faixa de intensidade esperada (dB): limites, e o valor sem a medida do ator.</summary>
    internal const double IntensidadeAlvoMinimo = 3, IntensidadeAlvoMaximo = 10, IntensidadeSemAtor = 5;

    /// <summary>Faixa de tom da própria fala (semitons) que vale 0 (monótona) e 10 em "sem monotonia".</summary>
    internal const double Monotona = 1, Viva = 3;

    /// <summary>Sílabas por segundo de voz aceitas sem perder nota (português falado: ~4 a 7).</summary>
    internal const double SilabasMinimas = 3.5, SilabasMaximas = 7.5;

    /// <summary>Aceleração aplicada pelo encaixe a partir da qual a fala perde nota de ritmo, e a partir da qual é grave.</summary>
    internal const double AceleracaoLimite = 1.15, AceleracaoGrave = 1.4;

    /// <summary>Pausa interna (s) aceita sempre, e quanto a pausa pode passar da que o ator fez.</summary>
    internal const double PausaAceita = 0.7, PausaFolga = 0.4;

    /// <summary>
    /// Concordância (chrF, 0 a 1) entre o que o Whisper ouviu na voz e o texto: a que vale 10, a que vale 0, e abaixo da qual
    /// a voz não diz o texto (grave).
    /// </summary>
    internal const double ConcordanciaDez = 0.9, ConcordanciaZero = 0.4, ConcordanciaGrave = 0.5;

    /// <summary>Chance mínima de mulher (ou de homem) para o gênero contar como certo de um lado e trocado do outro.</summary>
    internal const double GeneroCerto = 0.75;

    /// <summary>Semelhança de timbre (ECAPA) com as outras falas do personagem abaixo da qual a voz mudou de pessoa.</summary>
    internal const double TimbreMinimo = 0.45;

    /// <summary>Notas da fala. <paramref name="emocao"/> só vem de um modelo de emoção validado; nula = não avaliada.</summary>
    internal static NotasFala Notas(FalaDublada fala, MedidasFala m, double? emocao)
    {
        ArgumentNullException.ThrowIfNull(fala);
        ArgumentNullException.ThrowIfNull(m);
        var problemas = new List<string>();
        var grave = false;
        void Grave(string p)
        {
            grave = true;
            problemas.Add(p);
        }

        var d = m.Dublada;
        var o = m.Original;
        double? naturalidade = d?.Utmos is { } u ? Nota((u - UtmosZero) / (UtmosDez - UtmosZero) * 10) : null;
        if (d is not null && d.VozSegundos <= 0)
        {
            Grave("sem voz no tempo da fala");
        }
        else if (naturalidade < 6)
        {
            problemas.Add($"voz pouco natural (UTMOS {F(d!.Utmos!.Value)})");
        }

        double? entonacao = null, intensidade = null, semMonotonia = null;
        if (d is { VozSegundos: >= VozMinimaProsodia })
        {
            if (d.TomFaixa is { } faixa)
            {
                var alvo = Alvo(o?.TomFaixa, TomAlvoMinimo, TomAlvoMaximo, TomSemAtor);
                entonacao = Nota(10 * faixa / alvo);
                semMonotonia = Nota((faixa - Monotona) / (Viva - Monotona) * 10);
                if (semMonotonia < 5)
                {
                    problemas.Add($"entonação monótona ({F(faixa)} semitons)");
                }
                else if (entonacao < 6)
                {
                    problemas.Add($"entonação bem mais plana que a do ator ({F(faixa)} contra {F(o?.TomFaixa ?? 0)} semitons)");
                }
            }

            if (d.IntensidadeFaixa is { } variacao)
            {
                var alvo = Alvo(o?.IntensidadeFaixa, IntensidadeAlvoMinimo, IntensidadeAlvoMaximo, IntensidadeSemAtor);
                intensidade = Nota(10 * variacao / alvo);
                if (intensidade < 6)
                {
                    problemas.Add($"intensidade sem variação ({F(variacao)} dB contra {F(o?.IntensidadeFaixa ?? 0)} dB do ator)");
                }
            }
        }

        var ritmo = Ritmo(fala, m, problemas);
        if (fala.Aceleracao >= AceleracaoGrave)
        {
            Grave($"fala acelerada {F(fala.Aceleracao)}× para caber no tempo");
        }

        if (fala.Cortada)
        {
            Grave("fala cortada no fim");
        }

        // Aviso, não grave: a escuta ainda não disse quanto ele pesa. Grito acaba de golpe também na boca do ator.
        if (m.QuedaFinal < VozGerada.QuedaSeca && !fala.Texto.TrimEnd().EndsWith('!'))
        {
            problemas.Add($"fim seco (a voz some em {F(m.QuedaFinal.Value)} ms)");
        }

        double? fidelidade = null;
        if (m.Concordancia is { } c)
        {
            fidelidade = Nota((c - ConcordanciaZero) / (ConcordanciaDez - ConcordanciaZero) * 10);
            if (c < ConcordanciaGrave)
            {
                Grave($"a voz não diz o texto (ouvido: \"{m.Transcrito}\")");
            }
            else if (fidelidade < 6)
            {
                problemas.Add($"palavras engolidas ou trocadas (ouvido: \"{m.Transcrito}\")");
            }
        }

        if (m.Transcrito is { } ouvido && AcentoTrocado(ouvido, fala.Texto) is { } troca)
        {
            fidelidade = Math.Min(fidelidade ?? AcentoTrocadoNota, AcentoTrocadoNota);
            Grave($"palavra com a sílaba forte trocada (ouvido: \"{troca.Ouvida}\", texto: \"{troca.Escrita}\")");
        }

        if (m.Transcrito is { } ouvidoTexto)
        {
            if (PalavraAntes(ouvidoTexto, fala.Texto) is { } antes)
            {
                fidelidade = Math.Min(fidelidade ?? PalavraAntesNota, PalavraAntesNota);
                Grave($"som a mais antes da fala (ouvido: \"{antes}\")");
            }

            if (PalavraDepois(ouvidoTexto, fala.Texto) is { } depois)
            {
                fidelidade = Math.Min(fidelidade ?? PalavraAntesNota, PalavraAntesNota);
                Grave($"som a mais depois da fala (ouvido: \"{depois}\")");
            }

            var vazadas = VazamentoReferencia(ouvidoTexto, fala.Texto);
            if (vazadas.Count > 0)
            {
                fidelidade = Math.Min(fidelidade ?? 2, 2);
                Grave($"a voz falou o texto da amostra de referência (\"{string.Join(' ', vazadas)}\")");
            }

            if (FimNaoOuvido(ouvidoTexto, fala.Texto) is { } ultima)
            {
                Grave($"fim cortado: a última palavra (\"{ultima}\") não foi ouvida");
            }
        }

        // Sem transcrição, o sentido conferido no texto não basta para dar nota: a voz pode não dizer o texto.
        if (m.SentidoIgual == false)
        {
            fidelidade = Math.Min(fidelidade ?? 2, 2);
            Grave("o texto dublado não tem o sentido do original");
        }

        if (m.MulherDublada is { } md && m.MulherOriginal is { } mo
            && ((md >= GeneroCerto && mo <= 1 - GeneroCerto) || (md <= 1 - GeneroCerto && mo >= GeneroCerto)))
        {
            Grave(md > mo ? "voz de mulher numa fala de homem" : "voz de homem numa fala de mulher");
        }

        if (m.Timbre < TimbreMinimo)
        {
            Grave($"timbre diferente das outras falas do personagem (semelhança {F(m.Timbre.Value)})");
        }

        var medidas = new[] { naturalidade, entonacao, intensidade, ritmo, semMonotonia, fidelidade }.Where(n => n is not null).ToList();
        return new NotasFala
        {
            Naturalidade = naturalidade,
            Emocao = emocao is { } e ? Nota(e) : null,
            Entonacao = entonacao,
            Intensidade = intensidade,
            Ritmo = ritmo,
            Enfase = null,
            SemMonotonia = semMonotonia,
            Fidelidade = fidelidade,
            Geral = medidas.Count == 0 ? null : Math.Round(medidas.Average(n => n!.Value), 1),
            ProblemaGrave = grave,
            Problemas = problemas,
            Medidas = m,
        };
    }

    /// <summary>
    /// Ritmo, pausas e fluidez: começa em 10 e perde pela velocidade fora do normal do português, pela aceleração aplicada
    /// no encaixe e por pausa interna bem maior que a do ator. Nulo sem voz medida.
    /// </summary>
    private static double? Ritmo(FalaDublada fala, MedidasFala m, List<string> problemas)
    {
        if (m.Dublada is not { VozSegundos: > 0 } d)
        {
            return null;
        }

        var nota = 10.0;
        if (m.SilabasPorSegundo is { } s && d.VozSegundos >= VozMinimaProsodia)
        {
            if (s > SilabasMaximas)
            {
                nota -= (s - SilabasMaximas) * 3;
                problemas.Add($"fala rápida demais ({F(s)} sílabas/s)");
            }
            else if (s < SilabasMinimas)
            {
                nota -= (SilabasMinimas - s) * 3;
                problemas.Add($"fala lenta demais ({F(s)} sílabas/s)");
            }
        }

        if (fala.Aceleracao > AceleracaoLimite)
        {
            nota -= (fala.Aceleracao - AceleracaoLimite) * 20;
            if (fala.Aceleracao < AceleracaoGrave)
            {
                problemas.Add($"fala acelerada {F(fala.Aceleracao)}×");
            }
        }

        var limite = Math.Max(PausaAceita, (m.Original?.PausaMaior ?? 0) + PausaFolga);
        if (d.PausaMaior is { } p && p > limite)
        {
            nota -= (p - limite) * 5;
            problemas.Add($"pausa de {F(p)} s no meio da fala");
        }

        return Nota(nota);
    }

    private static double Alvo(double? doAtor, double minimo, double maximo, double semAtor) =>
        doAtor is { } a ? Math.Clamp(a * FracaoDoAtor, minimo, maximo) : semAtor;

    private static double Nota(double v) => Math.Round(Math.Clamp(v, 0, 10), 1);

    private static string F(double v) => v.ToString("0.0#", CultureInfo.GetCultureInfo("pt-BR"));

    /// <summary>Sílabas de um texto em português, pelos grupos de vogais (ditongos contam uma; aproximado).</summary>
    internal static int Silabas(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        return GruposVogais().Count(texto.ToLowerInvariant());
    }

    /// <summary>
    /// Quanto o que o Whisper ouviu bate com o texto (<see cref="Chrf"/>), sem contar o que não é erro da voz: as formas
    /// faladas que o Whisper escreve por extenso ("tá" → "está", "pra" → "para") e os nomes próprios, que ele escreve de
    /// outro jeito (na v21 do Malcolm: "Elizabeth" → "Elisabeto", "Annette" → "a NET", "Huge Mart" → "Udmart"). Nome é a
    /// palavra com maiúscula fora do começo da frase, nos dois textos. Também não conta a grafia de um mesmo som
    /// (<see cref="Som"/>: "Kwai" e "Quai", "kryptoniano" e "Kriptoniano"), o título que o Whisper escreve todo com
    /// maiúsculas ("Os Homens Pelas Cabeças") nem a interjeição escrita de outro jeito ("Ah." e "Hã?").
    /// </summary>
    internal static double Concordancia(string ouvido, string texto)
    {
        ArgumentNullException.ThrowIfNull(ouvido);
        ArgumentNullException.ThrowIfNull(texto);
        var (o, t) = (Som(Normalizar(ouvido, true)), Som(Normalizar(texto, true)));
        var escrita = Chrf(Normalizar(ouvido, false), Normalizar(texto, false));
        if (Interjeicoes.Contains(o) && Interjeicoes.Contains(t))
        {
            return 1;
        }

        // Palavra de até 4 letras cabe por acaso dentro de outra fala ("Bom dia" tem o "ondi" de "Onde"): só vale inteira.
        string Junto(string s) => s.Replace(" ", string.Empty, StringComparison.Ordinal);
        return Junto(t).Length > 4 || Junto(o) == Junto(t) ? Math.Max(escrita, Chrf(o, t)) : escrita;

        static string Normalizar(string t, bool comNomes)
        {
            var palavras = new List<string>();
            var inicioFrase = true;
            foreach (var bruta in t.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var palavra = SemPontuacao().Replace(bruta, string.Empty);
                var nome = !inicioFrase && palavra.Length > 0 && char.IsUpper(palavra[0]);
                inicioFrase = bruta.EndsWith('.') || bruta.EndsWith('!') || bruta.EndsWith('?') || bruta.EndsWith('…');
                if (palavra.Length == 0 || (nome && !comNomes))
                {
                    continue;
                }

                var minuscula = palavra.ToLowerInvariant();
                palavras.Add(Faladas.TryGetValue(minuscula, out var extenso) ? extenso : minuscula);
            }

            return string.Join(' ', palavras);
        }
    }

    /// <summary>
    /// Concordância com o original à mão: a fala que não foi traduzida (nome ou palavra de outra língua: "Kwai.", "Mitig,", no
    /// Derry) o Whisper escreve como a palavra portuguesa mais perto ("Quais?", "Me Tchig."), e o chrF a reprovava. Nela vale a
    /// distância de letras pelo som, quando pelo menos <see cref="SomEstrangeiro"/> bate.
    /// </summary>
    internal static double Concordancia(string ouvido, string texto, string original)
    {
        var c = Concordancia(ouvido, texto);
        string Junto(string s) => string.Concat(PalavrasSemAcento(s));
        if (Junto(original) != Junto(texto))
        {
            return c;
        }

        var (o, t) = (Som(ouvido).Replace(" ", string.Empty, StringComparison.Ordinal), Som(texto).Replace(" ", string.Empty, StringComparison.Ordinal));
        var som = t.Length == 0 ? 0 : 1 - (Distancia(o, t) / (double)Math.Max(o.Length, t.Length));
        return som >= SomEstrangeiro ? Math.Max(c, som) : c;

        static int Distancia(string a, string b)
        {
            var linha = Enumerable.Range(0, b.Length + 1).ToArray();
            for (var i = 1; i <= a.Length; i++)
            {
                var diagonal = linha[0];
                linha[0] = i;
                for (var j = 1; j <= b.Length; j++)
                {
                    (diagonal, linha[j]) = (linha[j], Math.Min(Math.Min(linha[j] + 1, linha[j - 1] + 1), diagonal + (a[i - 1] == b[j - 1] ? 0 : 1)));
                }
            }

            return linha[b.Length];
        }
    }

    /// <summary>Quanto do som (0 a 1) precisa bater na fala que não foi traduzida.</summary>
    internal const double SomEstrangeiro = 0.6;

    /// <summary>Interjeições de uma sílaba, já pelo som (<see cref="Som"/>): entre elas a grafia do Whisper é sorte.</summary>
    private static readonly HashSet<string> Interjeicoes = new(StringComparer.Ordinal) { "a", "an", "e", "en", "i", "n", "o", "u", "un", "on" };

    /// <summary>
    /// O texto pelo som aproximado do português, sem acento: "k", "qu" e "c" iguais, "w" = "u", "y" = "i", "h" mudo, letra
    /// dobrada uma vez, "m" no fim = "n", e "o"/"e" no fim da palavra = "u"/"i". O acento trocado é de <see cref="AcentoTrocado"/>.
    /// </summary>
    internal static string Som(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        return string.Join(' ', texto.ToLowerInvariant().Replace("ã", "an", StringComparison.Ordinal).Replace("ç", "ss", StringComparison.Ordinal)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Palavra).Where(p => p.Length > 0));

        static string Palavra(string bruta)
        {
            var p = string.Concat(PalavrasSemAcento(bruta));
            p = QuE().Replace(p, "k").Replace("qu", "ku", StringComparison.Ordinal).Replace("ch", "x", StringComparison.Ordinal)
                .Replace("ph", "f", StringComparison.Ordinal);
            p = CSuave().Replace(p, "s").Replace('c', 'k').Replace('w', 'u').Replace('y', 'i');
            p = HMudo().Replace(p, string.Empty);
            p = Dobrada().Replace(p, "$1");
            if (p.EndsWith('m'))
            {
                p = p[..^1] + "n";
            }

            return p.Length < 2 ? (p == "o" ? "u" : p) : p[^1] switch { 'o' => p[..^1] + "u", 'e' => p[..^1] + "i", _ => p };
        }
    }

    [GeneratedRegex("qu(?=[ei])")]
    private static partial Regex QuE();

    [GeneratedRegex("c(?=[ei])")]
    private static partial Regex CSuave();

    [GeneratedRegex("(?<![ln])h")]
    private static partial Regex HMudo();

    [GeneratedRegex(@"(.)\1+")]
    private static partial Regex Dobrada();

    /// <summary>Palavra mais curta que isto (letras) não entra em <see cref="AcentoTrocado"/>: "e"/"é", "esta"/"está".</summary>
    internal const int AcentoTrocadoLetras = 6;

    /// <summary>Fidelidade máxima da fala com palavra de sílaba forte trocada (<see cref="AcentoTrocado"/>).</summary>
    internal const double AcentoTrocadoNota = 4;

    /// <summary>
    /// Palavra que o Whisper ouviu na voz dublada igual a uma do texto a menos do acento ("delegácia" no lugar de
    /// "delegacia"): o chrF quase não cai (uma letra) e a fidelidade ficava 10, mas a voz pôs a força na sílaba errada
    /// (v34 do Malcolm, 3:05: o usuário ouviu "deledegácia"). Nas 12 dublagens do Malcolm guardadas (2026-12-04) só
    /// aparecem esta e "ultrapássemos" (7:41), as duas palavras que não existem, nenhuma troca de homógrafo; palavras
    /// curtas ficam de fora (<see cref="AcentoTrocadoLetras"/>), onde o acento muda a palavra ("esta"/"está").
    /// </summary>
    /// <returns>A primeira troca achada, ou nulo.</returns>
    internal static (string Ouvida, string Escrita)? AcentoTrocado(string ouvido, string texto)
    {
        ArgumentNullException.ThrowIfNull(ouvido);
        ArgumentNullException.ThrowIfNull(texto);
        var escritas = Palavras(texto);
        var porBase = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var w in escritas)
        {
            porBase.TryAdd(SemAcento(w), w);
        }

        foreach (var w in Palavras(ouvido))
        {
            if (w.Length >= AcentoTrocadoLetras && !escritas.Contains(w) && porBase.TryGetValue(SemAcento(w), out var escrita)
                && !MesmaForte(w, escrita))
            {
                return (w, escrita);
            }
        }

        return null;

        // "colôno" para "colono" (Derry, 2:12): o acento que o Whisper pôs está na sílaba que já é a forte.
        static bool MesmaForte(string ouvida, string escrita)
        {
            if (escrita.Length != ouvida.Length || SemAcento(escrita) != escrita)
            {
                return false;
            }

            var vogais = Enumerable.Range(0, escrita.Length).Where(k => "aeiou".Contains(escrita[k], StringComparison.Ordinal)).ToList();
            var paroxitona = ParoxitonaSemAcento().IsMatch(escrita);
            var acentuadas = Enumerable.Range(0, ouvida.Length).Where(k => ouvida[k] != escrita[k]).ToList();
            return vogais.Count >= 2 && acentuadas.Count == 1 && acentuadas[0] == vogais[paroxitona ? ^2 : ^1];
        }

        static HashSet<string> Palavras(string t) =>
            [.. SemPontuacao().Split(t.ToLowerInvariant().Normalize(NormalizationForm.FormC)).Where(p => p.Length > 0)];

        static string SemAcento(string p) =>
            string.Concat(p.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
    }

    [GeneratedRegex("(?:[aeo]s?|[ae]m|ens)$")]
    private static partial Regex ParoxitonaSemAcento();

    /// <summary>
    /// O que o Whisper ouviu sem o começo da fala seguinte, que entra no trecho quando as duas se cruzam ("Onde? Eu não vou."
    /// para "Onde?", com "Eu não vou dizer isso." logo em cima; Superman, 4:50). Só corta palavras iguais às da seguinte,
    /// depois das da própria fala.
    /// </summary>
    internal static string SemVizinha(string ouvido, string texto, string seguinte)
    {
        ArgumentNullException.ThrowIfNull(ouvido);
        ArgumentNullException.ThrowIfNull(texto);
        ArgumentNullException.ThrowIfNull(seguinte);
        var brutas = ouvido.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var proprias = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        var outra = PalavrasSemAcento(seguinte);
        for (var k = Math.Max(1, proprias); k < brutas.Length; k++)
        {
            var resto = PalavrasSemAcento(string.Join(' ', brutas[k..]));
            if (resto.Count > 0 && resto.Count <= outra.Count && resto.SequenceEqual(outra.Take(resto.Count)))
            {
                return string.Join(' ', brutas[..k]);
            }
        }

        return ouvido;
    }

    /// <summary>Fidelidade máxima da fala com uma palavra a mais no começo.</summary>
    internal const double PalavraAntesNota = 5;

    /// <summary>O que o Whisper põe por conta própria antes de uma fala inteira certa ("Nossa." → "A nossa.", "Não vou..." → "Eu não vou...").</summary>
    private static readonly HashSet<string> AntesSemErro = new(StringComparer.Ordinal) { "eu", "a", "o", "as", "os", "e", "ah", "ai", "oh" };

    /// <summary>
    /// Uma ou duas palavras que a voz disse antes da fala, quando todo o resto está certo: "Sou curandeira." saiu "Não sou
    /// curandeira" e "A raiz que fumava.", "e a raiz que fumava" (Derry, 9:22; a IA ouviu "Vandô" e "Zia"). O chrF dava 0,95 a
    /// 0,98 e a fala passava. A palavra que só o Whisper costuma completar (artigo, "eu", "é", interjeição) não conta, e o "e" solto
    /// também não: fica 1 fala em 100 no Derry e no Superman. Código com letras e números ("RKA4JL – Você vai...", Derry, 0:07) é crédito de legenda
    /// que o Whisper inventa, e a voz não disse.
    /// </summary>
    internal static string? PalavraAntes(string ouvido, string texto)
    {
        var (o, t) = (Ditas(ouvido), Ditas(texto));
        var sobra = o.Count - t.Count;
        return t.Count > 0 && sobra is 1 or 2 && o.Skip(sobra).SequenceEqual(t) && o.Take(sobra).Any(p => !AntesSemErro.Contains(p))
            && !o.Take(sobra).Any(p => p.Any(char.IsDigit) && p.Any(char.IsLetter))
            ? string.Join(' ', o.Take(sobra))
            : null;
    }

    /// <summary>
    /// Uma ou duas palavras que a voz disse depois da fala inteira: "Tá." saiu "Tá, quem..." (Derry, 0:31) e "Não foram muitas...",
    /// "Não foram muitas por" (Superman, 0:07). Em 9 dublagens de 10 min, marca 3 falas, e as três estavam erradas.
    /// </summary>
    internal static string? PalavraDepois(string ouvido, string texto)
    {
        var (o, t) = (Ditas(ouvido), Ditas(texto));
        var sobra = o.Count - t.Count;
        return t.Count > 0 && sobra is 1 or 2 && o.Take(t.Count).SequenceEqual(t) ? string.Join(' ', o.Skip(t.Count)) : null;
    }

    /// <summary>As mesmas palavras, ou escritas de outro jeito com o mesmo som: "Quino" e "Kino", "Kollu" e "Colu".</summary>
    internal static bool MesmoSom(string? ouvido, string texto)
    {
        static string Som(string t) => string.Concat(Ditas(t)).Replace("qui", "ki", StringComparison.Ordinal).Replace("que", "ke", StringComparison.Ordinal)
            .Replace("ca", "ka", StringComparison.Ordinal).Replace("co", "ko", StringComparison.Ordinal).Replace("cu", "ku", StringComparison.Ordinal)
            .Replace("ll", "l", StringComparison.Ordinal);
        return !string.IsNullOrWhiteSpace(ouvido) && Som(ouvido) == Som(texto);
    }

    /// <summary>Palavras sem acento, com a forma falada por extenso ("tá" → "está"), para comparar o ouvido com o texto.</summary>
    private static List<string> Ditas(string texto) => PalavrasSemAcento(string.Join(' ', texto.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(w => Faladas.GetValueOrDefault(SemPontuacao().Replace(w, string.Empty).ToLowerInvariant(), w))));

    /// <summary>Letras mínimas de uma palavra da amostra para contar como vazamento ("do", "a" e "é" não contam).</summary>
    internal const int VazamentoLetras = 4;

    /// <summary>
    /// Palavras da frase da amostra de voz (<see cref="Dublador.AmostraVoz"/>, o texto da referência clonada) que o Whisper
    /// ouviu na voz dublada e que não estão no texto da fala. O OmniVoice às vezes continua falando o texto da referência
    /// em vez do da fala, sobretudo no começo e quando a duração pedida sobra (testes da entonação, 2026-12-06: "Os
    /// materiais do curso, você vai mesmo colocar a sua mão…", "…opcionais do curso. E agora, desta vez…"). Conta como
    /// vazamento 2 palavras assim ou 1 nas 2 primeiras ou 2 últimas palavras ouvidas (onde o vazamento aparece);
    /// lista vazia = sem vazamento.
    /// </summary>
    internal static IReadOnlyList<string> VazamentoReferencia(string ouvido, string texto)
    {
        ArgumentNullException.ThrowIfNull(ouvido);
        ArgumentNullException.ThrowIfNull(texto);
        var amostra = PalavrasSemAcento(Dublador.AmostraVoz(Idiomas.Portugues) + " " + Dublador.AmostraVoz("en"))
            .Where(p => p.Length >= VazamentoLetras).ToHashSet(StringComparer.Ordinal);
        var escritas = PalavrasSemAcento(texto).ToHashSet(StringComparer.Ordinal);
        var ouvidas = PalavrasSemAcento(ouvido);
        var vazadas = Enumerable.Range(0, ouvidas.Count).Where(k => amostra.Contains(ouvidas[k]) && !escritas.Contains(ouvidas[k])).ToList();
        return vazadas.Count >= 2 || vazadas.Any(k => k < 2 || k >= ouvidas.Count - 2) ? [.. vazadas.Select(k => ouvidas[k])] : [];
    }

    /// <summary>
    /// A última palavra do texto (de 3 letras ou mais, sem número nem nome próprio) quando ela não está entre as 3 últimas
    /// ouvidas pelo Whisper (comparando sem acento as 4 primeiras letras, com as formas faladas por extenso): o fim da
    /// voz foi cortado ou engolido (escuta da v39: "cortou o louco", "cortou o que ele fala no final"). Nulo = ouvida.
    /// </summary>
    internal static string? FimNaoOuvido(string ouvido, string texto)
    {
        ArgumentNullException.ThrowIfNull(ouvido);
        ArgumentNullException.ThrowIfNull(texto);
        var brutas = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (brutas.Length < 2)
        {
            return null;
        }

        var ultimaBruta = SemPontuacao().Replace(brutas[^1], string.Empty);
        if (ultimaBruta.Length < 3 || ultimaBruta.Any(char.IsDigit) || char.IsUpper(ultimaBruta[0]))
        {
            return null;
        }

        var ultima = PalavrasSemAcento(Faladas.GetValueOrDefault(ultimaBruta.ToLowerInvariant(), ultimaBruta))[^1];
        var ouvidas = PalavrasSemAcento(string.Join(' ', ouvido.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => Faladas.GetValueOrDefault(SemPontuacao().Replace(w, string.Empty).ToLowerInvariant(), w))));
        string Raiz(string p) => p[..Math.Min(4, p.Length)];
        if (ouvidas.TakeLast(3).Any(w => Raiz(w) == Raiz(ultima)))
        {
            return null;
        }

        // O mesmo som escrito de outro jeito ou em outras palavras ("kryptoniano" e "Kriptoniano", "aparte" e "uma parte").
        var som = Som(brutas[^1].Split('-')[^1]);
        return (ouvidas.Count > 0 && Som(ouvidas[^1]) == som) || (som.Length >= 5 && Som(ouvido.Replace('-', ' ')).Replace(" ", string.Empty, StringComparison.Ordinal).EndsWith(som, StringComparison.Ordinal))
            ? null
            : ultimaBruta;
    }

    private static List<string> PalavrasSemAcento(string t) =>
        [.. SemPontuacao().Split(string.Concat(t.ToLowerInvariant().Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark))).Where(p => p.Length > 0)];

    /// <summary>Formas faladas do português e como o Whisper costuma escrevê-las.</summary>
    private static readonly Dictionary<string, string> Faladas = new(StringComparer.Ordinal)
    {
        ["tá"] = "está", ["tô"] = "estou", ["tava"] = "estava", ["tavam"] = "estavam", ["tamo"] = "estamos",
        ["pra"] = "para", ["pro"] = "para o", ["pros"] = "para os", ["prum"] = "para um", ["pruma"] = "para uma",
        ["0"] = "zero", ["1"] = "um", ["2"] = "dois", ["3"] = "três", ["4"] = "quatro", ["5"] = "cinco", ["6"] = "seis", ["7"] = "sete",
        ["8"] = "oito", ["9"] = "nove", ["10"] = "dez", ["11"] = "onze", ["12"] = "doze",
        ["cê"] = "você", ["ocê"] = "você", ["cês"] = "vocês", ["né"] = "não é", ["num"] = "não",
    };

    /// <summary>
    /// chrF (F2 de n-gramas de caracteres, n até 6, sem espaços e pontuação) entre o que foi ouvido e o texto: 1 = igual.
    /// Números escritos de jeitos diferentes ("3" e "três") e contrações ("tá" e "está") baixam um pouco a nota.
    /// </summary>
    internal static double Chrf(string ouvido, string texto)
    {
        ArgumentNullException.ThrowIfNull(ouvido);
        ArgumentNullException.ThrowIfNull(texto);
        string Limpo(string t) => SemPontuacao().Replace(t.ToLowerInvariant().Normalize(NormalizationForm.FormC), string.Empty);
        var h = Limpo(ouvido);
        var r = Limpo(texto);
        if (h.Length == 0 || r.Length == 0)
        {
            return h.Length == r.Length ? 1 : 0;
        }

        double somaP = 0, somaR = 0;
        int nP = 0, nR = 0;
        for (var n = 1; n <= 6; n++)
        {
            var hh = Gramas(h, n);
            var rr = Gramas(r, n);
            var comuns = hh.Sum(kv => Math.Min(kv.Value, rr.GetValueOrDefault(kv.Key)));
            if (hh.Count > 0)
            {
                somaP += comuns / (double)hh.Values.Sum();
                nP++;
            }

            if (rr.Count > 0)
            {
                somaR += comuns / (double)rr.Values.Sum();
                nR++;
            }
        }

        var p = nP == 0 ? 0 : somaP / nP;
        var q = nR == 0 ? 0 : somaR / nR;
        return p + q == 0 ? 0 : Math.Round(5 * p * q / ((4 * p) + q), 3);

        static Dictionary<string, int> Gramas(string t, int n)
        {
            var d = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i + n <= t.Length; i++)
            {
                var g = t.Substring(i, n);
                d[g] = d.GetValueOrDefault(g) + 1;
            }

            return d;
        }
    }

    [GeneratedRegex("[aeiouáéíóúâêôãõàüy]+")]
    private static partial Regex GruposVogais();

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex SemPontuacao();
}
