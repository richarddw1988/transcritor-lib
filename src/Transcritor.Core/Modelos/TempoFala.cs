namespace Transcritor.Core.Modelos;

/// <summary>Correções do tempo que o reconhecimento de fala dá às palavras.</summary>
public static class TempoFala
{
    /// <summary>Duração estimada de uma palavra falada: fixo (segundos).</summary>
    public const double PalavraBase = 0.05;

    /// <summary>Duração estimada de uma palavra falada: por letra (segundos).</summary>
    public const double PalavraPorLetra = 0.05;

    /// <summary>
    /// Começo real da 1ª palavra de uma frase. O Whisper estica essa palavra para trás sobre o silêncio antes dela:
    /// contra a legenda profissional em inglês do Malcolm (4 episódios, 1.088 frases), com a 1ª palavra até 0,2 s o
    /// começo batia (−0,005 s), acima de 0,4 s vinha 0,26 s antes. Se a palavra dura mais que <see cref="PalavraBase"/>
    /// + <see cref="PalavraPorLetra"/> × letras, o começo passa a ser o fim dela menos isso: começo a menos de 0,1 s da
    /// legenda em 46–56% das frases (antes 20–30%), erro típico 0,09–0,11 s (antes 0,18–0,26 s). Aplicar de novo não muda.
    /// </summary>
    public static double InicioPalavra(Palavra primeira)
    {
        ArgumentNullException.ThrowIfNull(primeira);
        var letras = primeira.Texto.Count(char.IsLetterOrDigit);
        var estimada = PalavraBase + (PalavraPorLetra * letras);
        return primeira.Fim - primeira.Inicio > estimada + 1e-9 ? primeira.Fim - estimada : primeira.Inicio;
    }
}
