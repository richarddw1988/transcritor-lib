using System.Buffers.Binary;

namespace Transcritor.Dublagem;

/// <summary>
/// Diz se um som de voz sem palavra do original é risada: a CNN pequena de <c>scripts/treino/risada</c> (log-mel de 64
/// bandas em janelas de 0,96 s a 16 kHz, ~60 mil parâmetros), treinada aqui com a legenda SDH como rótulo, roda em C#
/// na CPU, sem serviço. Os pesos vêm de <c>Recursos/risada.bin</c> (<c>scripts/treino/risada/exportar.py</c>, com o
/// BatchNorm já dobrado nas convoluções), junto com o limiar escolhido na medida do modelo (docs/treino.md, seção 4b).
/// Com mais de uma rede no arquivo, o som só é risada quando todas concordam: vale a menor das probabilidades (v4 e v5
/// juntos, limiar 0,7: as duas risadas do Malcolm com 0,1 a 0,28 alarme falso por minuto, onde cada um sozinho dava 0,5
/// a 0,9).
/// </summary>
internal interface IDetectorRisada
{
    /// <summary>Limiar da probabilidade acima do qual o som conta como risada.</summary>
    double Limiar { get; }

    /// <summary>A maior probabilidade de risada nas janelas com o centro no trecho (uma só, no meio, se ele é curto).</summary>
    double Probabilidade(ReadOnlySpan<short> voz, int taxa, double inicio, double fim);
}

/// <inheritdoc cref="IDetectorRisada"/>
internal sealed class DetectorRisada : IDetectorRisada
{
    /// <summary>Taxa, janela e passo do detector (como em risada.py).</summary>
    internal const int Taxa = 16000;

    internal const double Janela = 0.96, Passo = 0.24;

    private const int Nfft = 400, Salto = 160, Bins = (Nfft / 2) + 1, Mels = 64;
    private static readonly int[] Canais = [1, 16, 32, 64, 64];
    private static readonly Lazy<DetectorRisada> Embutido = new(() =>
    {
        using var s = typeof(DetectorRisada).Assembly.GetManifestResourceStream("Transcritor.Dublagem.Recursos.risada.bin")
            ?? throw new InvalidOperationException("Recurso risada.bin não encontrado.");
        using var m = new MemoryStream();
        s.CopyTo(m);
        return new DetectorRisada(m.ToArray());
    });

    private readonly List<Rede> _redes = [];
    private readonly double[] _janelaHann = new double[Nfft];
    private readonly double[] _cos = new double[Nfft * Bins], _sen = new double[Nfft * Bins];

    /// <summary>Pesos de uma rede: banco mel, 4 blocos conv (BatchNorm dobrado) e a camada final.</summary>
    private sealed record Rede(float[] Banco, float[][] Pesos, float[][] Vieses, float[] Final, float Vies);

    /// <summary>Lê "RIS1" (limiar e uma rede) ou "RIS2" (limiar, número de redes e as redes).</summary>
    internal DetectorRisada(byte[] dados)
    {
        if (dados.Length < 8 || dados[0] != 'R' || dados[1] != 'I' || dados[2] != 'S' || (dados[3] != '1' && dados[3] != '2'))
        {
            throw new InvalidDataException("risada.bin sem o cabeçalho RIS1 ou RIS2.");
        }

        var pos = 4;
        float Ler() { var v = BinaryPrimitives.ReadSingleLittleEndian(dados.AsSpan(pos)); pos += 4; return v; }
        float[] LerVarios(int n) { var v = new float[n]; for (var i = 0; i < n; i++) { v[i] = Ler(); } return v; }
        Limiar = Ler();
        var quantas = 1;
        if (dados[3] == '2')
        {
            quantas = BinaryPrimitives.ReadInt32LittleEndian(dados.AsSpan(pos));
            pos += 4;
        }

        for (var r = 0; r < quantas; r++)
        {
            var banco = LerVarios(Bins * Mels);
            var pesos = new float[4][];
            var vieses = new float[4][];
            for (var b = 0; b < 4; b++)
            {
                pesos[b] = LerVarios(Canais[b + 1] * Canais[b] * 9);
                vieses[b] = LerVarios(Canais[b + 1]);
            }

            var final = LerVarios(Canais[4]);
            _redes.Add(new Rede(banco, pesos, vieses, final, Ler()));
        }

        if (pos != dados.Length)
        {
            throw new InvalidDataException($"risada.bin com tamanho inesperado ({dados.Length} bytes, lidos {pos}).");
        }

        for (var n = 0; n < Nfft; n++)
        {
            _janelaHann[n] = 0.5 - (0.5 * Math.Cos(2 * Math.PI * n / Nfft)); // hann periódica, como torch.hann_window
            for (var k = 0; k < Bins; k++)
            {
                _cos[(k * Nfft) + n] = Math.Cos(2 * Math.PI * k * n / Nfft);
                _sen[(k * Nfft) + n] = Math.Sin(2 * Math.PI * k * n / Nfft);
            }
        }
    }

    /// <summary>O detector embutido na lib.</summary>
    internal static DetectorRisada Padrao => Embutido.Value;

    public double Limiar { get; }

    /// <summary>Quantas redes precisam concordar.</summary>
    internal int Redes => _redes.Count;

    public double Probabilidade(ReadOnlySpan<short> voz, int taxa, double inicio, double fim)
    {
        var de = Math.Max(0, inicio - Janela);
        var ate = fim + Janela;
        var i0 = Math.Min(voz.Length, (int)(de * taxa));
        var i1 = Math.Min(voz.Length, (int)(ate * taxa));
        var x = Reamostrar(voz[i0..i1], taxa, Taxa);
        var n = (int)(Janela * Taxa);
        var centros = new List<double>();
        if (fim - inicio > Janela)
        {
            for (var c = inicio; c <= fim + 1e-9; c += Passo)
            {
                centros.Add(c);
            }
        }
        else
        {
            centros.Add((inicio + fim) / 2);
        }

        var maior = new double[_redes.Count];
        var trecho = new float[n];
        foreach (var c in centros)
        {
            var a = (int)((c - (Janela / 2) - (i0 / (double)taxa)) * Taxa);
            Array.Clear(trecho);
            for (var k = 0; k < n; k++)
            {
                var j = a + k;
                if (j >= 0 && j < x.Length)
                {
                    trecho[k] = x[j];
                }
            }

            for (var r = 0; r < _redes.Count; r++)
            {
                maior[r] = Math.Max(maior[r], 1 / (1 + Math.Exp(-Logit(trecho, r))));
            }
        }

        // Cada rede vale pela melhor janela; o som só é risada se todas concordam.
        return maior.Min();
    }

    /// <summary>Logit da rede <paramref name="r"/> para uma janela de 0,96 s a 16 kHz (amostras em −1..1).</summary>
    internal double Logit(ReadOnlySpan<float> janela, int r = 0)
    {
        var rede = _redes[r];
        var m = LogMel(janela, rede.Banco);
        var quadros = m.Length / Mels;
        double soma = 0, soma2 = 0;
        foreach (var v in m)
        {
            soma += v;
        }

        var media = soma / m.Length;
        foreach (var v in m)
        {
            soma2 += (v - media) * (v - media);
        }

        var dp = Math.Sqrt(soma2 / (m.Length - 1)) + 1e-5; // torch.std: com correção de Bessel
        var atual = new float[m.Length];
        for (var i = 0; i < m.Length; i++)
        {
            atual[i] = (float)((m[i] - media) / dp);
        }

        var (h, w) = (Mels, quadros);
        for (var b = 0; b < 4; b++)
        {
            (atual, h, w) = Bloco(atual, Canais[b], Canais[b + 1], h, w, rede.Pesos[b], rede.Vieses[b]);
        }

        var logit = (double)rede.Vies;
        for (var c = 0; c < Canais[4]; c++)
        {
            double s = 0;
            for (var k = 0; k < h * w; k++)
            {
                s += atual[(c * h * w) + k];
            }

            logit += rede.Final[c] * (s / (h * w));
        }

        return logit;
    }

    /// <summary>log(mel + 1e-6) como torchaudio.MelSpectrogram (centro com reflexão, hann periódica, potência 2): [64 × quadros].</summary>
    private float[] LogMel(ReadOnlySpan<float> x, float[] banco)
    {
        var meio = Nfft / 2;
        var p = new float[x.Length + Nfft];
        for (var i = 0; i < p.Length; i++)
        {
            var j = i - meio;
            if (j < 0)
            {
                j = -j;
            }
            else if (j >= x.Length)
            {
                j = (2 * (x.Length - 1)) - j;
            }

            p[i] = x[Math.Clamp(j, 0, x.Length - 1)];
        }

        var quadros = 1 + (x.Length / Salto);
        var saida = new float[Mels * quadros];
        var espectro = new double[Bins];
        var q = new double[Nfft];
        for (var t = 0; t < quadros; t++)
        {
            for (var n = 0; n < Nfft; n++)
            {
                q[n] = p[(t * Salto) + n] * _janelaHann[n];
            }

            for (var k = 0; k < Bins; k++)
            {
                double re = 0, im = 0;
                var o = k * Nfft;
                for (var n = 0; n < Nfft; n++)
                {
                    re += q[n] * _cos[o + n];
                    im -= q[n] * _sen[o + n];
                }

                espectro[k] = (re * re) + (im * im);
            }

            for (var mm = 0; mm < Mels; mm++)
            {
                double s = 0;
                for (var k = 0; k < Bins; k++)
                {
                    s += espectro[k] * banco[(k * Mels) + mm];
                }

                saida[(mm * quadros) + t] = (float)Math.Log(s + 1e-6);
            }
        }

        return saida;
    }

    /// <summary>Conv 3×3 (preenchimento 1, BatchNorm dobrado) → ReLU → MaxPool 2×2 (piso).</summary>
    private static (float[] Saida, int H, int W) Bloco(float[] entrada, int ci, int co, int h, int w, float[] pesos, float[] vieses)
    {
        var conv = new float[co * h * w];
        for (var o = 0; o < co; o++)
        {
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var s = vieses[o];
                    for (var i = 0; i < ci; i++)
                    {
                        var baseP = ((o * ci) + i) * 9;
                        var baseE = i * h * w;
                        for (var dy = -1; dy <= 1; dy++)
                        {
                            var yy = y + dy;
                            if (yy < 0 || yy >= h)
                            {
                                continue;
                            }

                            for (var dx = -1; dx <= 1; dx++)
                            {
                                var xx = x + dx;
                                if (xx >= 0 && xx < w)
                                {
                                    s += pesos[baseP + ((dy + 1) * 3) + dx + 1] * entrada[baseE + (yy * w) + xx];
                                }
                            }
                        }
                    }

                    conv[(o * h * w) + (y * w) + x] = Math.Max(0, s);
                }
            }
        }

        int h2 = h / 2, w2 = w / 2;
        var saida = new float[co * h2 * w2];
        for (var o = 0; o < co; o++)
        {
            for (var y = 0; y < h2; y++)
            {
                for (var x = 0; x < w2; x++)
                {
                    var b = (o * h * w) + (2 * y * w) + (2 * x);
                    saida[(o * h2 * w2) + (y * w2) + x] = Math.Max(Math.Max(conv[b], conv[b + 1]), Math.Max(conv[b + w], conv[b + w + 1]));
                }
            }
        }

        return (saida, h2, w2);
    }

    /// <summary>Muda a taxa com seno cardinal janelado (16 zeros de cada lado, corte abaixo da menor metade das taxas); amostras em −1..1.</summary>
    internal static float[] Reamostrar(ReadOnlySpan<short> x, int de, int para)
    {
        var razao = de / (double)para;
        var n = (int)(x.Length / razao);
        var y = new float[n];
        var corte = Math.Min(1.0, para / (double)de) * 0.95;
        const int Lados = 16;
        var alcance = (int)Math.Ceiling(Lados / corte);
        for (var i = 0; i < n; i++)
        {
            var t = i * razao;
            var c = (int)t;
            double s = 0;
            for (var k = c - alcance + 1; k <= c + alcance; k++)
            {
                if (k < 0 || k >= x.Length)
                {
                    continue;
                }

                var d = t - k;
                var a = d * corte;
                var sinc = Math.Abs(a) < 1e-9 ? 1 : Math.Sin(Math.PI * a) / (Math.PI * a);
                var jan = Math.Abs(d) >= alcance ? 0 : 0.5 + (0.5 * Math.Cos(Math.PI * d / alcance));
                s += x[k] / 32768.0 * corte * sinc * jan;
            }

            y[i] = (float)s;
        }

        return y;
    }
}
