using System.Globalization;

namespace Transcritor.Core;

/// <summary>Tempo escrito por uma pessoa: segundos ("348"), "m:ss" ou "h:mm:ss", com decimais por ponto ("5:48.5").</summary>
public static class TempoTexto
{
    /// <summary>O tempo em segundos, ou nulo se o texto não está nesse formato.</summary>
    public static double? Tentar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var partes = texto.Trim().Split(':');
        if (partes.Length > 3)
        {
            return null;
        }

        var segundos = 0.0;
        foreach (var parte in partes)
        {
            if (!double.TryParse(parte, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v))
            {
                return null;
            }

            segundos = (segundos * 60) + v;
        }

        return segundos;
    }

    /// <summary>O tempo em segundos.</summary>
    /// <exception cref="FormatException">Texto fora do formato.</exception>
    public static double Ler(string texto) =>
        Tentar(texto) ?? throw new FormatException($"Tempo esperado como 348, 5:48 ou 1:05:48 (decimais com ponto), veio \"{texto}\".");
}
