namespace Transcritor.Dublagem;

/// <summary>
/// A voz do personagem sussurrando (<see cref="OpcoesDublagem.SussurroDoAtor"/>): a amostra normal dele com a vibração
/// das cordas vocais trocada por ar. Cada quadro é separado em filtro do trato vocal (predição linear) e excitação, e só a
/// excitação vira ruído: as formantes, que são da pessoa, ficam. Desenhar outra voz com "whisper" na instrução dava outra
/// pessoa (docs/modelos.md). A referência completa (<see cref="ComInterpretacao"/>) junta a ela a voz desenhada
/// sussurrando, já convertida para este timbre. Tudo aqui prepara a referência: a fala gerada nunca é processada.
/// </summary>
internal static class Sussurro
{
    /// <summary>Nível do sussurro em relação à amostra normal (linear).</summary>
    private const double Ganho = 0.5;

    /// <summary>
    /// Duração do sussurro em relação à amostra normal: o gerador imita o ritmo da referência, e com a mesma duração a fala
    /// sussurrada saía 8% mais longa que a normal (mediana de 23 falas) e cabia menos no tempo da boca.
    /// </summary>
    private const double Duracao = 0.9;

    /// <summary>Pré-ênfase antes da análise, para o filtro não gastar os polos na inclinação da voz.</summary>
    private const double PreEnfase = 0.95;

    /// <summary>
    /// De-ênfase na saída: menor que a pré-ênfase, porque o sussurro tem menos grave que a voz. Com 0,6 sobrava agudo e a
    /// voz gerada saía com estalos (saltos entre amostras) em 8 de 12 tentativas do Thunderbolts.
    /// </summary>
    private const double DeEnfase = 0.8;

    /// <summary>
    /// Subidas das formantes, tentadas nesta ordem até o gênero da voz sussurrada bater com o do personagem: quem sussurra
    /// sobe um pouco as formantes, e sem isso a voz de mulher sem tom soa de homem (3 de 4 amostras; nas dos homens, 1 basta).
    /// </summary>
    internal static readonly double[] Subidas = [1, 1.03, 1.06, 1.09, 1.12];

    /// <summary>WAV 16 bits mono com a mesma fala sussurrada (um pouco mais rápida); o mesmo áudio dá sempre o mesmo resultado.</summary>
    internal static byte[] DaVoz(byte[] wav, double subida = 1)
    {
        var (x, taxa) = VozGerada.Amostras(wav);
        var y = Converter(x, taxa, subida);
        return VozGerada.Escrever(y, taxa);
    }

    /// <summary>Silêncio (s) entre a amostra sussurrada e a interpretação, na mesma referência.</summary>
    private const double Pausa = 0.25;

    /// <summary>Pico máximo das partes da referência (linear).</summary>
    private const double PicoMaximo = 0.8;

    /// <summary>Filtro que dá mais ar à referência (<see cref="ComMaisAr"/>): y[n] = x[n] − MaisAr·x[n−1].</summary>
    private const double MaisAr = 0.45;

    /// <summary>
    /// A amostra sussurrada seguida da mesma frase interpretada em sussurro no timbre dela, no mesmo nível: a 1ª parte
    /// segura a pessoa e a 2ª ensina o jeito de sussurrar. Na escuta por IA do Derry foi a melhor em 5 de 6 trechos,
    /// com a mesma pessoa nos 6 (docs/modelos.md).
    /// </summary>
    internal static byte[] ComInterpretacao(byte[] sussurrada, byte[] interpretacao)
    {
        var (a, taxa) = VozGerada.Amostras(sussurrada);
        var (i, taxaI) = VozGerada.Amostras(interpretacao);
        double[] t = taxaI == taxa ? [.. i.Select(v => v / 32768.0)] : [.. DetectorRisada.Reamostrar(i, taxaI, taxa).Select(v => (double)v)];
        return VozGerada.Escrever([.. a, .. new short[(int)(Pausa * taxa)], .. NoNivelDe(t, a)], taxa);
    }

    /// <summary>
    /// A amostra sussurrada com mais ar (agudo levantado), no mesmo nível: para a fala em que a referência completa não
    /// sussurra. Vibra menos, mas em outras falas soou rouca, por isso não é a primeira.
    /// </summary>
    internal static byte[] ComMaisAr(byte[] sussurrada)
    {
        var (a, taxa) = VozGerada.Amostras(sussurrada);
        return VozGerada.Escrever(NoNivelDe([.. a.Select((v, i) => (v - (i > 0 ? MaisAr * a[i - 1] : 0)) / 32768.0)], a), taxa);
    }

    /// <summary><paramref name="x"/> com a energia média de <paramref name="alvo"/>, sem passar de <see cref="PicoMaximo"/>.</summary>
    private static short[] NoNivelDe(double[] x, short[] alvo)
    {
        static double Media(IEnumerable<double> v) => Math.Sqrt(v.Select(s => s * s).DefaultIfEmpty(0).Average());
        var nivel = Media(x);
        var ganho = nivel > 0 ? Media(alvo.Select(v => v / 32768.0)) / nivel : 0;
        var pico = x.Select(Math.Abs).DefaultIfEmpty(0).Max() * ganho;
        ganho *= pico > PicoMaximo ? PicoMaximo / pico : 1;
        return [.. x.Select(v => (short)Math.Round(v * ganho * 32768))];
    }

    internal static short[] Converter(ReadOnlySpan<short> x, int taxa, double subida = 1)
    {
        var n = (int)(0.03 * taxa);
        var salto = n / 2;
        var ordem = (taxa / 1000) + 2;
        var janela = new double[n];
        double somaJanela = 0;
        for (var i = 0; i < n; i++)
        {
            janela[i] = 0.5 - (0.5 * Math.Cos(2 * Math.PI * i / (n - 1)));
            somaJanela += janela[i] * janela[i];
        }

#pragma warning disable CA5394 // ruído da voz, com semente fixa para o cache das vozes; não é segurança
        var acaso = new Random(0);
        double Ruido() => Math.Sqrt(-2 * Math.Log(1 - acaso.NextDouble())) * Math.Cos(2 * Math.PI * acaso.NextDouble());
#pragma warning restore CA5394
        var duracao = (int)(x.Length * Duracao);
        var saida = new double[duracao + n];
        var quadro = new double[n];
        var r = new double[ordem + 1];
        var sintese = new double[n];
        double energiaEntrada = 0;
        for (var i = 0; i + n <= x.Length; i += salto)
        {
            for (var k = 0; k < n; k++)
            {
                var anterior = i + k == 0 ? 0 : x[i + k - 1];
                quadro[k] = (x[i + k] - (PreEnfase * anterior)) / 32768.0 * janela[k];
            }

            for (var d = 0; d <= ordem; d++)
            {
                double s = 0;
                for (var k = d; k < n; k++)
                {
                    s += quadro[k] * quadro[k - d];
                }

                r[d] = s;
            }

            if (r[0] < 1e-8)
            {
                continue;
            }

            var destino = (int)(i * Duracao);
            r[0] *= 1.0005;
            var (a, erro) = Levinson(r, ordem);
            if (subida != 1)
            {
                (a, erro) = Levinson(Subir(a, erro, subida), ordem);
            }

            var g = Math.Sqrt(Math.Max(erro, 1e-12) / somaJanela);
            for (var k = 0; k < n; k++)
            {
                var v = Ruido() * g;
                for (var j = 1; j <= ordem && j <= k; j++)
                {
                    v -= a[j] * sintese[k - j];
                }

                sintese[k] = v;
                saida[destino + k] += v * janela[k];
            }
        }

        double energiaSaida = 0, memoria = 0;
        foreach (var v in x)
        {
            energiaEntrada += v / 32768.0 * (v / 32768.0) * Duracao;
        }

        for (var i = 0; i < duracao; i++)
        {
            memoria = saida[i] + (DeEnfase * memoria);
            saida[i] = memoria;
            energiaSaida += memoria * memoria;
        }

        var ganho = energiaSaida > 0 ? Ganho * Math.Sqrt(energiaEntrada / energiaSaida) : 0;
        var y = new short[duracao];
        for (var i = 0; i < y.Length; i++)
        {
            y[i] = (short)Math.Clamp(Math.Round(saida[i] * ganho * 32768), short.MinValue, short.MaxValue);
        }

        return y;
    }

    /// <summary>Autocorrelação do mesmo filtro com as formantes <paramref name="subida"/> vezes mais agudas.</summary>
    private static double[] Subir(double[] a, double erro, double subida)
    {
        const int Pontos = 512;
        var potencia = new double[Pontos + 1];
        for (var k = 0; k <= Pontos; k++)
        {
            var w = Math.PI * k / Pontos / subida;
            double re = 0, im = 0;
            for (var j = 0; j < a.Length; j++)
            {
                re += a[j] * Math.Cos(w * j);
                im += a[j] * Math.Sin(w * j);
            }

            potencia[k] = erro / ((re * re) + (im * im));
        }

        var r = new double[a.Length];
        for (var d = 0; d < r.Length; d++)
        {
            var soma = (potencia[0] + (d % 2 == 0 ? potencia[Pontos] : -potencia[Pontos])) / 2;
            for (var k = 1; k < Pontos; k++)
            {
                soma += potencia[k] * Math.Cos(Math.PI * k * d / Pontos);
            }

            r[d] = soma / Pontos;
        }

        return r;
    }

    /// <summary>Filtro de predição linear (a[0] = 1) e a energia do erro, pela recursão de Levinson-Durbin.</summary>
    private static (double[] A, double Erro) Levinson(double[] r, int ordem)
    {
        var a = new double[ordem + 1];
        var antes = new double[ordem + 1];
        a[0] = 1;
        var erro = r[0];
        for (var i = 1; i <= ordem; i++)
        {
            var soma = r[i];
            for (var j = 1; j < i; j++)
            {
                soma += a[j] * r[i - j];
            }

            var k = -soma / erro;
            Array.Copy(a, antes, i);
            for (var j = 1; j < i; j++)
            {
                a[j] = antes[j] + (k * antes[i - j]);
            }

            a[i] = k;
            erro *= 1 - (k * k);
        }

        return (a, erro);
    }
}
