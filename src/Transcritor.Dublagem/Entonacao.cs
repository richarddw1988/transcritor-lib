using Transcritor.Core.Contratos;

namespace Transcritor.Dublagem;

/// <summary>
/// Tom de cada fala e o deslocamento para a dublada seguir a entonação da original. No Malcolm S01E01 (10 min), o tom
/// de cada fala em relação ao normal do personagem, na dublagem profissional, acompanha o do ator original (correlação
/// 0,72, inclinação 0,62); na voz gerada, nenhuma (−0,06), e a variação entre falas era 2,0 semitons contra 4,9 no
/// original: o usuário ouvia "vozes sem expressão".
/// </summary>
internal static class Entonacao
{
    /// <summary>Taxa em que o tom é medido (Hz); o áudio de outra taxa é reduzido a ela pela média de amostras.</summary>
    internal const int Taxa = 8000;

    /// <summary>
    /// Teto do tom (Hz) com <c>ateGrito</c>: o mesmo da curva do ator no treino do adaptador (scripts/treino/emocao/curvas.py,
    /// Praat de 75 a 650 Hz). Sem ele a lib parava em 450 Hz e media o grito agudo uma oitava abaixo ou não media: no
    /// "Guys!" do Derry (atriz a ~600 Hz, 13 semitons acima do normal dela) dava 302 Hz (+4 st) e nada, e a voz dublada
    /// saía grave.
    /// </summary>
    internal const double TetoGrito = 650;

    /// <summary>
    /// Com <c>ateGrito</c>, o quadro medido entre 225 e 325 Hz passa a ter o dobro do tom (acima de 450 Hz) se a
    /// autocorrelação no meio período for pelo menos esta fração da do período inteiro: num tom de verdade o meio período
    /// fica em oposição (perto de −1); só num tom do dobro os dois casam. Nas 122 falas do ator no Derry o acerto contra o
    /// Praat (a menos de 1 semitom) fica em 88% (87% sem), e só mudam "Settler!" (356 → 471 Hz; Praat 477) e "Guys!".
    /// Na voz gerada trocava alguns quadros por engano ("Why?" 333 → 400 Hz; Praat 270), por isso vale só no ator.
    /// </summary>
    internal const double MeioPeriodoMinimo = 0.95;

    /// <summary>
    /// Tom mediano (semitons acima de 1 Hz) dos quadros vozeados de <paramref name="amostras"/>, por autocorrelação em
    /// quadros de 40 ms a cada 10 ms (70 a 450 Hz; até <see cref="TetoGrito"/> com <paramref name="ateGrito"/>, para a voz
    /// do ator); nulo com menos de 10 quadros vozeados.
    /// </summary>
    internal static double? Tom(ReadOnlySpan<short> amostras, int taxa, bool ateGrito = false)
    {
        var tons = TonsPorPasso(amostras, taxa, ateGrito).Select(t => t.Tom).ToList();
        if (tons.Count < 10)
        {
            return null;
        }

        tons.Sort();
        return tons[tons.Count / 2];
    }

    /// <summary>
    /// Fração (0 a 1) da fala que tem tom: dos quadros de 10 ms a até 20 dB do mais forte, quantos são vozeados. Sussurro
    /// não vibra as cordas vocais e fica perto de 0; fala normal passa de 0,6. Nula com menos de 10 quadros fortes.
    /// </summary>
    internal static double? FracaoComTom(ReadOnlySpan<short> amostras, int taxa)
    {
        var salto = taxa / 100;
        var janela = taxa / 25;
        var niveis = new List<double>();
        for (var i = 0; i + janela <= amostras.Length; i += salto)
        {
            double soma = 0;
            foreach (var a in amostras.Slice(i, janela))
            {
                soma += a / 32768.0 * (a / 32768.0);
            }

            niveis.Add(10 * Math.Log10((soma / janela) + 1e-12));
        }

        if (niveis.Count == 0)
        {
            return null;
        }

        var corte = niveis.Max() - 20;
        var comTom = TonsPorPasso(amostras, taxa).Select(t => (int)Math.Round((t.Tempo - 0.02) * 100)).ToHashSet();
        var fortes = Enumerable.Range(0, niveis.Count).Where(i => niveis[i] >= corte).ToList();
        return fortes.Count < 10 ? null : fortes.Count(comTom.Contains) / (double)fortes.Count;
    }

    /// <summary>
    /// Fração (0 a 1) da fala em que a voz vibra, para julgar sussurro <b>gerado</b>: dos quadros de 40 ms a até 20 dB do
    /// mais forte, quantos têm a autocorrelação acima de 0,6 num período de 60 a 500 Hz, corrigida pela da janela (como o
    /// Praat). <see cref="FracaoComTom"/> não corrige e perde a vibração grave ou irregular: nas 303 tomadas que a dublagem
    /// do Derry gerou, errava o Praat em 0,132 (sempre para menos); esta, em 0,047, sem pender. Só para voz limpa; o ator,
    /// com a cena em volta, continua na outra, calibrada para ele. Nula com menos de 10 quadros fortes.
    /// </summary>
    internal static double? FracaoVibrando(ReadOnlySpan<short> amostras, int taxa)
    {
        var (x, sr) = Reduzida(amostras, taxa);
        var quadro = (int)(0.04 * sr);
        var salto = (int)(0.01 * sr);
        var janela = new double[quadro];
        for (var k = 0; k < quadro; k++)
        {
            janela[k] = 0.5 - (0.5 * Math.Cos(2 * Math.PI * k / (quadro - 1)));
        }

        var (menor, maior) = ((int)(sr / 500), Math.Min((int)(sr / 60), quadro - 9));
        var daJanela = Enumerable.Range(0, maior + 1).Select(l => Autocorrelacao(janela, l)).ToArray();
        var niveis = new List<double>();
        var correlacoes = new List<double>();
        var q = new double[quadro];
        for (var i = 0; i + quadro <= x.Length; i += salto)
        {
            var media = x.AsSpan(i, quadro).ToArray().Average();
            double energia = 0;
            for (var k = 0; k < quadro; k++)
            {
                var v = x[i + k] - media;
                energia += v * v;
                q[k] = v * janela[k];
            }

            var total = Autocorrelacao(q, 0) + 1e-15;
            var melhor = 0.0;
            for (var l = menor; l <= maior; l++)
            {
                melhor = Math.Max(melhor, Autocorrelacao(q, l) / total / (daJanela[l] / daJanela[0]));
            }

            niveis.Add(10 * Math.Log10((energia / quadro) + 1e-12));
            correlacoes.Add(melhor);
        }

        var corte = niveis.Count == 0 ? 0 : niveis.Max() - 20;
        var fortes = Enumerable.Range(0, niveis.Count).Where(i => niveis[i] >= corte).ToList();
        return fortes.Count < 10 ? null : fortes.Count(i => correlacoes[i] > 0.6) / (double)fortes.Count;
    }

    private static double Autocorrelacao(double[] x, int atraso)
    {
        double soma = 0;
        for (var k = 0; k + atraso < x.Length; k++)
        {
            soma += x[k] * x[k + atraso];
        }

        return soma;
    }

    /// <summary>O áudio (−1 a 1) reduzido a perto de <see cref="Taxa"/> pela média de amostras, e a taxa que ficou.</summary>
    private static (double[] Amostras, double Taxa) Reduzida(ReadOnlySpan<short> amostras, int taxa)
    {
        var passo = Math.Max(1, (int)Math.Round(taxa / (double)Taxa));
        var x = new double[amostras.Length / passo];
        for (var i = 0; i < x.Length; i++)
        {
            double s = 0;
            for (var k = 0; k < passo; k++)
            {
                s += amostras[(i * passo) + k];
            }

            x[i] = s / passo / 32768;
        }

        return (x, taxa / (double)passo);
    }

    /// <summary>
    /// Ar da voz: dB da banda de 2 a 4 kHz menos a de 80 Hz a 1 kHz, mediana dos quadros de 40 ms a até 20 dB do mais
    /// forte. Sobe no sussurro, que perde o grave das cordas vocais e fica com o sopro; só vale comparado com o normal da
    /// mesma pessoa. Nulo com menos de 10 quadros.
    /// </summary>
    internal static double? Ar(ReadOnlySpan<short> amostras, int taxa)
    {
        var salto = taxa / 100;
        var janela = taxa / 25;
        var niveis = new List<double>();
        for (var i = 0; i + janela <= amostras.Length; i += salto)
        {
            double soma = 0;
            foreach (var a in amostras.Slice(i, janela))
            {
                soma += a / 32768.0 * (a / 32768.0);
            }

            niveis.Add(10 * Math.Log10((soma / janela) + 1e-12));
        }

        if (niveis.Count < 10)
        {
            return null;
        }

        var corte = niveis.Max() - 20;
        var ar = new List<double>();
        for (var i = 0; i < niveis.Count; i++)
        {
            if (niveis[i] >= corte)
            {
                ar.Add(Bandas(amostras.Slice(i * salto, janela), taxa, 80, 1000, 2000, 4000));
            }
        }

        return Mediana(ar);
    }

    /// <summary>
    /// Tom (semitons acima de 1 Hz; nulo sem voz) e nível (dB) por quadro de 40 ms, 25 por segundo, como
    /// scripts/treino/emocao/curvas.py mede a curva do ator para o adaptador: o tom do quadro é a mediana dos quadros de
    /// 10 ms vozeados dentro dele, e salto de oitava a mais de 9 semitons da mediana da fala é dobrado de volta. Com
    /// <paramref name="ateGrito"/>, o tom vai até <see cref="TetoGrito"/>, como no treino.
    /// </summary>
    internal static QuadrosVoz Quadros(ReadOnlySpan<short> amostras, int taxa, bool ateGrito = false)
    {
        var n = (int)(amostras.Length / (double)taxa * QuadrosVoz.PorSegundo);
        var dobrados = Dobrados(TonsPorPasso(amostras, taxa, ateGrito));
        var tom = new double?[n];
        var nivel = new double[n];
        var q = taxa / QuadrosVoz.PorSegundo;
        for (var k = 0; k < n; k++)
        {
            var dentro = dobrados.Where(t => t.Tempo >= k / (double)QuadrosVoz.PorSegundo && t.Tempo < (k + 1) / (double)QuadrosVoz.PorSegundo)
                .Select(t => t.Tom).Order().ToList();
            tom[k] = dentro.Count == 0 ? null : Math.Round(dentro.Count % 2 == 1 ? dentro[dentro.Count / 2] : (dentro[(dentro.Count / 2) - 1] + dentro[dentro.Count / 2]) / 2, 2);
            double soma = 0;
            for (var i = k * q; i < (k + 1) * q; i++)
            {
                soma += amostras[i] / 32768.0 * (amostras[i] / 32768.0);
            }

            nivel[k] = 20 * Math.Log10(Math.Sqrt(soma / q) + 1e-9);
        }

        return new QuadrosVoz(tom, nivel);
    }

    /// <summary>
    /// Qualidade da voz por quadro de 40 ms, nula nos quadros sem tom: as três medidas de
    /// scripts/treino/emocao/qualidade.py (o adaptador v18 as recebe relativas ao normal do personagem), com as contas da
    /// lib: <c>incl</c> = dB da banda de 1 a 4 kHz menos a de 60 Hz a 1 kHz (esforço: sobe com voz tensa ou gritada, desce
    /// com voz soprosa); <c>hnr</c> = 10·log10(r/(1−r)) da autocorrelação normalizada r no período (desce com ar,
    /// rouquidão, choro); <c>trem</c> = |tom − tom suavizado em 70 ms| (sobe com voz trêmula). Por quadro, a mediana dos
    /// quadros de 10 ms dentro dele. Com <paramref name="ateGrito"/>, o tom vai até <see cref="TetoGrito"/>, como no treino.
    /// </summary>
    internal static QualidadeVoz Qualidade(ReadOnlySpan<short> amostras, int taxa, bool ateGrito = false)
    {
        var n = (int)(amostras.Length / (double)taxa * QuadrosVoz.PorSegundo);
        var tons = Dobrados(TonsPorPasso(amostras, taxa, ateGrito));
        var passos = tons.Count;
        var tremores = new double[passos];
        for (var i = 0; i < passos; i++)
        {
            // Suavizado: média dos quadros de 10 ms vozeados a até 30 ms (7 quadros de 10 ms, como o SUAVE_TREM).
            var perto = tons.Where(t => Math.Abs(t.Tempo - tons[i].Tempo) <= 0.0305).Select(t => t.Tom).ToList();
            tremores[i] = Math.Abs(tons[i].Tom - perto.Average());
        }

        var incl = new double?[n];
        var hnr = new double?[n];
        var trem = new double?[n];
        var q = taxa / QuadrosVoz.PorSegundo;
        for (var k = 0; k < n; k++)
        {
            var dentro = Enumerable.Range(0, passos)
                .Where(i => tons[i].Tempo >= k / (double)QuadrosVoz.PorSegundo && tons[i].Tempo < (k + 1) / (double)QuadrosVoz.PorSegundo).ToList();
            if (dentro.Count == 0)
            {
                continue;
            }

            hnr[k] = Math.Round(Mediana(dentro.Select(i => 10 * Math.Log10(Math.Min(tons[i].R, 0.9999) / (1 - Math.Min(tons[i].R, 0.9999))))), 2);
            trem[k] = Math.Round(Mediana(dentro.Select(i => tremores[i])), 2);
            incl[k] = Inclinacao(amostras.Slice(k * q, q), taxa);
        }

        return new QualidadeVoz(incl, hnr, trem);
    }

    /// <summary>dB da banda de 1 a 4 kHz menos a de 60 Hz a 1 kHz num quadro (janela de Hann).</summary>
    private static double Inclinacao(ReadOnlySpan<short> quadro, int taxa) => Math.Round(Bandas(quadro, taxa, 60, 1000, 1000, 4000), 2);

    /// <summary>
    /// dB da banda de <paramref name="altaDe"/> a <paramref name="altaAte"/> menos a de <paramref name="baixaDe"/> a
    /// <paramref name="baixaAte"/> (Hz, sem o limite de baixo e com o de cima) num quadro, com janela de Hann.
    /// </summary>
    private static double Bandas(ReadOnlySpan<short> quadro, int taxa, double baixaDe, double baixaAte, double altaDe, double altaAte)
    {
        var n = quadro.Length;
        double baixa = 0, alta = 0;
        var cos = new double[n];
        var sen = new double[n];
        var x = new double[n];
        for (var i = 0; i < n; i++)
        {
            (sen[i], cos[i]) = Math.SinCos(2 * Math.PI * i / n);
            x[i] = quadro[i] / 32768.0 * (0.5 - (0.5 * Math.Cos(2 * Math.PI * i / (n - 1))));
        }

        for (var b = 1; b <= n / 2; b++)
        {
            var f = b * taxa / (double)n;
            var grave = f > baixaDe && f <= baixaAte;
            if (!grave && (f <= altaDe || f > altaAte))
            {
                continue;
            }

            double re = 0, im = 0;
            for (var i = 0; i < n; i++)
            {
                var fase = b * i % n;
                re += x[i] * cos[fase];
                im -= x[i] * sen[fase];
            }

            if (grave)
            {
                baixa += (re * re) + (im * im);
            }
            else
            {
                alta += (re * re) + (im * im);
            }
        }

        return (10 * Math.Log10(alta + 1e-12)) - (10 * Math.Log10(baixa + 1e-12));
    }

    /// <summary>Salto de oitava a mais de 9 semitons da mediana da fala é dobrado de volta (como curvas.py).</summary>
    private static List<(double Tempo, double Tom, double R)> Dobrados(List<(double Tempo, double Tom, double R)> tons)
    {
        var mediana = tons.Count > 0 ? tons.Select(t => t.Tom).Order().ElementAt(tons.Count / 2) : 0;
        return [.. tons.Select(t => (t.Tempo, Math.Abs(t.Tom - mediana) > 9 ? t.Tom - (12 * Math.Round((t.Tom - mediana) / 12)) : t.Tom, t.R))];
    }

    /// <summary>
    /// Tom (semitons acima de 1 Hz) de cada quadro vozeado de 40 ms a cada 10 ms, com o tempo do meio dele (s) e a
    /// autocorrelação normalizada no período (0 a 1). Com <paramref name="ateGrito"/>, até <see cref="TetoGrito"/> pelo meio
    /// período (<see cref="MeioPeriodoMinimo"/>).
    /// </summary>
    private static List<(double Tempo, double Tom, double R)> TonsPorPasso(ReadOnlySpan<short> amostras, int taxa, bool ateGrito = false)
    {
        var (x, sr) = Reduzida(amostras, taxa);
        var quadro = (int)(0.04 * sr);
        var salto = (int)(0.01 * sr);
        var (menor, maior) = ((int)(sr / 450), (int)(sr / 70));
        var tons = new List<(double Tempo, double Tom, double R)>();
        for (var i = 0; i + quadro <= x.Length; i += salto)
        {
            var media = 0.0;
            for (var k = 0; k < quadro; k++)
            {
                media += x[i + k];
            }

            media /= quadro;
            double ac0 = 0;
            for (var k = 0; k < quadro; k++)
            {
                ac0 += (x[i + k] - media) * (x[i + k] - media);
            }

            if (ac0 / quadro < 1e-5)
            {
                continue;
            }

            var (melhor, lag) = (double.MinValue, 0);
            for (var l = menor; l < Math.Min(maior, quadro); l++)
            {
                double ac = 0;
                for (var k = 0; k + l < quadro; k++)
                {
                    ac += (x[i + k] - media) * (x[i + k + l] - media);
                }

                if (ac > melhor)
                {
                    (melhor, lag) = (ac, l);
                }
            }

            if (lag > 0 && melhor / ac0 > 0.5)
            {
                // R para o HNR: normalizado pela energia das duas partes que se sobrepõem (como o Praat), senão o
                // atraso encurta a soma e até um seno puro dá r ≈ (quadro − atraso)/quadro.
                double e1 = 0, e2 = 0;
                for (var k = 0; k + lag < quadro; k++)
                {
                    e1 += (x[i + k] - media) * (x[i + k] - media);
                    e2 += (x[i + k + lag] - media) * (x[i + k + lag] - media);
                }

                var r = Math.Min(melhor / Math.Sqrt(Math.Max(e1 * e2, 1e-12)), 0.999999);
                var periodo = (double)lag;
                if (ateGrito && lag / 2.0 >= sr / TetoGrito && lag / 2.0 < sr / 450)
                {
                    var meio = Correlacao(x, i, quadro, media, lag / 2.0);
                    if (meio >= MeioPeriodoMinimo * r)
                    {
                        (periodo, r) = (lag / 2.0, Math.Min(meio, 0.999999));
                    }
                }

                tons.Add(((i + (quadro / 2.0)) / sr, 12 * Math.Log2(sr / periodo), r));
            }
        }

        return tons;
    }

    /// <summary>
    /// Autocorrelação normalizada pela energia das duas partes que se sobrepõem (como o Praat) do quadro que começa em
    /// <paramref name="inicio"/>, num atraso fracionário (interpolada entre os dois atrasos inteiros vizinhos).
    /// </summary>
    private static double Correlacao(double[] x, int inicio, int quadro, double media, double atraso)
    {
        double Inteira(int l)
        {
            double ab = 0, e1 = 0, e2 = 0;
            for (var k = 0; k + l < quadro; k++)
            {
                var a = x[inicio + k] - media;
                var b = x[inicio + k + l] - media;
                ab += a * b;
                e1 += a * a;
                e2 += b * b;
            }

            return ab / Math.Sqrt(Math.Max(e1 * e2, 1e-12));
        }

        var l0 = (int)Math.Floor(atraso);
        var w = atraso - l0;
        return w == 0 ? Inteira(l0) : ((1 - w) * Inteira(l0)) + (w * Inteira(l0 + 1));
    }

    /// <summary>
    /// Deslocamento (semitons) de cada fala dublada: o tom dela em relação ao normal do personagem vira
    /// <paramref name="proporcao"/> do tom da original em relação ao normal dele, limitado a ±<paramref name="maximo"/>.
    /// Menos de 0,5 semitom fica 0 (não vale mexer no áudio). Nulo onde falta tom em uma das duas.
    /// </summary>
    /// <param name="originais">Tom de cada fala original.</param>
    /// <param name="dubladas">Tom de cada fala dublada.</param>
    /// <param name="personagens">Personagem de cada fala (o mesmo para todas, sem personagens).</param>
    /// <param name="proporcao">Fração do tom relativo da original que a dublada segue.</param>
    /// <param name="maximo">Maior deslocamento (semitons).</param>
    internal static double?[] Deslocamentos(
        IReadOnlyList<double?> originais, IReadOnlyList<double?> dubladas, IReadOnlyList<int> personagens, double proporcao, double maximo)
    {
        var n = originais.Count;
        var saida = new double?[n];
        foreach (var grupo in Enumerable.Range(0, n).GroupBy(i => personagens[i]))
        {
            var validas = grupo.Where(i => originais[i] is not null && dubladas[i] is not null).ToList();
            if (validas.Count < 3)
            {
                continue;
            }

            var normalOriginal = Mediana(validas.Select(i => originais[i]!.Value));
            var normalDublada = Mediana(validas.Select(i => dubladas[i]!.Value));
            foreach (var i in validas)
            {
                var alvo = proporcao * (originais[i]!.Value - normalOriginal);
                var d = Math.Clamp(alvo - (dubladas[i]!.Value - normalDublada), -maximo, maximo);
                saida[i] = Math.Abs(d) < 0.5 ? 0 : Math.Round(d, 2);
            }
        }

        return saida;
    }

    private static double Mediana(IEnumerable<double> valores)
    {
        var v = valores.Order().ToList();
        return v.Count % 2 == 1 ? v[v.Count / 2] : (v[(v.Count / 2) - 1] + v[v.Count / 2]) / 2;
    }
}

/// <summary>Qualidade da voz por quadro de 40 ms (<see cref="Entonacao.Qualidade"/>); nulo nos quadros sem tom.</summary>
internal sealed record QualidadeVoz(double?[] Incl, double?[] Hnr, double?[] Trem)
{
    /// <summary>Mediana de cada medida nos quadros com voz (nula sem nenhum): o "med" de qualidade.py.</summary>
    public (double? Incl, double? Hnr, double? Trem) Medianas => (Med(Incl), Med(Hnr), Med(Trem));

    private static double? Med(double?[] v)
    {
        var c = v.OfType<double>().Order().ToList();
        return c.Count == 0 ? null : c.Count % 2 == 1 ? c[c.Count / 2] : (c[(c.Count / 2) - 1] + c[c.Count / 2]) / 2;
    }
}
