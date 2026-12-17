using Transcritor.Core.Legendas;
using Transcritor.Core.Modelos;
using Transcritor.Dublagem;

namespace Transcritor.Tests;

public class NomesLegendaTests
{
    private static Frase Fala(double inicio, string texto)
    {
        var palavras = texto.Split(' ').Select((p, i) => new Palavra(" " + p, inicio + (i * 0.3), inicio + (i * 0.3) + 0.25)).ToList();
        return new Frase(inicio, palavras[^1].Fim, texto, null, palavras);
    }

    private static ItemLegenda Legenda(double inicio, string texto) => new(1, inicio, inicio + 3, [texto]);

    [Fact]
    public void Nome_com_varias_grafias_fica_como_na_legenda()
    {
        Frase[] frases = [Fala(9, "Your actions in Bravia."), Fala(20, "The Baravian army."), Fala(30, "The Gurkos and the Durkos."), Fala(40, "The Jharkhandpurians know.")];
        ItemLegenda[] itens =
        [
            Legenda(9, "Suas ações na Borávia."), Legenda(20, "O exército da Borávia."), Legenda(30, "Os Ghurkos e os Ghurkos."), Legenda(40, "O povo de Jarhanpur sabe."),
        ];

        var saida = NomesLegenda.Trocar(frases, NomesLegenda.Achar(itens, frases));

        Assert.Equal(
            ["Your actions in Borávia.", "The Borávian army.", "The Ghurkos and the Ghurkos.", "The Jarhanpurians know."], saida.Select(f => f.Texto));
        Assert.Equal(" Borávia.", saida[0].Palavras[^1].Texto);
    }

    [Theory]
    [InlineData("Ask Therese now.", "Fala com Reese agora.")] // pouco parecido
    [InlineData("Ask Baraka now.", "Fala com Tarkata e Baraka agora.")] // a legenda tem o nome como foi ouvido
    [InlineData("Come here.", "Vem cá, Cage.")]
    public void Nome_diferente_fica(string ouvido, string legenda) =>
        Assert.Empty(NomesLegenda.Achar([Legenda(5, legenda)], [Fala(5, ouvido)]));

    [Fact]
    public void Nome_longe_da_legenda_fica_e_a_frase_que_muda_e_traduzida_de_novo()
    {
        Frase[] frases = [Fala(50, "Your actions in Bravia.")];
        Assert.Empty(NomesLegenda.Achar([Legenda(9, "Suas ações na Borávia.")], frases));

        Frase[] traduzidas = [Fala(9, "Your actions in Bravia.") with { Traducao = "Suas ações em Bravia." }, Fala(20, "Come on.") with { Traducao = "Qual é." }];
        var saida = NomesLegenda.Trocar(traduzidas, NomesLegenda.Achar([Legenda(9, "Suas ações na Borávia.")], traduzidas));
        Assert.Null(saida[0].Traducao);
        Assert.Same(traduzidas[1], saida[1]);
    }
}
