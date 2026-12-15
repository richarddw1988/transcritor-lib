using System.Globalization;
using Microsoft.Extensions.Options;
using Transcritor.Arquivo;
using Transcritor.Arquivo.Midia;
using Transcritor.Core.Erros;
using Transcritor.Core.Processos;

namespace Transcritor.Dublagem;

/// <summary>O que a dublagem pede ao ffmpeg: recortes do áudio original, partes para o separador e a mixagem final.</summary>
internal sealed class FfmpegDublagem(IExecutorProcesso executor, IOptions<OpcoesArquivo> opcoes)
{
    private readonly OpcoesArquivo _opcoes = opcoes.Value;

    private static string N(double valor) => valor.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>Trecho da faixa como WAV 16 bits na taxa e nos canais pedidos.</summary>
    /// <param name="midia">Mídia original.</param>
    /// <param name="faixa">Índice da faixa de áudio.</param>
    /// <param name="inicio">Início do trecho (segundos).</param>
    /// <param name="duracao">Duração do trecho (segundos).</param>
    /// <param name="taxa">Amostras por segundo da saída.</param>
    /// <param name="canais">Canais da saída (ignorado com <paramref name="central"/>).</param>
    /// <param name="temporario">Arquivo de trabalho (apagado no fim).</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    /// <param name="central">Só o canal central (diálogo dos filmes 5.1/7.1) em vez da mistura dos canais.</param>
    internal async Task<byte[]> RecortarAsync(
        string midia, int faixa, double inicio, double duracao, int taxa, int canais, string temporario, CancellationToken cancellationToken,
        bool central = false)
    {
        string[] mistura = central ? ["-af", "pan=mono|c0=FC"] : ["-ac", canais.ToString(CultureInfo.InvariantCulture)];
        await RodarAsync(
            [
                "-hide_banner", "-nostdin", "-y", "-ss", N(inicio), "-t", N(duracao), "-i", midia,
                "-map", $"0:a:{faixa.ToString(CultureInfo.InvariantCulture)}", "-vn",
                .. mistura, "-ar", taxa.ToString(CultureInfo.InvariantCulture),
                "-c:a", "pcm_s16le", "-f", "wav", temporario,
            ],
            $"recortar o áudio de '{midia}'",
            cancellationToken).ConfigureAwait(false);
        try
        {
            return await File.ReadAllBytesAsync(temporario, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(temporario);
        }
    }

    /// <summary>Passa o WAV pelo filtro de áudio <paramref name="filtro"/> do ffmpeg (mesma taxa, 16 bits).</summary>
    internal async Task<byte[]> FiltrarAsync(byte[] wav, string filtro, string pasta, CancellationToken cancellationToken)
    {
        var entrada = Path.Combine(pasta, "filtro-entrada.wav");
        var saida = Path.Combine(pasta, "filtro-saida.wav");
        await File.WriteAllBytesAsync(entrada, wav, cancellationToken).ConfigureAwait(false);
        try
        {
            await RodarAsync(
                ["-hide_banner", "-nostdin", "-y", "-i", entrada, "-af", filtro, "-c:a", "pcm_s16le", "-f", "wav", saida],
                "filtrar a voz",
                cancellationToken).ConfigureAwait(false);
            return await File.ReadAllBytesAsync(saida, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(entrada);
            File.Delete(saida);
        }
    }

    /// <summary>
    /// Muda o ritmo da fala sem mudar o tom (filtro atempo), para ela durar o tempo do original: <paramref name="fator"/>
    /// acima de 1 acelera, abaixo desacelera. Medido em 30 falas do Malcolm (WER pelo Whisper): 1,2% na natural e de 0,4%
    /// a 1,2% de 0,85× a 1,5×; pedir a duração ao OmniVoice dava 7,5–8,7% mais lenta e 19% a 1,15× (e não saía na duração).
    /// </summary>
    internal async Task<byte[]> MudarRitmoAsync(byte[] wav, double fator, string pasta, CancellationToken cancellationToken)
    {
        var entrada = Path.Combine(pasta, "ritmo-entrada.wav");
        var saida = Path.Combine(pasta, "ritmo-saida.wav");
        await File.WriteAllBytesAsync(entrada, wav, cancellationToken).ConfigureAwait(false);
        try
        {
            await RodarAsync(
                [
                    "-hide_banner", "-nostdin", "-y", "-i", entrada, "-af", "atempo=" + fator.ToString("0.####", CultureInfo.InvariantCulture),
                    "-c:a", "pcm_s16le", "-f", "wav", saida,
                ],
                "mudar o ritmo da voz",
                cancellationToken).ConfigureAwait(false);
            return await File.ReadAllBytesAsync(saida, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(entrada);
            File.Delete(saida);
        }
    }

    /// <summary>
    /// Desloca o tom do WAV em <paramref name="semitons"/>, sem mudar a duração e preservando o timbre (filtro
    /// <c>rubberband</c>, formantes preservados).
    /// </summary>
    internal async Task<byte[]> MudarTomAsync(byte[] wav, double semitons, string pasta, CancellationToken cancellationToken)
    {
        var entrada = Path.Combine(pasta, "tom-entrada.wav");
        var saida = Path.Combine(pasta, "tom-saida.wav");
        await File.WriteAllBytesAsync(entrada, wav, cancellationToken).ConfigureAwait(false);
        try
        {
            var razao = Math.Pow(2, semitons / 12).ToString("0.######", CultureInfo.InvariantCulture);
            await RodarAsync(
                [
                    "-hide_banner", "-nostdin", "-y", "-i", entrada, "-af", $"rubberband=pitch={razao}:formant=preserved:pitchq=quality",
                    "-c:a", "pcm_s16le", "-f", "wav", saida,
                ],
                "mudar o tom da voz",
                cancellationToken).ConfigureAwait(false);
            return await File.ReadAllBytesAsync(saida, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(entrada);
            File.Delete(saida);
        }
    }

    /// <summary>
    /// Grava a faixa inteira em PCM 16 bits mono cru (sem cabeçalho: a amostra do segundo t fica em t × taxa × 2), para
    /// ler trechos sem carregar tudo na memória (6 h a 8 kHz dão ~350 MB).
    /// </summary>
    internal Task ExtrairPcmAsync(string midia, int faixa, int taxa, bool central, string arquivo, CancellationToken cancellationToken)
    {
        string[] mistura = central
            ? ["-af", $"{CanaisAudio.InicioNoTempoDoArquivo},pan=mono|c0=FC"]
            : ["-af", CanaisAudio.InicioNoTempoDoArquivo, "-ac", "1"];
        return RodarAsync(
            [
                "-hide_banner", "-nostdin", "-y", "-i", midia, "-map", $"0:a:{faixa.ToString(CultureInfo.InvariantCulture)}", "-vn",
                .. mistura, "-ar", taxa.ToString(CultureInfo.InvariantCulture), "-c:a", "pcm_s16le", "-f", "s16le", arquivo,
            ],
            $"extrair o áudio de '{midia}'",
            cancellationToken);
    }

    /// <summary>
    /// Grava a mídia dublada: vídeo copiado, a faixa dublada (fundo + voz) como padrão e as faixas originais depois.
    /// </summary>
    /// <param name="midia">Mídia original.</param>
    /// <param name="faixa">Faixa do idioma falado (fundo quando não há partes separadas).</param>
    /// <param name="partesFundo">WAVs do fundo sem a voz, em ordem; vazio = usa a faixa original com <paramref name="volumeOriginal"/>.</param>
    /// <param name="volumeOriginal">Volume da faixa original sob a voz quando não há partes do fundo.</param>
    /// <param name="voz">Trilha da voz dublada.</param>
    /// <param name="destino">Idioma da dublagem ("pt"/"en").</param>
    /// <param name="saida">Arquivo de saída (a extensão escolhe o contêiner).</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    /// <param name="abaixarFundoNaFala">Abaixa o fundo enquanto a voz dublada fala (ver <see cref="OpcoesDublagem.AbaixarFundoNaFala"/>).</param>
    /// <param name="filtroVoz">Filtro do ffmpeg aplicado à voz antes de mixar (equalização do <see cref="Timbre"/>); nulo = nenhum.</param>
    /// <param name="volumeVoz">Ganho da voz (dB) para ela ficar no volume da voz original (<see cref="VozGerada.GanhoVolumeVoz"/>); nulo = nenhum.</param>
    /// <param name="salaVoz">Resposta da sala (<see cref="Sala.Resposta"/>, WAV na taxa da trilha da voz) convolvida com a voz; nulo = voz seca.</param>
    internal async Task MixarAsync(
        string midia, int faixa, IReadOnlyList<string> partesFundo, double volumeOriginal, string voz, string destino, string saida,
        CancellationToken cancellationToken, bool abaixarFundoNaFala = true, string? filtroVoz = null, double? volumeVoz = null,
        string? salaVoz = null)
    {
        var lista = saida + ".fundo.txt";
        var argumentos = new List<string> { "-hide_banner", "-nostdin", "-y", "-i", midia };
        if (partesFundo.Count > 0)
        {
            await File.WriteAllLinesAsync(
                lista, partesFundo.Select(p => $"file '{Path.GetFullPath(p).Replace("'", "'\\''", StringComparison.Ordinal)}'"), cancellationToken)
                .ConfigureAwait(false);
            argumentos.AddRange(["-f", "concat", "-safe", "0", "-i", lista]);
        }

        var fundo = partesFundo.Count > 0 ? "[1:a]" : $"[0:a:{faixa.ToString(CultureInfo.InvariantCulture)}]volume={N(volumeOriginal)},";

        var entradaVoz = partesFundo.Count > 0 ? 2 : 1;
        argumentos.AddRange(["-i", voz]);
        var ganhoVoz = volumeVoz is { } g && Math.Abs(g) >= 0.1 ? $"volume={N(g)}dB," : string.Empty;
        var vozTratada = $"[{entradaVoz}:a]{(filtroVoz is null ? string.Empty : filtroVoz + ",")}{ganhoVoz}";
        if (salaVoz is not null)
        {
            // Convolução sem normalizar a resposta: o impulso direto mantém o volume da voz e a cauda vem por cima.
            argumentos.AddRange(["-i", salaVoz]);
            vozTratada += $"anull[vs];[vs][{(entradaVoz + 1).ToString(CultureInfo.InvariantCulture)}:a]afir=gtype=none:irnorm=-1,";
        }

        var filtro = $"{fundo}aresample=48000,aformat=channel_layouts=stereo[f];" +
            $"{vozTratada}aresample=48000,aformat=channel_layouts=stereo[v];" +
            (abaixarFundoNaFala
                // Leve, como a dublagem profissional (o fundo cai ~2 dB na fala): o ratio 8 tirava a música das falas.
                ? "[v]asplit=2[v1][v2];[f][v1]sidechaincompress=threshold=0.05:ratio=2:attack=15:release=350:level_sc=1[fd];" +
                  "[fd][v2]amix=inputs=2:normalize=0:duration=longest[d]"
                : "[f][v]amix=inputs=2:normalize=0:duration=longest[d]");
        var idioma = destino == "pt" ? "por" : "eng";
        var titulo = destino == "pt" ? "Português (dublado)" : "English (dubbed)";
        var mkv = saida.EndsWith(".mkv", StringComparison.OrdinalIgnoreCase);
        argumentos.AddRange(
        [
            "-filter_complex", filtro,
            "-map", "0:v?", "-map", "[d]", "-map", "0:a",
        ]);
        if (mkv)
        {
            argumentos.AddRange(["-map", "0:s?", "-c:s", "copy"]);
        }

        argumentos.AddRange(
        [
            "-c:v", "copy", "-c:a", "copy", "-c:a:0", "aac", "-b:a:0", "192k",
            // mp4 guarda o nome da faixa em handler_name; mkv, em title.
            "-metadata:s:a:0", $"language={idioma}", "-metadata:s:a:0", $"title={titulo}", "-metadata:s:a:0", $"handler_name={titulo}",
            "-disposition:a", "0", "-disposition:a:0", "default",
            saida,
        ]);
        try
        {
            await RodarAsync(argumentos, $"gravar '{saida}'", cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(lista);
        }
    }

    private async Task RodarAsync(IReadOnlyList<string> argumentos, string tarefa, CancellationToken cancellationToken)
    {
        var resultado = await executor.ExecutarAsync(_opcoes.CaminhoFfmpeg, argumentos, null, cancellationToken).ConfigureAwait(false);
        if (resultado.CodigoSaida != 0)
        {
            var erro = resultado.Erro.Trim();
            throw new FerramentaExternaException($"O ffmpeg falhou ao {tarefa}: {(erro.Length > 600 ? erro[^600..] : erro)}");
        }
    }
}
