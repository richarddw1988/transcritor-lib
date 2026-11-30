using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using Transcritor.Arquivo.Midia;

namespace Transcritor.Dublagem;

/// <summary>
/// Iguala o timbre da voz dublada ao da voz original do filme: compara o espectro médio das falas nas duas, por bandas
/// até 3 kHz (o áudio original da lib fica em 8 kHz), e monta a equalização do ffmpeg. No Malcolm S01E01 (10 min, voz
/// separada pelo Demucs nas duas), a voz do OmniVoice tinha 3,9 dB a mais de 60 a 150 Hz e 3,6 dB a menos de 1 a 3 kHz
/// que a original, e o usuário ouviu como "falando no microfone, não natural". A referência é a voz original separada
/// (mistura menos o fundo do Demucs): pelo canal central, que tem música e efeitos, a correção saía pela metade.
/// </summary>
internal static class Timbre
{
    /// <summary>
    /// Bandas comparadas (Hz). As de cima só valem quando o áudio chega até elas: no Malcolm, a mistura dublada tinha 2,6 e
    /// 4 dB a mais de 3 a 6 kHz e de 6 a 8 kHz que a original (a voz gerada é mais "aberta" que a gravada no set).
    /// </summary>
    internal static readonly (double De, double Ate)[] Bandas = [(60, 150), (150, 300), (300, 1000), (1000, 3000), (3000, 6000), (6000, 10000)];

    /// <summary>Maior correção por banda (dB).</summary>
    internal const double CorrecaoMaxima = 6;

    /// <summary>Quadro abaixo do 95º percentil menos isto (dB) não conta como fala.</summary>
    internal const double FaixaFala = 30;

    /// <summary>
    /// Energia relativa de cada banda (dB, em relação à soma das bandas) nos quadros falados dos trechos; banda acima do
    /// que a taxa alcança fica <see cref="double.NaN"/>. Nulo sem quadros.
    /// </summary>
    internal static double[]? Espectro(short[] amostras, int taxa, IEnumerable<(double Inicio, double Fim)> trechos)
    {
        var tamanho = taxa <= 8000 ? 256 : taxa <= 16000 ? 512 : 1024;
        var quadros = new List<int>();
        foreach (var (inicio, fim) in trechos)
        {
            for (var i = (int)(Math.Max(0, inicio) * taxa); i + tamanho <= Math.Min(amostras.Length, (int)(fim * taxa)); i += tamanho)
            {
                quadros.Add(i);
            }
        }

        if (quadros.Count == 0)
        {
            return null;
        }

        var energias = quadros.Select(i => Energia(amostras, i, tamanho)).ToArray();
        var ordenadas = energias.Order().ToArray();
        var limiar = ordenadas[(int)(0.95 * (ordenadas.Length - 1))] * Math.Pow(10, -FaixaFala / 10);
        var janela = Enumerable.Range(0, tamanho).Select(k => 0.5 - (0.5 * Math.Cos(2 * Math.PI * k / tamanho))).ToArray();
        var soma = new double[Bandas.Length];
        var buffer = new Complex[tamanho];
        for (var q = 0; q < quadros.Count; q++)
        {
            if (energias[q] <= limiar || energias[q] <= 0)
            {
                continue;
            }

            for (var k = 0; k < tamanho; k++)
            {
                buffer[k] = new Complex(amostras[quadros[q] + k] * janela[k], 0);
            }

            Fft(buffer);
            var porBanda = new double[Bandas.Length];
            for (var k = 1; k < tamanho / 2; k++)
            {
                var f = k * (double)taxa / tamanho;
                for (var b = 0; b < Bandas.Length; b++)
                {
                    if (f >= Bandas[b].De && f < Bandas[b].Ate)
                    {
                        porBanda[b] += buffer[k].Magnitude * buffer[k].Magnitude;
                    }
                }
            }

            // Cada quadro pesa igual (sem o volume): conta a forma do espectro, não os gritos.
            var total = porBanda.Sum();
            for (var b = 0; total > 0 && b < Bandas.Length; b++)
            {
                soma[b] += porBanda[b] / total;
            }
        }

        var valida = Bandas.Select(b => b.Ate <= taxa / 2.0).ToArray();
        var geral = soma.Where((_, b) => valida[b]).Sum();
        return geral <= 0 ? null : soma.Select((s, b) => valida[b] ? 10 * Math.Log10(Math.Max(s / geral, 1e-9)) : double.NaN).ToArray();
    }

    /// <summary>
    /// Ganho de cada banda (dB) para a dublada ficar com o espectro da original, limitado a ±<see cref="CorrecaoMaxima"/>
    /// e acertado para não mudar a energia total da voz (de novo limitado, então nos extremos a energia muda um pouco). Só
    /// as bandas medidas nas duas contam (as duas são renormalizadas nelas); as outras ficam com 0.
    /// </summary>
    internal static double[] Correcao(double[] original, double[] dublada, double maximo = CorrecaoMaxima)
    {
        var comuns = Enumerable.Range(0, original.Length).Where(b => !double.IsNaN(original[b]) && !double.IsNaN(dublada[b])).ToList();
        double[] Relativo(double[] e)
        {
            var total = comuns.Sum(b => Math.Pow(10, e[b] / 10));
            return [.. e.Select((v, b) => comuns.Contains(b) ? v - (10 * Math.Log10(total)) : double.NaN)];
        }

        var (o, d) = (Relativo(original), Relativo(dublada));
        var ganhos = o.Select((v, b) => comuns.Contains(b) ? Math.Clamp(v - d[b], -maximo, maximo) : 0).ToArray();
        var energia = comuns.Sum(b => Math.Pow(10, (d[b] + ganhos[b]) / 10));
        var ajuste = -10 * Math.Log10(energia);
        return [.. ganhos.Select((g, b) => comuns.Contains(b) ? Math.Round(Math.Clamp(g + ajuste, -maximo, maximo), 1) : 0)];
    }

    /// <summary>
    /// Filtro <c>firequalizer</c> do ffmpeg com o ganho de cada banda constante dentro dela (com pontos só nos centros, a
    /// interpolação dava à banda de 1 a 3 kHz bem menos que o calculado) e voltando a 0 acima da última banda.
    /// </summary>
    internal static string Filtro(double[] ganhos)
    {
        static string N(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
        var pontos = new List<(double F, double G)>();
        for (var b = 0; b < Bandas.Length; b++)
        {
            pontos.Add((b == 0 ? 0 : Bandas[b].De, ganhos[b]));
            pontos.Add((Bandas[b].Ate - 1, ganhos[b]));
        }

        pontos.Add((Bandas[^1].Ate + 2000, 0));
        return "firequalizer=gain_entry='" + string.Join(';', pontos.Select(p => $"entry({N(p.F)},{N(p.G)})")) + "'";
    }

    /// <summary>
    /// Voz original de uma parte: a mistura menos o fundo que o separador devolveu (os dois WAV 16 bits na mesma taxa e
    /// com os mesmos canais), em mono.
    /// </summary>
    internal static (short[] Amostras, int Taxa) Diferenca(byte[] mistura, byte[] fundo)
    {
        var (fm, im, tm) = RecorteWav.LerChunks(mistura);
        var (ff, iff, tf) = RecorteWav.LerChunks(fundo);
        var taxa = BinaryPrimitives.ReadInt32LittleEndian(fm.AsSpan(4));
        var canais = Math.Max(1, (int)BinaryPrimitives.ReadUInt16LittleEndian(fm.AsSpan(2)));
        var canaisFundo = Math.Max(1, (int)BinaryPrimitives.ReadUInt16LittleEndian(ff.AsSpan(2)));
        if (canais != canaisFundo || taxa != BinaryPrimitives.ReadInt32LittleEndian(ff.AsSpan(4)))
        {
            return ([], taxa);
        }

        var quadros = (int)Math.Min(Math.Min(tm, mistura.Length - im), Math.Min(tf, fundo.Length - iff)) / (2 * canais);
        var saida = new short[Math.Max(0, quadros)];
        for (var q = 0; q < saida.Length; q++)
        {
            var soma = 0;
            for (var c = 0; c < canais; c++)
            {
                var k = ((q * canais) + c) * 2;
                soma += BinaryPrimitives.ReadInt16LittleEndian(mistura.AsSpan(im + k)) - BinaryPrimitives.ReadInt16LittleEndian(fundo.AsSpan(iff + k));
            }

            saida[q] = (short)Math.Clamp(soma / canais, short.MinValue, short.MaxValue);
        }

        return (saida, taxa);
    }

    /// <summary>Maior correção por banda de um personagem (dB): levantar mais o grave da voz gerada levanta o ruído dela.</summary>
    internal const double CorrecaoMaximaPersonagem = 9;

    /// <summary>Voz mínima (segundos, nas duas vozes) para um personagem ter equalização própria.</summary>
    internal const double VozMinimaPersonagem = 5;

    /// <summary>Correção menor que isto (dB) em todas as bandas não vira filtro.</summary>
    internal const double CorrecaoMinimaPersonagem = 0.5;

    /// <summary>
    /// Ganho de cada banda por personagem, além da equalização do filme (<see cref="OpcoesDublagem.IgualarTimbre"/>): quanto
    /// o espectro médio das falas originais dele (voz separada) difere do filme a mais que o das falas dubladas dele,
    /// com os espectros normalizados em 300–3000 Hz (o meio, que bate em todos), até ±<see cref="CorrecaoMaximaPersonagem"/>.
    /// Na v27 do Malcolm, grave e agudo variavam de ±4 a 6 dB de um personagem para outro além da média do filme (a Kelly
    /// dublada com 10 a 12 dB a menos de 60 a 300 Hz; o Hal com 5 dB a menos de agudo). Comparando cada personagem com a
    /// original sem tirar o filme e normalizando em todas as bandas, a v28d dava a quase todos o mesmo +2 a +3 dB em 1–3 kHz
    /// e −1,2 a −1,7 em 3–6 kHz (ao Hal, −1,2 onde faltavam 4,4): um viés da medida, que a equalização do filme já corrige. A
    /// banda acima de 6 kHz fica fora: a voz convertida pelo OpenVoice não tem nada acima de 8 kHz. Só entra personagem com
    /// <see cref="VozMinimaPersonagem"/> de fala medida nas duas e alguma banda acima de <see cref="CorrecaoMinimaPersonagem"/>.
    /// </summary>
    /// <param name="originais">Espectro da voz original de cada fala (nulo quando não medido).</param>
    /// <param name="dubladas">Espectro da voz dublada de cada fala.</param>
    /// <param name="duracoes">Duração de cada fala (segundos).</param>
    /// <param name="rotulos">Personagem de cada fala.</param>
    internal static Dictionary<int, double[]> PorPersonagem(double[]?[] originais, double[]?[] dubladas, double[] duracoes, int[] rotulos)
    {
        var resultado = new Dictionary<int, double[]>();
        var falas = Enumerable.Range(0, rotulos.Length).Where(i => originais[i] is not null && dubladas[i] is not null).ToList();
        if (Media([.. falas.Select(i => originais[i]!)]) is not { } filmeOriginal || Media([.. falas.Select(i => dubladas[i]!)]) is not { } filmeDublada)
        {
            return resultado;
        }

        var (fo, fd) = (PeloMeio(filmeOriginal), PeloMeio(filmeDublada));
        foreach (var grupo in falas.GroupBy(i => rotulos[i]))
        {
            if (grupo.Sum(i => duracoes[i]) < VozMinimaPersonagem
                || Media([.. grupo.Select(i => originais[i]!)]) is not { } original
                || Media([.. grupo.Select(i => dubladas[i]!)]) is not { } dublada)
            {
                continue;
            }

            var (o, d) = (PeloMeio(original), PeloMeio(dublada));
            var ganhos = Enumerable.Range(0, Bandas.Length).Select(b =>
                Bandas[b].De >= 6000 || double.IsNaN(o[b] + d[b] + fo[b] + fd[b])
                    ? 0
                    : Math.Round(Math.Clamp(o[b] - fo[b] - (d[b] - fd[b]), -CorrecaoMaximaPersonagem, CorrecaoMaximaPersonagem), 1)).ToArray();
            if (ganhos.Any(g => Math.Abs(g) >= CorrecaoMinimaPersonagem))
            {
                resultado[grupo.Key] = ganhos;
            }
        }

        return resultado;
    }

    /// <summary>Espectro (dB) relativo à energia das bandas entre 300 e 3000 Hz.</summary>
    private static double[] PeloMeio(double[] espectro)
    {
        var meio = Enumerable.Range(0, Bandas.Length).Where(b => Bandas[b].De >= 300 && Bandas[b].Ate <= 3000).Sum(b => Math.Pow(10, espectro[b] / 10));
        return [.. espectro.Select(e => e - (10 * Math.Log10(meio)))];
    }

    /// <summary>Média dos espectros (nas proporções de energia, não em dB); nulo sem nenhum.</summary>
    internal static double[]? Media(IReadOnlyList<double[]> espectros)
    {
        if (espectros.Count == 0)
        {
            return null;
        }

        var soma = Enumerable.Range(0, espectros[0].Length).Select(b => espectros.Average(e => Math.Pow(10, e[b] / 10))).ToArray();
        var total = soma.Where(s => !double.IsNaN(s)).Sum();
        return [.. soma.Select(s => double.IsNaN(s) ? double.NaN : 10 * Math.Log10(Math.Max(s / total, 1e-9)))];
    }

    private static double Energia(short[] amostras, int inicio, int tamanho)
    {
        double s = 0;
        for (var k = 0; k < tamanho; k++)
        {
            s += (double)amostras[inicio + k] * amostras[inicio + k];
        }

        return s / tamanho;
    }

    /// <summary>FFT radix-2 no lugar (tamanho potência de 2).</summary>
    private static void Fft(Complex[] x)
    {
        var n = x.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1)
            {
                j ^= bit;
            }

            j ^= bit;
            if (i < j)
            {
                (x[i], x[j]) = (x[j], x[i]);
            }
        }

        for (var len = 2; len <= n; len <<= 1)
        {
            var w = Complex.FromPolarCoordinates(1, -2 * Math.PI / len);
            for (var i = 0; i < n; i += len)
            {
                var wk = Complex.One;
                for (var k = 0; k < len / 2; k++)
                {
                    var u = x[i + k];
                    var v = x[i + k + (len / 2)] * wk;
                    x[i + k] = u + v;
                    x[i + k + (len / 2)] = u - v;
                    wk *= w;
                }
            }
        }
    }
}
