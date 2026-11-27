using Transcritor.Core.Legendas;
using Transcritor.Core.Modelos;

namespace Transcritor.Tests;

public sealed class LegendaSrtTests
{
    private static Frase F(double inicio, string texto, string? traducao = null, double porPalavra = 0.3)
    {
        var palavras = texto.Split(' ').Select((p, i) => new Palavra(p, inicio + (i * porPalavra), inicio + ((i + 1) * porPalavra))).ToList();
        return new Frase(inicio, palavras[^1].Fim, texto, traducao, palavras);
    }

    private static ResultadoTranscricao R(params Frase[] frases) => new(new InfoArquivo("h", 600, "en"), frases);

    [Theory]
    [InlineData(78.579, "00:01:18,579")]
    [InlineData(3661.0005, "01:01:01,001")]
    [InlineData(0, "00:00:00,000")]
    public void Tempo_no_formato_do_srt(double segundos, string esperado) => Assert.Equal(esperado, LegendaSrt.Tempo(segundos));

    [Fact]
    public void Grava_numero_tempos_e_linhas()
    {
        var srt = LegendaSrt.Srt(LegendaSrt.Montar(R(F(78.579, "Hi. My name is Peter Parker."))));

        // "Hi." de 0,3 s começa pelo tamanho dela (0,15 s antes do fim); a fala acaba em 1:20,379 e a legenda fica 0,3 s
        // a mais para leitura.
        Assert.Equal("1\n00:01:18,729 --> 00:01:20,679\nHi. My name is Peter Parker.\n\n", srt);
    }

    [Fact]
    public void Frase_longa_vira_varias_legendas_de_ate_duas_linhas_cortadas_na_pontuacao()
    {
        const string texto = "I know this is going to sound absolutely crazy to you, but it's true and I know " +
            "that you will believe me because you always know when I'm lying.";
        var itens = LegendaSrt.Montar(R(F(10, texto)));

        Assert.True(itens.Count >= 2);
        Assert.All(itens, i =>
        {
            Assert.InRange(i.Linhas.Count, 1, 2);
            Assert.All(i.Linhas, l => Assert.True(l.Length <= 42, l));
        });
        Assert.EndsWith(",", itens[0].Linhas[^1], StringComparison.Ordinal);
        Assert.Equal(texto, string.Join(' ', itens.SelectMany(i => i.Linhas)));
        Assert.True(itens[1].Inicio >= itens[0].Fim);
    }

    [Fact]
    public void Traducao_e_cortada_nos_mesmos_tempos()
    {
        const string en = "You don't remember me, but I'm going to tell you something that's going to sound crazy.";
        const string pt = "Você não lembra de mim, mas vou te contar uma parada que vai parecer doideira.";
        var original = LegendaSrt.Montar(R(F(10, en, pt)));
        var traducao = LegendaSrt.Montar(R(F(10, en, pt)), traducao: true);

        Assert.Equal(original.Select(i => i.Inicio), traducao.Select(i => i.Inicio));
        Assert.Equal(pt, string.Join(' ', traducao.SelectMany(i => i.Linhas)));
    }

    [Fact]
    public void Legenda_curta_fica_o_minimo_mas_sai_antes_da_seguinte()
    {
        var itens = LegendaSrt.Montar(R(F(1, "Hey.", porPalavra: 0.2), F(1.5, "What?", porPalavra: 0.2), F(5, "Okay.", porPalavra: 0.2)));

        Assert.Equal(1.417, itens[0].Fim, 3); // a seguinte entra em 1,5 s: sai 0,083 s antes
        Assert.Equal(1.5 + 0.833, itens[1].Fim, 3); // fica o mínimo de 0,833 s
    }
}
