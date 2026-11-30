using System.Buffers.Binary;

namespace Transcritor.Dublagem;

/// <summary>
/// Sala para a voz dublada: a voz gerada é seca (gravada sem sala) e, no filme, soava "como se estivesse sendo gravado
/// no microfone". No Malcolm (S01E01, 10 min, voz separada pelo Demucs, mediana em ~200 fins de fala), a voz original
/// cai −23 dB 50 ms depois do fim da fala e −28,5 dB em 100 ms (a dublagem profissional, −24 e −29); a da lib, −28 e
/// −35. Uma resposta de sala curta (ruído com decaimento exponencial) somada à voz direta deixa a cauda em −22 e −30
/// (simulado na voz separada da v18).
/// </summary>
internal static class Sala
{
    /// <summary>Padrão de <see cref="OpcoesDublagem.ReverberacaoSala"/> (segundos). Simulado: 0,25 s deixava a cauda curta (−34 dB em 100 ms); 0,5 s, longa demais em 150–200 ms.</summary>
    internal const double Reverberacao = 0.35;

    /// <summary>Padrão de <see cref="OpcoesDublagem.NivelSala"/> (dB). Simulado: −12 já passava da original (−20 dB em 50 ms).</summary>
    internal const double Nivel = -16;

    /// <summary>
    /// Frequência de corte (Hz) do passa-baixas de 1ª ordem na cauda. Ruído branco puro deixava a cauda com o agudo no
    /// nível do médio (−0,1 dB entre acima de 6 kHz e 300–3000 Hz), e com a sala mais forte (−13 dB) o usuário ouviu
    /// "chiado"; numa sala de verdade o agudo morre antes (no Malcolm a cauda do original perde 20 dB de agudo). Com o
    /// corte em 4 kHz o agudo da cauda cai 5,2 dB (medido numa fala do cache, v24).
    /// </summary>
    internal const double CorteCauda = 4000;

    /// <summary>
    /// Reflexões iniciais (atraso em segundos, nível em dB contra a voz direta), as paredes perto de quem fala. Bancada na
    /// v27 do Malcolm (2:00–3:00, 2026-11-30): com elas, cauda com corte de 3 kHz a −14 dB e a voz 2 dB mais baixa, os
    /// começos de fala que saem do silêncio de golpe caíram de 44 para 21 por minuto (o ator 33, a profissional 22) e o
    /// nível ficou o do ator; a cauda já era mais longa que a do ator, e alongá-la não mudava isso.
    /// </summary>
    internal static readonly (double Atraso, double Nivel)[] Reflexoes = [(0.007, -9), (0.013, -11), (0.021, -13), (0.034, -15)];

    /// <summary>Atraso da primeira reflexão (segundos).</summary>
    internal const double Atraso = 0.005;

    /// <summary>Duração da resposta (segundos): depois disso a reverberação já caiu mais de 60 dB.</summary>
    internal const double Duracao = 0.6;

    /// <summary>
    /// Resposta ao impulso da sala (WAV 16 bits mono na <paramref name="taxa"/>): o impulso direto (amplitude ~1) e a
    /// reverberação, ruído com semente fixa (a mesma sala em toda dublagem) que cai 60 dB em <paramref name="reverberacao"/>
    /// segundos, com energia <paramref name="nivel"/> dB em relação a ele.
    /// Para o filtro <c>afir</c> do ffmpeg, sem normalizar (<c>gtype=none:irnorm=-1</c>).
    /// </summary>
    internal static byte[] Resposta(int taxa, double reverberacao = Reverberacao, double nivel = Nivel, double corte = CorteCauda, bool reflexoes = false)
    {
        if (reverberacao <= 0 || reverberacao > Duracao)
        {
            throw new ArgumentOutOfRangeException(nameof(reverberacao), reverberacao, $"A reverberação da sala vai de 0 a {Duracao} s.");
        }

        var n = (int)(Duracao * taxa);
        var cauda = new double[n];
        var aleatorio = new Random(1);
        double energia = 0;
        for (var i = (int)(Atraso * taxa); i < n; i++)
        {
            // Ruído gaussiano (Box-Muller) com decaimento de 60 dB em reverberacao segundos.
            var g = Math.Sqrt(-2 * Math.Log(1 - aleatorio.NextDouble())) * Math.Cos(2 * Math.PI * aleatorio.NextDouble());
            cauda[i] = g * Math.Exp(-6.9078 * i / taxa / reverberacao);
        }

        // Agudo amortecido: passa-baixas de 1ª ordem na cauda (o impulso direto fica intacto).
        var alfa = 1 - Math.Exp(-2 * Math.PI * corte / taxa);
        var filtrado = 0.0;
        for (var i = 0; i < n; i++)
        {
            filtrado += alfa * (cauda[i] - filtrado);
            cauda[i] = filtrado;
            energia += cauda[i] * cauda[i];
        }

        var escala = Math.Pow(10, nivel / 20) / Math.Sqrt(energia);
        for (var i = 0; i < n; i++)
        {
            cauda[i] *= escala;
        }

        foreach (var (atraso, db) in reflexoes ? Reflexoes : [])
        {
            cauda[(int)(atraso * taxa)] += Math.Pow(10, db / 20);
        }

        var dados = n * 2;
        var c = new byte[44 + dados];
        "RIFF"u8.CopyTo(c);
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(4), 36 + dados);
        "WAVEfmt "u8.CopyTo(c.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(16), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(20), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(24), taxa);
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(28), taxa * 2);
        BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(32), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(34), 16);
        "data"u8.CopyTo(c.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(40), dados);
        for (var i = 0; i < n; i++)
        {
            var v = i == 0 ? 1.0 : cauda[i];
            BinaryPrimitives.WriteInt16LittleEndian(c.AsSpan(44 + (i * 2)), (short)Math.Clamp(Math.Round(v * 32767), short.MinValue, short.MaxValue));
        }

        return c;
    }
}
