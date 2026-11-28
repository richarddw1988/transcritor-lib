using System.Buffers.Binary;
using Transcritor.Arquivo.Midia;
using Transcritor.Core.Erros;

namespace Transcritor.Dublagem;

/// <summary>
/// Limpa o fundo separado pelo Demucs, que deixa um resto da voz original: baixinho, mas audível com fone (o usuário
/// ouviu "o cara falando em inglês no fundo" no 1º minuto do curso, mesmo com o resto a −36 a −63 dB do original e sem
/// nenhuma palavra que o Whisper reconheça). Abaixa o fundo durante as palavras do original (com margem) e silencia o
/// que sobra abaixo de um piso (portão de ruído), deixando só som de verdade (música, efeitos).
/// <para>
/// Com a mistura original (filmes), a limpeza fica só onde ela serve: nas palavras, o fundo só abaixa onde é fraco perto
/// da voz (quase só resto dela); o portão só age dentro das falas e onde o fundo é resto; e fora delas volta o som original inteiro, com o que
/// o separador tira junto da voz sem ter o que dublar (grito, risada, canto). No Malcolm (S01E01, 10 min) o fundo da v14
/// ficava 21 dB abaixo do original nas falas (a dublagem profissional, 2 dB), e gritos da abertura e o canto do tema
/// sumiam: o usuário ouviu "sem a música os personagens simplesmente estão conversando" e "sem eles parece mudo".
/// </para>
/// </summary>
internal static class LimpezaFundo
{
    /// <summary>Margem antes de cada palavra (segundos).</summary>
    internal const double MargemAntes = 0.1;

    /// <summary>Margem depois de cada palavra (segundos).</summary>
    internal const double MargemDepois = 0.15;

    /// <summary>Margem antes de cada fala dublada em que o som original de fora das falas já não entra (segundos).</summary>
    internal const double MargemFalaAntes = 0.15;

    /// <summary>
    /// Margem depois de cada fala dublada em que o som original de fora das falas ainda não entra (segundos): a voz
    /// dublada pode passar do fim previsto (<see cref="OpcoesDublagem.FolgaFim"/>, atraso).
    /// </summary>
    internal const double MargemFalaDepois = 0.3;

    /// <summary>Janela do portão de ruído e das rampas (segundos).</summary>
    internal const double Janela = 0.02;

    /// <summary>Janela em que se compara o fundo com a voz original para decidir se ele é música ou resto da voz (segundos).</summary>
    internal const double JanelaDecisao = 0.1;

    /// <summary>Rampa entre o som original inteiro e o fundo limpo, na entrada e na saída das falas (segundos).</summary>
    internal const double RampaFala = 0.05;

    /// <summary>
    /// Fundo a até isto abaixo da voz original (dB), numa palavra, é música ou efeito e fica. Nas palavras do Malcolm
    /// (janelas de 0,1 s) o fundo se divide em dois grupos: metade fica a até 20 dB da voz (música, efeitos) e um quarto
    /// fica 32 a 41 dB abaixo, no nível do resto que o separador deixa (cena sem música). Com 20 dB, a música de 0:33 a
    /// 0:35 (fundo 21 dB abaixo de uma voz alta) caía 14 dB a cada palavra em inglês e voltava entre elas: o usuário
    /// ouviu "a música não está alinhada com a voz". Com 30, o resto (32 a 41 dB abaixo no Malcolm, 36 a 63 no curso)
    /// ainda abaixa.
    /// </summary>
    internal const double MusicaSobreResto = 30;

    /// <summary>
    /// Aplica a limpeza num WAV 16 bits (qualquer número de canais) que começa em <paramref name="inicio"/> segundos da
    /// mídia.
    /// </summary>
    /// <param name="wav">Parte do fundo.</param>
    /// <param name="inicio">Onde a parte começa na mídia (segundos).</param>
    /// <param name="palavras">Intervalos das palavras do original, em segundos da mídia.</param>
    /// <param name="reducaoDb">Quanto abaixar durante as palavras (dB, positivo); 0 não abaixa.</param>
    /// <param name="pisoDbfs">Abaixo disto (dBFS, RMS em janelas de 20 ms) vira silêncio; nulo desliga o portão.</param>
    /// <param name="mistura">
    /// A mesma parte da faixa original (mesma taxa e canais), ou nulo. Com ela, nas palavras só abaixa o fundo que fica
    /// mais de <see cref="MusicaSobreResto"/> dB abaixo da voz (a mistura menos o fundo), e o portão só age nesse fundo.
    /// </param>
    /// <param name="falas">
    /// Intervalos das falas dubladas (segundos da mídia), ou nulo. Com eles o portão só age dentro das falas e, com a
    /// <paramref name="mistura"/>, fora delas sai a mistura original inteira.
    /// </param>
    internal static byte[] Limpar(
        byte[] wav, double inicio, IReadOnlyList<(double Inicio, double Fim)> palavras, double reducaoDb, double? pisoDbfs,
        byte[]? mistura = null, IReadOnlyList<(double Inicio, double Fim)>? falas = null)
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
        var inicioMistura = MesmoFormato(mistura, formato, quadros);
        int Pos(int quadro, int canal) => ((quadro * canais) + canal) * 2;
        double Fundo(int quadro, int canal) => BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(inicioDados + Pos(quadro, canal)));
        double Mistura(int quadro, int canal) => BinaryPrimitives.ReadInt16LittleEndian(mistura.AsSpan(inicioMistura + Pos(quadro, canal)));

        var ganho = new float[quadros];
        Array.Fill(ganho, 1f);

        // Onde o fundo é música (forte perto da voz), a palavra não o abaixa.
        var decisao = Math.Max(1, (int)(JanelaDecisao * taxa));
        var musica = new bool[(quadros / decisao) + 1];
        if (inicioMistura >= 0)
        {
            var limiar = Math.Pow(10, -MusicaSobreResto / 10);
            for (var j = 0; j < musica.Length; j++)
            {
                double somaFundo = 0, somaVoz = 0;
                for (var i = j * decisao; i < Math.Min(quadros, (j + 1) * decisao); i++)
                {
                    for (var c = 0; c < canais; c++)
                    {
                        var f = Fundo(i, c);
                        var v = Mistura(i, c) - f;
                        somaFundo += f * f;
                        somaVoz += v * v;
                    }
                }

                musica[j] = somaFundo > 0 && somaFundo >= somaVoz * limiar;
            }
        }

        var naFala = (float)Math.Pow(10, -Math.Max(0, reducaoDb) / 20);
        foreach (var (a, b) in Quadros(palavras, MargemAntes, MargemDepois, inicio, taxa, quadros))
        {
            for (var i = a; i < b; i++)
            {
                if (!musica[i / decisao])
                {
                    ganho[i] = Math.Min(ganho[i], naFala);
                }
            }
        }

        var dentro = new bool[quadros];
        if (falas is null)
        {
            Array.Fill(dentro, true);
        }
        else
        {
            foreach (var (a, b) in Quadros(falas, MargemFalaAntes, MargemFalaDepois, inicio, taxa, quadros))
            {
                Array.Fill(dentro, true, a, b - a);
            }
        }

        var janela = Math.Max(1, (int)(Janela * taxa));
        if (pisoDbfs is { } piso)
        {
            var limite = 32768.0 * Math.Pow(10, piso / 20);
            for (var j = 0; j < quadros; j += janela)
            {
                var fim = Math.Min(quadros, j + janela);
                // Com a mistura, o portão só age onde o fundo é resto da voz: o ambiente de uma cena (−50 a −60 dBFS,
                // 64% do fundo dos 3 primeiros minutos do Malcolm) sumia dentro das falas e voltava fora delas, e a voz
                // dublada ficava seca, "como se estivesse sendo gravado no microfone".
                if (!dentro[j] || (inicioMistura >= 0 && musica[j / decisao]))
                {
                    continue;
                }

                double soma = 0;
                for (var i = j; i < fim; i++)
                {
                    for (var c = 0; c < canais; c++)
                    {
                        var x = Fundo(i, c);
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

        // Peso da mistura original: 1 fora das falas, 0 dentro, com rampa.
        float[]? original = null;
        if (inicioMistura >= 0 && falas is not null)
        {
            original = new float[quadros];
            for (var i = 0; i < quadros; i++)
            {
                original[i] = dentro[i] ? 0f : 1f;
            }

            Suavizar(original, Math.Max(1, (int)(RampaFala * taxa)));
        }

        var saida = (byte[])wav.Clone();
        for (var i = 0; i < quadros; i++)
        {
            var peso = original?[i] ?? 0f;
            if (ganho[i] >= 0.9999f && peso <= 0.0001f)
            {
                continue;
            }

            for (var c = 0; c < canais; c++)
            {
                var x = (Fundo(i, c) * ganho[i] * (1 - peso)) + (peso > 0 ? Mistura(i, c) * peso : 0);
                BinaryPrimitives.WriteInt16LittleEndian(saida.AsSpan(inicioDados + Pos(i, c)), (short)Math.Clamp(Math.Round(x), short.MinValue, short.MaxValue));
            }
        }

        return saida;
    }

    /// <summary>Início dos dados da mistura se ela tem o formato do fundo e pelo menos os mesmos quadros; senão −1.</summary>
    private static int MesmoFormato(byte[]? mistura, byte[] formatoFundo, int quadros)
    {
        if (mistura is null)
        {
            return -1;
        }

        var (formato, inicioDados, tamanhoDados) = RecorteWav.LerChunks(mistura);
        var canais = BinaryPrimitives.ReadUInt16LittleEndian(formato.AsSpan(2));
        var mesmo = canais > 0
            && canais == BinaryPrimitives.ReadUInt16LittleEndian(formatoFundo.AsSpan(2))
            && BinaryPrimitives.ReadInt32LittleEndian(formato.AsSpan(4)) == BinaryPrimitives.ReadInt32LittleEndian(formatoFundo.AsSpan(4))
            && BinaryPrimitives.ReadUInt16LittleEndian(formato.AsSpan(14)) == 16
            && Math.Min(tamanhoDados, mistura.Length - inicioDados) / (2 * canais) >= quadros;
        return mesmo ? inicioDados : -1;
    }

    /// <summary>Intervalos (segundos da mídia, com margens) em quadros da parte, já recortados nela.</summary>
    private static IEnumerable<(int A, int B)> Quadros(
        IReadOnlyList<(double Inicio, double Fim)> intervalos, double antes, double depois, double inicio, int taxa, int quadros)
    {
        foreach (var (de, ate) in intervalos)
        {
            var a = Math.Max(0, (int)((de - antes - inicio) * taxa));
            var b = Math.Min(quadros, (int)((ate + depois - inicio) * taxa));
            if (b > a)
            {
                yield return (a, b);
            }
        }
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
