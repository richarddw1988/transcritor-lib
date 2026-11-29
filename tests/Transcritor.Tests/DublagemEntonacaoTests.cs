using Transcritor.Dublagem;

namespace Transcritor.Tests;

public sealed class DublagemEntonacaoTests
{
    private static short[] Seno(double hz, int taxa, double segundos = 1) =>
        [.. Enumerable.Range(0, (int)(taxa * segundos)).Select(i => (short)(8000 * Math.Sin(2 * Math.PI * hz * i / taxa)))];

    [Theory]
    [InlineData(120, 8000)]
    [InlineData(220, 24000)] // a voz gerada (24 kHz) é reduzida a 8 kHz antes de medir
    public void Tom_de_um_seno_e_a_frequencia_dele(double hz, int taxa)
    {
        var tom = Entonacao.Tom(Seno(hz, taxa), taxa);

        Assert.NotNull(tom);
        Assert.InRange(tom!.Value, (12 * Math.Log2(hz)) - 0.5, (12 * Math.Log2(hz)) + 0.5);
        Assert.Null(Entonacao.Tom(new short[8000], 8000)); // silêncio
    }

    [Fact]
    public void Fala_dublada_segue_o_tom_relativo_da_original_por_personagem()
    {
        // Personagem 0: original no normal, 5 st acima (grito) e 5 abaixo; a voz gerada sempre no mesmo tom.
        // Personagem 1 (outro normal): a original sobe 2 st, mas a gerada já subiu 1,5: falta pouco, nem mexe.
        double?[] originais = [50, 55, 45, 60, 62, 60, null];
        double?[] dubladas = [70, 70, 70, 80, 81.5, 80, 70];

        var d = Entonacao.Deslocamentos(originais, dubladas, [0, 0, 0, 1, 1, 1, 0], 0.6, 4);

        Assert.Equal([0, 3.0, -3.0, 0, 0, 0, null], d);
        Assert.Equal(4.0, Entonacao.Deslocamentos([50, 60, 40], [70, 70, 70], [0, 0, 0], 0.6, 4)[1]); // limite
        Assert.All(Entonacao.Deslocamentos([50, 55], [70, 70], [0, 0], 0.6, 4), x => Assert.Null(x)); // poucas falas
    }
}
