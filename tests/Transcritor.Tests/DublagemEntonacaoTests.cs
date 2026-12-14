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

    [Theory]
    [InlineData(600, 8000)]
    [InlineData(560, 24000)]
    public void Grito_agudo_do_ator_e_medido_no_tom_dele(double hz, int taxa)
    {
        // "Guys!" do Derry: a atriz grita a ~600 Hz; até 450 Hz a lib media uma oitava abaixo.
        var grito = Seno(hz, taxa);

        var tom = Entonacao.Tom(grito, taxa, ateGrito: true);

        Assert.InRange(tom!.Value, (12 * Math.Log2(hz)) - 0.5, (12 * Math.Log2(hz)) + 0.5);
        Assert.True(Entonacao.Tom(grito, taxa) < (12 * Math.Log2(hz)) - 9); // a voz gerada segue medida até 450 Hz
        var quadros = Entonacao.Quadros(grito, taxa, ateGrito: true);
        Assert.All(quadros.TomSemitons.Skip(1).SkipLast(1), t => Assert.InRange(t!.Value, (12 * Math.Log2(hz)) - 0.5, (12 * Math.Log2(hz)) + 0.5));
    }

    [Theory]
    [InlineData(300)]
    [InlineData(240)]
    public void Voz_aguda_normal_nao_vira_o_dobro(double hz)
    {
        // Fundamental com o 2º harmônico forte (como numa vogal): o meio período não casa, o tom fica o mesmo.
        const int taxa = 8000;
        short[] voz = [.. Enumerable.Range(0, taxa).Select(i =>
            (short)((6000 * Math.Sin(2 * Math.PI * hz * i / taxa)) + (5000 * Math.Sin(2 * Math.PI * 2 * hz * i / taxa))))];

        var tom = Entonacao.Tom(voz, taxa, ateGrito: true);

        Assert.InRange(tom!.Value, (12 * Math.Log2(hz)) - 0.5, (12 * Math.Log2(hz)) + 0.5);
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
