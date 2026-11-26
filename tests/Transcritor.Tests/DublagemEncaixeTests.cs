using Transcritor.Dublagem;

namespace Transcritor.Tests;

public sealed class DublagemEncaixeTests
{
    private static readonly OpcoesDublagem Opcoes = new()
    {
        AceleracaoMaxima = 1.15, AceleracaoLimite = 1.3, Antecipacao = 0.2, AtrasoMaximo = 0.5,
    };

    [Fact]
    public void Fala_que_cabe_fica_no_horario_e_no_ritmo_natural()
    {
        var e = EncaixeTempo.Calcular([new(10, 12, 1.8), new(13, 14, 0.9)], 20, Opcoes);

        Assert.Equal(10, e[0].Inicio);
        Assert.Equal(1.8, e[0].Duracao, 3);
        Assert.Equal(1, e[0].Aceleracao);
        Assert.Equal(13, e[1].Inicio);
    }

    [Fact]
    public void Fala_um_pouco_longa_acelera_ate_caber_antes_da_seguinte()
    {
        // 3,3 s de fala para 3 s até a próxima (já começando 0,2 s antes): acelera ~1,03 e termina às 13.
        var e = EncaixeTempo.Calcular([new(10, 12.5, 3.3), new(13, 14, 0.9)], 20, Opcoes);

        Assert.Equal(9.8, e[0].Inicio, 3);
        Assert.Equal(13, e[0].Inicio + e[0].Duracao, 3);
        Assert.True(e[0].Aceleracao is > 1 and <= 1.15);
        Assert.False(e[0].Cortada);
        Assert.Equal(13, e[1].Inicio);
    }

    [Fact]
    public void Fala_longa_invade_a_seguinte_so_ate_o_atraso_maximo()
    {
        // 4 s para 3,2 s livres: com 1,15 dá 3,48 s (termina 13,28 <= 13,5).
        var e = EncaixeTempo.Calcular([new(10, 12.5, 4), new(13, 14, 0.9)], 20, Opcoes);

        Assert.Equal(1.15, e[0].Aceleracao, 3);
        Assert.Equal(13.28, e[0].Inicio + e[0].Duracao, 2);
        Assert.Equal(13.28, e[1].Inicio, 2);
    }

    [Fact]
    public void Fala_que_nao_cabe_nem_no_limite_e_cortada_sem_empurrar_as_seguintes()
    {
        // O caso do curso: 29,8 s de voz (loop) para 4,8 s. Antes empurrava 25 s as falas seguintes.
        var itens = new List<ItemEncaixe> { new(100, 102, 29.8), new(104.9, 109.5, 4.5), new(110, 113, 2.4) };

        var e = EncaixeTempo.Calcular(itens, 200, Opcoes);

        Assert.True(e[0].Cortada);
        Assert.Equal(105.4, e[0].Inicio + e[0].Duracao, 3);
        Assert.Equal(29.8 / 1.3, e[0].DuracaoGerada, 3);
        Assert.InRange(e[1].Inicio - 104.9, 0, 0.5);
        Assert.InRange(e[2].Inicio - 110, 0, 0.5);
    }

    [Fact]
    public void Atraso_nunca_passa_do_maximo_em_sequencia_apertada()
    {
        var aleatorio = new Random(7);
        var itens = new List<ItemEncaixe>();
        var t = 0.0;
        for (var i = 0; i < 500; i++)
        {
            var dur = 0.5 + (aleatorio.NextDouble() * 6);
            itens.Add(new(t, t + dur, dur * (0.6 + aleatorio.NextDouble())));
            t += dur + (aleatorio.NextDouble() * 0.8);
        }

        var e = EncaixeTempo.Calcular(itens, t + 5, Opcoes);

        for (var i = 0; i < itens.Count; i++)
        {
            Assert.InRange(e[i].Inicio - itens[i].Inicio, -0.2 - 1e-9, 0.5 + 1e-9);
            Assert.True(e[i].Aceleracao <= 1.3 + 1e-9);
            if (i > 0)
            {
                Assert.True(e[i].Inicio >= e[i - 1].Inicio + e[i - 1].Duracao - 1e-9, "falas sobrepostas");
            }
        }
    }

    [Fact]
    public void Ultima_fala_nao_passa_do_fim_da_midia()
    {
        var e = EncaixeTempo.Calcular([new(8, 9.5, 4)], 10, Opcoes);

        Assert.True(e[0].Inicio + e[0].Duracao <= 10 + 1e-9);
        Assert.True(e[0].Cortada);
    }
}
