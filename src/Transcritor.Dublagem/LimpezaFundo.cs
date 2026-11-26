using System.Buffers.Binary;
using Transcritor.Arquivo.Midia;
using Transcritor.Core.Erros;

namespace Transcritor.Dublagem;

/// <summary>
/// Limpa o fundo separado pelo Demucs, que deixa um resto da voz original: baixinho, mas audível com fone (o usuário
/// ouviu "o cara falando em inglês no fundo" no 1º minuto do curso, mesmo com o resto a −36 a −63 dB do original e sem
/// nenhuma palavra que o Whisper reconheça). Duas etapas: abaixa o fundo durante as palavras do original (com margem) e
/// silencia o que sobra abaixo de um piso (portão de ruído), deixando só som de verdade (música, efeitos).
/// </summary>
internal static class LimpezaFundo
{
    /// <summary>Margem antes de cada palavra (segundos).</summary>
    internal const double MargemAntes = 0.1;

    /// <summary>Margem depois de cada palavra (segundos).</summary>
    internal const double MargemDepois = 0.15;

    /// <summary>Janela do portão de ruído e das rampas (segundos).</summary>
    internal const double Janela = 0.02;

    /// <summary>
    /// Aplica a limpeza num WAV 16 bits (qualquer número de canais) que começa em <paramref name="inicio"/> segundos da
    /// mídia.
    /// </summary>
    /// <param name="wav">Parte do fundo.</param>
    /// <param name="inicio">Onde a parte começa na mídia (segundos).</param>
    /// <param name="palavras">Intervalos das palavras do original, em segundos da mídia.</param>
    /// <param name="reducaoDb">Quanto abaixar durante as palavras (dB, positivo); 0 não abaixa.</param>
    /// <param name="pisoDbfs">Abaixo disto (dBFS, RMS em janelas de 20 ms) vira silêncio; nulo desliga o portão.</param>
    internal static byte[] Limpar(byte[] wav, double inicio, IReadOnlyList<(double Inicio, double Fim)> palavras, double reducaoDb, double? pisoDbfs)
    {
        var (formato, inicioDados, tamanhoDados) = RecorteWav.LerChunks(wav);
        var canais = BinaryPrimitives.ReadUInt16LittleEndian(formato.AsSpan(2));
        var taxa = BinaryPrimitives.ReadInt32LittleEndian(formato.AsSpan(4));
        var bits = BinaryPrimitives.ReadUInt16LittleEndian(formato.AsSpan(14));
        if (bits != 16 || canais == 0)
        {
            throw new TranscritorException($"Fundo em formato inesperado: {bits} bits, {canais} canal(is).");
        }

        var quadros = (int)(tamanhoDados / (2 * canais));
        var ganho = new float[quadros];
        Array.Fill(ganho, 1f);

        var naFala = (float)Math.Pow(10, -Math.Max(0, reducaoDb) / 20);
        foreach (var (de, ate) in palavras)
        {
            var a = Math.Max(0, (int)((de - MargemAntes - inicio) * taxa));
            var b = Math.Min(quadros, (int)((ate + MargemDepois - inicio) * taxa));
            for (var i = a; i < b; i++)
            {
                ganho[i] = Math.Min(ganho[i], naFala);
            }
        }

        var janela = Math.Max(1, (int)(Janela * taxa));
        if (pisoDbfs is { } piso)
        {
            var limite = 32768.0 * Math.Pow(10, piso / 20);
            for (var j = 0; j < quadros; j += janela)
            {
                var fim = Math.Min(quadros, j + janela);
                double soma = 0;
                for (var i = j; i < fim; i++)
                {
                    for (var c = 0; c < canais; c++)
                    {
                        double x = BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(inicioDados + (((i * canais) + c) * 2)));
                        soma += x * x;
                    }
                }

                if (Math.Sqrt(soma / ((fim - j) * canais)) < limite)
                {
                    Array.Fill(ganho, 0f, j, fim - j);
                }
            }
        }

        Suavizar(ganho, janela);
        var saida = (byte[])wav.Clone();
        for (var i = 0; i < quadros; i++)
        {
            if (ganho[i] >= 0.9999f)
            {
                continue;
            }

            for (var c = 0; c < canais; c++)
            {
                var pos = inicioDados + (((i * canais) + c) * 2);
                var x = BinaryPrimitives.ReadInt16LittleEndian(saida.AsSpan(pos));
                BinaryPrimitives.WriteInt16LittleEndian(saida.AsSpan(pos), (short)Math.Round(x * ganho[i]));
            }
        }

        return saida;
    }

    /// <summary>Média móvel do ganho (rampas de ~20 ms, sem estalos).</summary>
    private static void Suavizar(float[] ganho, int janela)
    {
        if (janela <= 1 || ganho.Length == 0)
        {
            return;
        }

        var copia = (float[])ganho.Clone();
        double soma = 0;
        var meia = janela / 2;
        for (var i = -meia; i < ganho.Length; i++)
        {
            var entra = i + meia;
            if (entra < copia.Length)
            {
                soma += copia[entra];
            }

            var sai = i - meia - 1;
            if (sai >= 0)
            {
                soma -= copia[sai];
            }

            if (i >= 0)
            {
                var n = Math.Min(copia.Length - 1, i + meia) - Math.Max(0, i - meia) + 1;
                ganho[i] = (float)(soma / n);
            }
        }
    }
}
