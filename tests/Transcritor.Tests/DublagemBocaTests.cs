using Transcritor.Core.Modelos;
using Transcritor.Dublagem;

namespace Transcritor.Tests;

public sealed class DublagemBocaTests
{
    [Fact]
    public void Fala_curta_marcada_no_silencio_vai_para_o_som_dela()
    {
        var db = Enumerable.Repeat(-55f, 500).ToArray();
        Array.Fill(db, -18f, 216, 20);
        Array.Fill(db, -20f, 400, 30);
        var frases = new List<Frase>
        {
            new(2.85, 3.10, "Nope.", "Não.", [new("Nope.", 2.85, 3.10)]),
            new(4.00, 4.30, "Sit.", null, [new("Sit.", 4.00, 4.30)]),
        };

        var saida = Dublador.NoSomDelas(frases, new BocaOriginal(db));

        Assert.Equal((2.16, 2.36), (saida[0].Inicio, saida[0].Fim));
        Assert.Equal((2.16, 2.36), (saida[0].Palavras[0].Inicio, saida[0].Palavras[0].Fim));
        Assert.Equal(frases[1], saida[1]);

        // O som que é da fala anterior não serve.
        frases[0] = frases[0] with { Inicio = 2.1, Fim = 2.4 };
        frases[1] = new(2.85, 3.10, "Nope.", null, [new("Nope.", 2.85, 3.10)]);
        Assert.Equal(2.85, Dublador.NoSomDelas(frases, new BocaOriginal(db))[1].Inicio);
    }

    [Fact]
    public void Legenda_diz_onde_a_fala_comeca_para_o_fundo()
    {
        Frase F(double a, double b, string t) => new(a, b, t, null, [new(t, a, b)]);
        var frases = new[] { F(10, 10.4, "before"), F(14.52, 14.77, "Guys!"), F(15.15, 15.40, "Guys!"), F(20, 20.5, "Fine.") };
        Core.Legendas.ItemLegenda[] legenda =
        [
            new(1, 13.477, 15.729, ["- (BONES SNAPPING)", "- Guys! Guys!"]),
            new(2, 19.95, 21, ["Fine."]),
        ];

        Assert.Equal([(13.477, 14.52)], Dublador.ComecosPelaLegenda(frases, legenda));
    }

    /// <summary>Envelope de 10 s: −60 dB de fundo e −20 dB nos trechos de voz dados (segundos).</summary>
    private static BocaOriginal Envelope(params (double De, double Ate)[] voz)
    {
        var db = new float[1000];
        for (var q = 0; q < db.Length; q++)
        {
            var t = q / 100.0;
            db[q] = voz.Any(v => t >= v.De && t < v.Ate) ? -20 : -60;
        }

        return new BocaOriginal(db);
    }

    [Fact]
    public void Comeco_e_fim_vao_para_onde_a_voz_esta()
    {
        // O Whisper marcou 2,0–4,0 s; a voz está em 2,12–3,9 s.
        var (inicio, fim) = Envelope((2.12, 3.9)).Ajustar(2.0, 4.0, 0, 10);

        Assert.Equal(2.12, inicio, 2);
        Assert.Equal(3.9, fim, 2);
    }

    [Fact]
    public void Nao_passa_da_fala_vizinha_nem_muda_sem_voz_por_perto()
    {
        Assert.Equal((2.05, 3.9), Envelope((1.9, 3.9)).Ajustar(2.0, 4.0, 2.05, 10)); // a anterior terminou em 2,05
        Assert.Equal((2.0, 4.0), Envelope().Ajustar(2.0, 4.0, 0, 10)); // sem voz: fica o do Whisper
    }

    [Fact]
    public void Acha_a_pausa_da_boca_no_meio_da_fala_e_corta_nas_palavras_dela()
    {
        // Voz 1,0–2,5 e 2,9–4,5: pausa de 0,4 s no meio. As palavras do Whisper se esticam sobre a pausa.
        var boca = Envelope((1.0, 2.5), (2.9, 4.5));
        var pausas = boca.Pausas(1.0, 4.5, 0.3);
        var palavras = new List<Palavra>
        {
            new("I", 1.0, 1.5, 0.9), new("went", 1.5, 2.0, 0.9), new("home", 2.0, 2.7, 0.9),
            new("and", 2.7, 3.3, 0.9), new("slept", 3.3, 4.5, 0.9),
        };

        var (inicio, fim) = Assert.Single(pausas);
        Assert.Equal(2.5, inicio, 2);
        Assert.Equal(2.9, fim, 2);
        var partes = DivisaoFrase.NasPausas(palavras, pausas);
        Assert.Equal([(0, 2), (3, 4)], partes.Select(p => (p.De, p.Ate)));
        Assert.Equal(2.5, partes[0].Fim!.Value, 2); // a parte acaba onde a boca fecha, não no fim esticado de "home"
        Assert.Equal(2.9, partes[1].Inicio!.Value, 2);
    }

    [Fact]
    public void Palavra_esticada_sobre_a_pausa_fica_do_lado_onde_tem_voz()
    {
        // "Você quer vir conosco?" no Malcolm: voz até 115,44, boca parada até 116,49; o Whisper deu "quer" de 115,25 a 116,49.
        var boca = Envelope((5.0, 5.44), (6.49, 7.37));
        var palavras = new List<Palavra>
        {
            new("Você", 5.01, 5.25, 0.9), new("quer", 5.25, 6.49, 0.9), new("vir", 6.49, 6.77, 0.9), new("conosco?", 6.77, 7.37, 0.9),
        };

        var pausas = boca.Pausas(5.01, 7.37, 0.3); // 1 s de pausa: divide mesmo com só 0,43 s antes dela
        var partes = DivisaoFrase.NasPausas(palavras, pausas);

        Assert.Equal([(0, 1), (2, 3)], partes.Select(p => (p.De, p.Ate)));
        Assert.Equal(5.44, partes[0].Fim!.Value, 2);
        Assert.Equal(6.49, partes[1].Inicio!.Value, 2);
    }

    [Fact]
    public void Pausa_curta_no_meio_da_oracao_nao_corta_a_fala_que_cabe_inteira()
    {
        // "So instead of unused food getting dumped it | goes to people who actually need it." (pausa de 0,55 s depois de
        // "it", sem vírgula) e "Do | them want to come?" (0,75 s): cada parte, gerada sozinha, terminava com entonação de
        // fim de frase e a voz parecia ter comido palavra. A pausa depois de vírgula e a de 1 s ou mais continuam cortando.
        var palavras = new List<Palavra>
        {
            new(" dumped", 73.53, 73.85, 0.9), new(" it", 73.85, 74.10, 0.9), new(" goes", 74.65, 74.77, 0.9), new(" people", 74.77, 75.07, 0.9),
            new(" need", 75.07, 75.39, 0.9), new(" it,", 75.39, 75.61, 0.9), new(" okay?", 76.0, 76.4, 0.9), new(" Bye", 77.6, 77.9, 0.9),
            new(" now", 77.9, 78.2, 0.9),
        };
        var partes = new List<DivisaoFrase.ParteFrase>
        {
            new(0, 1, null, 74.10), new(2, 5, 74.65, 75.61), new(6, 6, 76.0, 76.4), new(7, 8, 77.6, null),
        };

        var juntas = DivisaoFrase.JuntarPausasCurtas(palavras, partes, 6);

        Assert.Equal([(0, 5), (6, 6), (7, 8)], juntas.Select(p => (p.De, p.Ate)));
        Assert.Equal(75.61, juntas[0].Fim!.Value, 2);

        // Juntas passariam do máximo: o corte fica, mas a parte de antes vai até o começo da seguinte (sem silêncio).
        var longas = DivisaoFrase.JuntarPausasCurtas(palavras, partes, 1.5);
        Assert.Equal([(0, 1), (2, 5), (6, 6), (7, 8)], longas.Select(p => (p.De, p.Ate)));
        Assert.Equal(74.65, longas[0].Fim!.Value, 2);
        Assert.Equal(75.61, longas[1].Fim!.Value, 2); // depois de vírgula: a pausa fica
    }

    [Fact]
    public void Voz_curta_vai_para_o_trecho_de_boca_que_ela_cobre_depois_da_hesitacao()
    {
        // 2:51 do Malcolm: "Do" (1,14–1,6), 0,7 s de hesitação, "them want to come?" (2,3–3,33); a voz "Eles querem
        // vir?" dura 1,17 s no mais lento. No começo da fala ela cobria 0,47 s de boca; depois da pausa, 1,03 s.
        var boca = Envelope((1.14, 1.6), (2.3, 3.33));
        var pausas = boca.Pausas(1.14, 3.33, Dublador.PausaHesitacao);

        Assert.Equal(2.3, Dublador.InicioNaBoca(1.14, 3.33, pausas, 1.17), 2);
        Assert.Equal(1.14, Dublador.InicioNaBoca(1.14, 3.33, pausas, 2.5), 2); // a voz preenche a fala: fica onde está
        Assert.Equal(1.14, Dublador.InicioNaBoca(1.14, 3.33, [], 1.17), 2); // sem pausa: fica
        Assert.Equal(1.0, Dublador.InicioNaBoca(1.0, 4.0, [(3.0, 3.4)], 1.9), 2); // começo já cobre mais

        // A fala ajustada pela voz começa em 1,4: só 0,2 s de "Do" antes da pausa (no Malcolm, 0,23 s). Para dividir não vale (fica sem
        // pausa); para escolher o começo, sim.
        Assert.Empty(boca.Pausas(1.4, 3.33, Dublador.PausaHesitacao));
        Assert.Equal(2.3, Dublador.InicioNaBoca(1.4, 3.33, boca.Pausas(1.4, 3.33, Dublador.PausaHesitacao, ladoMinimo: 0.1), 1.17), 2);
    }

    [Fact]
    public void Parte_longa_sem_pontuacao_e_cortada_entre_palavras()
    {
        // 18 palavras de 0,5 s coladas (9 s), sem vírgula nem pausa: 3 pedaços de 3 s.
        var palavras = Enumerable.Range(0, 18).Select(i => new Palavra("p" + i, i * 0.5, (i + 1) * 0.5, 0.9)).ToList();

        var partes = DivisaoFrase.Forcar(palavras, DivisaoFrase.Partes(palavras, 3), 3, 6);

        Assert.Equal([(0, 5), (6, 11), (12, 17)], partes.Select(p => (p.De, p.Ate)));
    }

    [Fact]
    public void Comeco_da_fala_vai_para_onde_a_voz_abre_como_na_dublagem_profissional()
    {
        // 1ª fala: o Whisper marcou 2,0 s e a voz abre em 2,3 s. 2ª fala: colada na 1ª (sem subida por perto).
        var boca = Envelope((2.3, 6.0));
        var unidades = new List<Dublador.Unidade>
        {
            new([0], 2.0, 4.0, "a", "a", null), new([1], 4.0, 6.0, "b", "b", null),
        };

        Dublador.AjustarPelaVoz(unidades, boca, comeco: true, fim: true, atrasoComeco: 0.05);

        Assert.Equal(2.35, unidades[0].Inicio, 2); // subida + 0,05 s
        Assert.Equal(4.15, unidades[1].Inicio, 2); // sem subida: 0,1 s + 0,05 s
        Assert.Equal(6.0, unidades[1].Fim, 2);
    }

    [Fact]
    public void Boca_nao_fecha_antes_da_ultima_palavra_comecar()
    {
        // Derry: "The two of us, then." (0,78 s); a energia do canal central cai 0,3 s depois do começo.
        var palavras = new List<Palavra>
        {
            new(" The", 6.0, 6.12, 0.9), new(" two", 6.12, 6.3, 0.9), new(" of", 6.3, 6.38, 0.9), new(" us,", 6.38, 6.5, 0.9),
            new(" then.", 6.5, 6.78, 0.9),
        };
        var unidades = new List<Dublador.Unidade> { new([0], 6.0, 6.78, "a", "a", null) { Palavras = palavras } };

        Dublador.AjustarPelaVoz(unidades, Envelope((6.0, 6.3)), comeco: true, fim: true, atrasoComeco: 0.05);

        Assert.True(unidades[0].Fim >= 6.5 + Dublador.UltimaPalavraMinima - 1e-9, $"fim {unidades[0].Fim}");
        Assert.True(unidades[0].Fim <= 6.78 + 1e-9);
    }

    [Fact]
    public void Comeco_atrasado_do_reconhecimento_volta_para_onde_a_voz_abre()
    {
        // "I'm happy." no Malcolm: o Whisper marcou 92,22 s e a voz abre em 91,90 s.
        var unidades = new List<Dublador.Unidade> { new([0], 2.22, 3.4, "a", "a", null) };

        Dublador.AjustarPelaVoz(unidades, Envelope((1.9, 3.4)), comeco: true, fim: true, atrasoComeco: 0.05);

        Assert.Equal(1.95, unidades[0].Inicio, 2);
    }

    [Fact]
    public void Frase_que_junta_varias_falas_e_cortada_nas_maiores_pausas()
    {
        // 3 falas de 4 s (8 palavras de 0,5 s) coladas numa frase sem pontuação, com 1 s e 0,6 s entre elas.
        var palavras = new List<Palavra>();
        foreach (var inicio in new[] { 0.0, 5.0, 9.6 })
        {
            palavras.AddRange(Enumerable.Range(0, 8).Select(i => new Palavra("p", inicio + (i * 0.5), inicio + ((i + 1) * 0.5), 0.9)));
        }

        Assert.Equal([(0, 7), (8, 15), (16, 23)], DivisaoFrase.Oracoes(palavras, 6));
        Assert.Equal([(0, 23)], DivisaoFrase.Oracoes(palavras, 30)); // cabe inteira
    }

    [Fact]
    public void Traducao_e_repartida_pelo_tempo_de_boca_de_cada_parte()
    {
        // No Malcolm: a 1ª parte tem 3,7 s de boca e a 2ª 0,4 s; o modelo deu à 1ª só o começo da tradução.
        const string traducao = "É apenas um corpo humano normal, fazendo coisas humanas normais, entende?";
        double[] tempos = [3.7, 0.4];

        Assert.False(DivisaoFrase.Proporcionada(["É apenas um corpo humano normal,", "fazendo coisas humanas normais, entende?"], tempos));
        var partes = DivisaoFrase.Proporcional(traducao, tempos)!;

        Assert.Equal(["É apenas um corpo humano normal, fazendo coisas humanas normais,", "entende?"], partes);
        Assert.True(DivisaoFrase.Proporcionada(["Primeiro pedaço da frase,", "e o segundo pedaço dela."], [3.5, 4.4]));
        Assert.Null(DivisaoFrase.Proporcional("Sim.", tempos)); // menos palavras que partes
    }

    [Theory]
    // Derry, 4:27: o ator para depois do nome, e a repartição pelo tempo dava "Mitig, que era | aquelas coisas?".
    [InlineData("Mitig,|what were those things?", "Mitig, o que eram aquelas coisas?", "Mitig,|o que eram aquelas coisas?")]
    // Malcolm e Superman: "…mais paciente, menos | irritadiço…", "…fora do assunto | antes, não depois."
    [InlineData("I've become more patient,|less angry, way more mature.", "Eu me tornei mais paciente, menos irritadiço e muito mais maduro.",
        "Eu me tornei mais paciente,|menos irritadiço e muito mais maduro.")]
    [InlineData("You have to say off the record beforehand,|not afterward.", "Tem que falar fora do assunto antes, não depois.",
        "Tem que falar fora do assunto antes,|não depois.")]
    // Sem vírgula na mesma altura da tradução, ou corte do original sem pontuação: quem reparte é o modelo, como antes.
    [InlineData("It's the biggest dreams,|that has the endless fear.", "São os maiores sonhos que têm o medo sem fim.", null)]
    [InlineData("Antlers of sharpened bone pierced|the men through their heads.", "Chifres de osso, afiados, perfuraram os homens.", null)]
    [InlineData("Well,|I was never going to tell you about it.", "Eu nunca ia te contar isso, sabe.", null)]
    public void Traducao_e_cortada_na_pontuacao_que_corresponde_a_do_original(string original, string traducao, string? partes) =>
        Assert.Equal(partes?.Split('|'), DivisaoFrase.NaPontuacao(original.Split('|'), traducao));

    [Fact]
    public void Pausa_curta_ou_perto_da_ponta_nao_divide()
    {
        Assert.Empty(Envelope((1.0, 2.5), (2.7, 4.5)).Pausas(1.0, 4.5, 0.3)); // 0,2 s
        Assert.Empty(Envelope((1.0, 1.4), (1.8, 4.5)).Pausas(1.0, 4.5, 0.3)); // sobraria 0,4 s antes da pausa
    }
    [Fact]
    public void Parte_de_fala_nao_termina_em_palavra_de_ligacao()
    {
        // Malcolm, 1:07: "…empresas de alimentos pra" | "integrar os softwares…": o "pra" solto no fim, gerado sozinho com
        // entonação de fim de frase, soou "como se não tivesse conexão com a frase".
        var partes = DivisaoFrase.SemLigacaoNoFim(
        [
            "A gente instala sistemas de computadores em redes de supermercados e empresas de alimentos pra",
            "integrar os softwares de gestão de estoque com bancos de alimentos e abrigos em todo o país.",
        ]);

        Assert.Equal("A gente instala sistemas de computadores em redes de supermercados e empresas de alimentos", partes[0]);
        Assert.StartsWith("pra integrar os softwares", partes[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Parte_com_so_a_palavra_de_ligacao_fica_como_esta()
    {
        Assert.Equal(
            ["Ou algum oficial dos Estados Unidos", "antes de você tomar as coisas nas mãos?"],
            DivisaoFrase.SemLigacaoNoFim(["Ou algum oficial dos Estados Unidos antes de você", "tomar as coisas nas mãos?"]));
        Assert.Equal(["Não sou eu, Superman,", "mas eu questiono isso."], DivisaoFrase.SemLigacaoNoFim(["Não sou eu, Superman, mas eu", "questiono isso."]));
        Assert.Equal(["dos Estados Unidos vai causar problemas.", "Mais do que uma guerra"],
            DivisaoFrase.SemLigacaoNoFim(["dos Estados Unidos vai causar", "problemas. Mais do que uma guerra"]));
        Assert.Equal(["Sabe do que falei?", "Com ele? Com quem?"], DivisaoFrase.SemLigacaoNoFim(["Sabe do que falei?", "Com ele? Com quem?"]));
        Assert.Equal(["Ele correu muito", "rápido."], DivisaoFrase.SemLigacaoNoFim(["Ele correu muito", "rápido."]));
        Assert.Equal(["tanto amor pra ela", "que ela vai correr."], DivisaoFrase.SemLigacaoNoFim(["tanto amor pra ela", "que ela vai correr."]));
        Assert.Equal(["Eu trouxe isso pra você", "usar hoje."], DivisaoFrase.SemLigacaoNoFim(["Eu trouxe isso pra você", "usar hoje."]));

        var partes = DivisaoFrase.SemLigacaoNoFim(["E", "depois foi embora."]);

        Assert.Equal("E", partes[0]);
        Assert.Equal("depois foi embora.", partes[1]);
    }
    [Theory]
    // Malcolm, v16: a 2ª parte "pra integrar os softwares de gestão de estoque…" foi encurtada sem o "pra".
    [InlineData("pra integrar os softwares de gestão de estoque com bancos de alimentos.", "integrar softwares de estoque com bancos de alimentos.", "pra integrar softwares de estoque com bancos de alimentos.")]
    [InlineData("pra integrar os softwares de gestão.", "Integrar os softwares.", "pra integrar os softwares.")]
    [InlineData("pra Dewey ver isso agora.", "Dewey ver isso.", "pra Dewey ver isso.")]
    [InlineData("pra integrar os softwares.", "pra integrar softwares.", "pra integrar softwares.")]
    // Thunderbolts (2026-12-10): a curta emendada vinha "e Culpe o governo…" e "que Sem jeito.".
    [InlineData("e que devemos culpar o governo dos EUA por sua investigação?", "Culpe o governo dos EUA pela investigação.", "e culpe o governo dos EUA pela investigação.")]
    [InlineData("que isso", "Sem jeito.", "que sem jeito.")]
    [InlineData("e o Bob disse que não.", "Bob negou.", "e Bob negou.")]
    [InlineData("Você sabe que posso retornar a ligação mais tarde.", "Posso te ligar depois.", "Posso te ligar depois.")]
    public void A_versao_curta_mantem_a_ligacao_do_comeco(string completa, string curta, string esperado) =>
        Assert.Equal(esperado, DivisaoFrase.ComLigacaoDoComeco(completa, curta));

    [Fact]
    public void Palavra_solta_da_frente_nao_conta_no_agrupamento() // Derry, 1:28
    {
        Palavra P(string t, double a, double b) => new(t, a, b);
        Assert.Equal(0.55, Dublador.DuracaoParaAgrupar([P("Right.", 88.42, 88.72), P("Come", 88.97, 89.1), P("on", 89.1, 89.2), P("then.", 89.2, 89.52)], 88.42, 89.52), 3);
        Assert.Equal(1.1, Dublador.DuracaoParaAgrupar([P("Right", 88.42, 88.72), P("come", 88.97, 89.1), P("on", 89.1, 89.2), P("then.", 89.2, 89.52)], 88.42, 89.52), 3);
        Assert.Equal(1.1, Dublador.DuracaoParaAgrupar([P("Right.", 88.42, 88.72), P("Come", 88.8, 89.1), P("then.", 89.2, 89.52)], 88.42, 89.52), 3);
    }
}
