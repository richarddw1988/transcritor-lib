using System.Buffers.Binary;
using Transcritor.Arquivo.Midia;
using Transcritor.Core.Erros;

namespace Transcritor.Dublagem;

/// <summary>
/// Grava a trilha da voz dublada (WAV 16 bits mono) direto no disco, fala por fala e em ordem: um curso de 6 h a
/// 24 kHz dá ~1 GB, que não precisa caber na memória. As falas chegam já encaixadas (<see cref="EncaixeTempo"/>), sem
/// se sobrepor.
/// </summary>
internal sealed class TrilhaVoz : IDisposable
{
    /// <summary>Fade no fim da fala cortada (segundos).</summary>
    internal const double Fade = 0.06;

    private readonly FileStream _arquivo;
    private readonly int _taxa;
    private long _amostras;

    // Última fala, ainda fora do disco: a seguinte pode começar antes do fim dela (ataque sobre a cauda) e as duas se somam.
    private int[] _pendente = [];
    private long _inicioPendente;

    internal TrilhaVoz(string caminho, int taxa)
    {
        _taxa = taxa;
        _arquivo = new FileStream(caminho, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
        _arquivo.Write(new byte[44]);
    }

    internal double Segundos => Math.Max(_amostras, _inicioPendente + _pendente.Length) / (double)_taxa;

    /// <summary>Põe a fala em <paramref name="inicio"/>, com no máximo <paramref name="duracao"/> segundos (o resto é cortado com fade).</summary>
    /// <param name="wav">WAV 16 bits mono na taxa da trilha.</param>
    /// <param name="inicio">Segundos na trilha; se cair sobre o fim da fala anterior, as duas se somam ali.</param>
    /// <param name="duracao">Máximo de segundos.</param>
    internal void Acrescentar(byte[] wav, double inicio, double duracao)
    {
        var (formato, inicioDados, tamanhoDados) = RecorteWav.LerChunks(wav);
        var canais = BinaryPrimitives.ReadUInt16LittleEndian(formato.AsSpan(2));
        var taxa = BinaryPrimitives.ReadInt32LittleEndian(formato.AsSpan(4));
        var bits = BinaryPrimitives.ReadUInt16LittleEndian(formato.AsSpan(14));
        if (canais != 1 || bits != 16 || taxa != _taxa)
        {
            throw new TranscritorException($"Voz em formato inesperado: {canais} canal(is), {bits} bits, {taxa} Hz (esperado mono, 16 bits, {_taxa} Hz).");
        }

        var total = (int)(tamanhoDados / 2);
        var usar = Math.Min(total, (int)Math.Round(duracao * _taxa));
        var amostras = new int[usar];
        for (var i = 0; i < usar; i++)
        {
            amostras[i] = BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan((int)inicioDados + (i * 2)));
        }

        if (usar < total)
        {
            var fade = Math.Min(usar, (int)(Fade * _taxa));
            for (var i = 0; i < fade; i++)
            {
                var p = usar - fade + i;
                amostras[p] = (int)(amostras[p] * (1 - ((i + 1) / (double)fade)));
            }
        }

        // Nunca antes do começo da fala pendente (o que veio antes dela já está no disco).
        var alvo = Math.Max((long)Math.Round(inicio * _taxa), _inicioPendente);
        var fimPendente = _inicioPendente + _pendente.Length;
        if (alvo >= fimPendente)
        {
            Descarregar();
            _inicioPendente = alvo;
            _pendente = amostras;
            return;
        }

        // Sobre a pendente: grava o que vem antes do alvo e soma o trecho em comum.
        var antes = (int)(alvo - _inicioPendente);
        Gravar(_pendente.AsSpan(0, antes));
        var resto = _pendente.AsSpan(antes);
        var junto = new int[Math.Max(resto.Length, amostras.Length)];
        resto.CopyTo(junto);
        for (var i = 0; i < amostras.Length; i++)
        {
            junto[i] += amostras[i];
        }

        _inicioPendente = alvo;
        _pendente = junto;
    }

    /// <summary>Completa com silêncio até <paramref name="segundos"/> e acerta o cabeçalho.</summary>
    internal void Fechar(double segundos)
    {
        Descarregar();
        var alvo = (long)Math.Round(segundos * _taxa);
        if (alvo > _amostras)
        {
            Silencio(alvo - _amostras);
        }

        var dados = _amostras * 2;
        if (dados > uint.MaxValue - 36)
        {
            throw new TranscritorException("A trilha da voz passou de 4 GB (limite do WAV).");
        }

        var c = new byte[44];
        "RIFF"u8.CopyTo(c);
        BinaryPrimitives.WriteUInt32LittleEndian(c.AsSpan(4), (uint)(36 + dados));
        "WAVE"u8.CopyTo(c.AsSpan(8));
        "fmt "u8.CopyTo(c.AsSpan(12));
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(16), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(20), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(24), _taxa);
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(28), _taxa * 2);
        BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(32), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(34), 16);
        "data"u8.CopyTo(c.AsSpan(36));
        BinaryPrimitives.WriteUInt32LittleEndian(c.AsSpan(40), (uint)dados);
        _arquivo.Position = 0;
        _arquivo.Write(c);
        _arquivo.Flush();
    }

    public void Dispose() => _arquivo.Dispose();

    /// <summary>Grava a fala pendente (com o silêncio antes dela).</summary>
    private void Descarregar()
    {
        if (_pendente.Length == 0)
        {
            return;
        }

        Gravar(_pendente);
        _pendente = [];
    }

    private void Gravar(ReadOnlySpan<int> amostras)
    {
        if (_inicioPendente > _amostras)
        {
            Silencio(_inicioPendente - _amostras);
        }

        var bytes = new byte[amostras.Length * 2];
        for (var i = 0; i < amostras.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i * 2), (short)Math.Clamp(amostras[i], short.MinValue, short.MaxValue));
        }

        _arquivo.Write(bytes);
        _amostras += amostras.Length;
        _inicioPendente = _amostras;
    }

    private void Silencio(long amostras)
    {
        var bloco = new byte[Math.Min(amostras * 2, 1 << 16)];
        for (var falta = amostras * 2; falta > 0; falta -= bloco.Length)
        {
            _arquivo.Write(bloco, 0, (int)Math.Min(bloco.Length, falta));
        }

        _amostras += amostras;
    }

    /// <summary>Duração de um WAV 16 bits (segundos).</summary>
    internal static double Duracao(byte[] wav)
    {
        var (formato, _, tamanhoDados) = RecorteWav.LerChunks(wav);
        var alinhamento = BinaryPrimitives.ReadUInt16LittleEndian(formato.AsSpan(12));
        var taxa = BinaryPrimitives.ReadInt32LittleEndian(formato.AsSpan(4));
        return alinhamento == 0 || taxa <= 0 ? 0 : tamanhoDados / alinhamento / (double)taxa;
    }
}
