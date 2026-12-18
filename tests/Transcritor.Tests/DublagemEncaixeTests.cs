using Transcritor.Dublagem;

namespace Transcritor.Tests;

public sealed class DublagemEncaixeTests
{
    private static readonly OpcoesDublagem Opcoes = new()
    {
        AceleracaoMaxima = 1.15, AceleracaoLimite = 1.3, Antecipacao = 0.2, AtrasoMaximo = 0.5, DesaceleracaoMaxima = 0.85, FolgaFim = 0,
    };

    [Fact]
    public void Fala_quase_do_tamanho_da_boca_fica_no_horario_e_no_ritmo_natural()
    {
        var e = EncaixeTempo.Calcular([new(10, 12, 1.97), new(13, 14, 0.9)], 20, Opcoes);

        Assert.Equal(10, e[0].Inicio);
        Assert.Equal(1.97, e[0].Duracao, 3);
        Assert.Equal(1, e[0].Aceleracao);
        Assert.Equal(13, e[1].Inicio);
    }

    [Theory]
    [InlineData(1.8, 2, 0.9)] // um pouco curta: fica 10% mais lenta e termina com a boca
    [InlineData(2.2, 2.2, 1)] // um pouco longa, com folga até a seguinte: passa até 0,4 s da boca no ritmo natural
    [InlineData(2.6, 2.4, 2.6 / 2.4)] // mais longa: passa os 0,4 s e acelera só o resto
    [InlineData(1.2, 1.2 / 0.85, 0.85)] // curta demais: só até 15% mais lenta
    public void Fala_termina_junto_com_a_boca(double natural, double duracao, double aceleracao)
    {
        var e = EncaixeTempo.Calcular([new(10, 12, natural), new(14, 15, 0.9)], 20, Opcoes);

        Assert.Equal(10, e[0].Inicio);
        Assert.Equal(duracao, e[0].Duracao, 3);
        Assert.Equal(aceleracao, e[0].Aceleracao, 3);
    }

    [Fact]
    public void Com_folga_a_fala_pode_terminar_um_pouco_depois_da_boca_como_na_dublagem_profissional()
    {
        var opcoes = new OpcoesDublagem { AceleracaoMaxima = 1.15, AceleracaoLimite = 1.3, DesaceleracaoMaxima = 0.85, FolgaFim = 0.1 };

        // 2,1 s de fala para a boca de 2 s, com a seguinte só em 14: fica natural e termina 0,1 s depois da boca.
        var e = EncaixeTempo.Calcular([new(10, 12, 2.1), new(14, 15, 0.9)], 20, opcoes);
        Assert.Equal(1, e[0].Aceleracao);
        Assert.Equal(12.1, e[0].Inicio + e[0].Duracao, 3);

        // Com a seguinte colada, não passa do começo dela.
        e = EncaixeTempo.Calcular([new(10, 12, 2.1), new(12, 13, 0.9)], 20, opcoes);
        Assert.Equal(12, e[0].Inicio + e[0].Duracao, 3);
    }

    [Fact]
    public void Fala_curta_ganha_o_tempo_que_sobra_na_seguinte_da_mesma_pessoa()
    {
        // "Nada." (0,9 s) na boca de 0,2 s e "Eu disse que namoro não é pra mim." (1,6 s) com 2,3 s: a segunda espera 0,7 s.
        ItemEncaixe[] itens = [new(10, 10.2, 0.9) { Falante = 0 }, new(10.2, 12.5, 1.6) { Falante = 0 }];

        var e = EncaixeTempo.Calcular(itens, 20, Opcoes);
        Assert.False(e[0].Cortada);
        Assert.True(e[0].Aceleracao <= 1.15 + 1e-9);
        Assert.True(e[1].Inicio + e[1].Duracao <= 12.5 + 1e-9);

        // De outra pessoa, o limite continua o atraso máximo.
        var outra = EncaixeTempo.Calcular([itens[0], itens[1] with { Falante = 1 }], 20, Opcoes);
        Assert.True(outra[1].Inicio <= 10.7 + 1e-9);
    }

    [Fact]
    public void Fala_esticada_deixa_um_respiro_antes_da_seguinte()
    {
        var e = EncaixeTempo.Calcular([new(10, 12.3, 2.07), new(12.3, 13.5, 1.1)], 20, Opcoes);

        Assert.Equal(12.2, e[0].Inicio + e[0].Duracao, 3);
    }

    [Fact]
    public void Fala_corrida_com_silencio_depois_usa_o_silencio_antes_de_acelerar()
    {
        // 1,83 s de voz para 1,59 s de boca, seguinte só em 14,09: passa 0,24 s da boca no ritmo natural.
        var e = EncaixeTempo.Calcular([new(9.26, 10.85, 1.83), new(14.09, 14.45, 0.32)], 20, Opcoes);

        Assert.Equal(1, e[0].Aceleracao);
        Assert.Equal(1.83, e[0].Duracao, 3);

        // Derry, 0:09 (dub75): "Você precisou de ajuda pra limpar o peixe!" (1,83 s) na boca de 9,14 a 10,3. Longa demais para
        // terminar com ela, saía a 1,15× já passando dela, com 3,2 s de silêncio depois; agora vai no ritmo natural.
        e = EncaixeTempo.Calcular([new(9.14, 10.3, 1.83), new(14.09, 14.45, 0.32)], 20, Opcoes);
        Assert.Equal(1, e[0].Aceleracao);

        // Com pouco silêncio, acelera só o que não cabe nele.
        e = EncaixeTempo.Calcular([new(9.14, 10.3, 1.83), new(10.7, 11.5, 0.5)], 20, Opcoes);
        Assert.InRange(e[0].Aceleracao, 1.01, 1.15);
        Assert.Equal(10.6, e[0].Inicio + e[0].Duracao, 3);
    }

    [Fact]
    public void Voz_ja_lenta_por_silaba_nao_e_desacelerada()
    {
        // Derry, 0:32 (dub75): "Vem." com 0,57 s de voz numa boca de 1,3 s ia a 0,9× ("Vêeem").
        var vem = EncaixeTempo.Calcular([new(32.84, 34.14, 0.57) { Silabas = 1 }, new(37, 38, 0.5)], 40, Opcoes)[0];
        Assert.Equal(1, vem.Aceleracao);
        Assert.Equal(0.57, vem.Duracao, 3);

        // Voz no ritmo normal (0,18 s por sílaba) continua desacelerando para preencher a boca.
        Assert.True(EncaixeTempo.Calcular([new(10, 12, 1.8) { Silabas = 10 }, new(14, 15, 0.9)], 20, Opcoes)[0].Aceleracao < 1);
    }

    [Fact]
    public void Voz_de_uma_palavra_com_silencio_depois_nao_acelera()
    {
        Assert.Equal(1, EncaixeTempo.Calcular([new(4.157, 4.46, 0.51), new(5.53, 7, 1.4)], 20, Opcoes)[0].Aceleracao);
    }

    [Fact]
    public void Fala_longa_acelera_ate_o_limite_para_terminar_com_a_boca()
    {
        // 3,3 s de fala para a boca de 2,5 s e 3 s até a próxima: começa 0,2 s antes, passa 0,4 s da boca (com o respiro antes
        // da seguinte) e acelera ~1,06 (termina 12,9). Terminando com a boca, seria 1,22.
        var e = EncaixeTempo.Calcular([new(10, 12.5, 3.3), new(13, 14, 0.9)], 20, Opcoes);

        Assert.Equal(9.8, e[0].Inicio, 3);
        Assert.Equal(12.9, e[0].Inicio + e[0].Duracao, 3);
        Assert.Equal(3.3 / 3.1, e[0].Aceleracao, 3);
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
    public void Fala_interrompida_por_outra_pessoa_termina_por_cima_dela_em_vez_de_ser_cortada()
    {
        // Superman, 0:07: "Não sei se é crítica." com 0,38 s até a outra pessoa responder.
        ItemEncaixe[] itens = [new(7.77, 8.15, 1.6) { Falante = 1 }, new(8.15, 8.84, 0.6) { Falante = 2 }, new(10, 11, 0.9) { Falante = 1 }];
        var e = EncaixeTempo.Calcular(itens, 20, Opcoes);

        Assert.False(e[0].Cortada);
        Assert.Equal(1.6 / 1.3, e[0].Duracao, 3);
        Assert.Equal(8.65, e[1].Inicio, 3); // a seguinte não atrasa mais por isso

        // Da mesma pessoa, ou com a próxima fala de quem está falando logo depois, continua cortada.
        Assert.True(EncaixeTempo.Calcular([itens[0], itens[1] with { Falante = 1 }, itens[2]], 20, Opcoes)[0].Cortada);
        Assert.True(EncaixeTempo.Calcular([itens[0], itens[1], itens[2] with { Inicio = 8.7 }], 20, Opcoes)[0].Cortada);
    }

    [Fact]
    public void Corte_pequeno_deixa_a_fala_inteira_por_cima_da_seguinte()
    {
        // Superman, 6:25: "Nada." da mesma pessoa da seguinte, passando uns centésimos do limite.
        ItemEncaixe[] itens = [new(10, 10.1, 1.14) { Falante = 0 }, new(10.1, 12.5, 2.0) { Falante = 0 }];
        var e = EncaixeTempo.Calcular(itens, 20, Opcoes);

        Assert.False(e[0].Cortada);
        Assert.Equal(e[0].DuracaoGerada, e[0].Duracao, 3);
        Assert.InRange(e[0].Inicio + e[0].Duracao - e[1].Inicio, 0, EncaixeTempo.CortePequeno);

        // Corte maior continua cortando.
        Assert.True(EncaixeTempo.Calcular([itens[0] with { DuracaoNatural = 1.4 }, itens[1]], 20, Opcoes)[0].Cortada);
    }

    [Fact]
    public void Voz_muito_curta_com_silencio_depois_nao_e_acelerada()
    {
        var e = EncaixeTempo.Calcular([new(10, 10.2, 0.26), new(11, 12, 0.9)], 20, Opcoes);

        Assert.Equal(1, e[0].Aceleracao);
        Assert.Equal(0.26, e[0].Duracao, 3);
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
            Assert.InRange(e[i].Aceleracao, 0.85 - 1e-9, 1.3 + 1e-9);
            if (i > 0)
            {
                // Só a fala com corte pequeno (EncaixeTempo.CortePequeno) passa um pouco por cima da seguinte.
                Assert.True(e[i].Inicio >= e[i - 1].Inicio + e[i - 1].Duracao - EncaixeTempo.CortePequeno - 1e-9, "falas sobrepostas");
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
