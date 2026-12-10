using Transcritor.Core;
using Transcritor.Core.Modelos;

namespace Transcritor.Arquivo;

/// <summary>
/// Confere o idioma que o Whisper detectou, entre português e inglês. Com sotaque, a detecção às vezes erra e o
/// Whisper devolve a fala já traduzida para o idioma errado ("I can find out..." vira "Eu posso descobrir...").
/// A amostra é transcrita também no outro idioma; fica o resultado cujas palavras saíram com mais confiança.
/// Medido nas gravações do usuário: a detecção acertou 15 de 20; a conferência, 20 de 20 (ver docs/modelos.md).
/// Num arquivo longo a conferência roda em várias amostras espalhadas e vence a maioria: o começo de um filme (logo,
/// música) sozinho chegou a sair "nn" (norueguês) e parar a lib. Amostra sem fala (nenhuma palavra) não vota. Amostra detectada fora de português e inglês é
/// transcrita nos dois; o idioma detectado só fica se as palavras dele saírem com mais confiança que as dos dois.
/// </summary>
internal static class ConferenciaIdioma
{
    /// <summary>Entra na chave do cache: mudar a regra refaz as transcrições sem idioma forçado.</summary>
    internal const int Versao = 2;

    /// <summary>O outro idioma a testar, ou nulo se o detectado não for português nem inglês.</summary>
    internal static string? Outro(string idiomaDetectado) => Idiomas.Normalizar(idiomaDetectado) switch
    {
        Idiomas.Portugues => Idiomas.Ingles,
        Idiomas.Ingles => Idiomas.Portugues,
        _ => null,
    };

    /// <summary>Média da confiança das palavras, ou nulo se o motor não informa confiança.</summary>
    internal static double? ConfiancaMedia(TranscricaoBruta transcricao)
    {
        var confiancas = transcricao.Palavras.Where(p => p.Confianca is not null).Select(p => p.Confianca!.Value).ToList();
        return confiancas.Count == 0 ? null : confiancas.Average();
    }

    /// <summary>A alternativa só ganha se as palavras dela saíram com mais confiança que as da detectada.</summary>
    internal static bool AlternativaGanha(TranscricaoBruta detectada, TranscricaoBruta alternativa) =>
        ConfiancaMedia(alternativa) is { } a && ConfiancaMedia(detectada) is { } d && a > d;

    /// <summary>
    /// Início de cada amostra: até <paramref name="maximo"/> amostras de <paramref name="segundos"/>, espalhadas do
    /// começo ao fim sem passar da duração (uma por trecho inteiro de <paramref name="segundos"/>).
    /// </summary>
    internal static IReadOnlyList<double> Inicios(double duracao, double segundos, int maximo)
    {
        var n = Math.Clamp((int)Math.Floor(duracao / segundos), 1, Math.Max(1, maximo));
        return n == 1 ? [0] : [.. Enumerable.Range(0, n).Select(k => (duracao - segundos) * k / (n - 1))];
    }

    /// <summary>
    /// Idioma da maioria das amostras com fala (normalizado). A marca da faixa no contêiner ("por", "eng"), quando é
    /// português ou inglês, conta como mais um voto e ganha os empates; sem ela, o empate fica com a maior confiança
    /// somada. Sem voto nenhum (nenhuma amostra com fala) e sem marca, fica <paramref name="reserva"/>.
    /// </summary>
    internal static string Vencedor(IReadOnlyList<(string Idioma, double Confianca)> votos, string? idiomaFaixa, string reserva)
    {
        var faixa = string.IsNullOrWhiteSpace(idiomaFaixa) ? null : Idiomas.Normalizar(idiomaFaixa);
        var marca = faixa is Idiomas.Portugues or Idiomas.Ingles ? faixa : null;
        var todos = votos.Select(v => (Idioma: Idiomas.Normalizar(v.Idioma), v.Confianca)).ToList();
        if (marca is not null)
        {
            todos.Add((marca, 0));
        }

        return todos.Count == 0 ? Idiomas.Normalizar(reserva) : todos.GroupBy(v => v.Idioma)
            .OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key == marca).ThenByDescending(g => g.Sum(v => v.Confianca))
            .First().Key;
    }
}
