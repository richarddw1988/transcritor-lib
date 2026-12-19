namespace Transcritor.Dublagem;

/// <summary>Fala a encaixar: onde o original começa e quanto a fala dublada dura no ritmo natural.</summary>
internal sealed record ItemEncaixe(double Inicio, double Fim, double DuracaoNatural)
{
    /// <summary>Quem fala; nulo quando não se sabe.</summary>
    public int? Falante { get; init; }

    /// <summary>Sílabas do texto dublado; nulo quando não se sabe (a voz pode ser desacelerada sem olhar o texto).</summary>
    public int? Silabas { get; init; }
}

/// <summary>Onde e com que duração a fala entra na trilha.</summary>
/// <param name="Inicio">Início na trilha (segundos).</param>
/// <param name="Duracao">Duração na trilha (segundos).</param>
/// <param name="Aceleracao">Natural ÷ gerada (1 = natural).</param>
/// <param name="Cortada">Gerada com <see cref="OpcoesDublagem.AceleracaoLimite"/> e cortada em <see cref="Duracao"/>.</param>
internal sealed record Encaixe(double Inicio, double Duracao, double Aceleracao, bool Cortada)
{
    /// <summary>Duração da voz depois de mudar o ritmo (maior que <see cref="Duracao"/> quando cortada).</summary>
    public double DuracaoGerada { get; init; } = Duracao;
}

/// <summary>
/// Encaixa as falas dubladas no tempo das originais sem deixar o atraso se acumular. Primeiro tenta terminar junto com a
/// boca (o fim da fala original), de <see cref="OpcoesDublagem.DesaceleracaoMaxima"/> (mais lenta) a
/// <see cref="OpcoesDublagem.AceleracaoMaxima"/> (mais rápida; até <see cref="OpcoesDublagem.AceleracaoLimite"/> se
/// nem encurtada coube); senão, tenta terminar antes da seguinte começar,
/// acelerando até <see cref="OpcoesDublagem.AceleracaoMaxima"/>; se não der, pode invadir a seguinte
/// em até <see cref="OpcoesDublagem.AtrasoMaximo"/> acelerando até <see cref="OpcoesDublagem.AceleracaoLimite"/>; o que
/// ainda sobra é cortado. Como nenhuma fala passa do início da seguinte + o atraso máximo, a seguinte nunca começa mais
/// atrasada que isso. Quando a seguinte é de outra pessoa, a fala termina por cima dela em vez de ser cortada
/// (<see cref="SobreposicaoMaxima"/>), como os atores fizeram no original.
/// </summary>
internal static class EncaixeTempo
{
    /// <summary>Aceleração tão pequena que não vale gerar a fala de novo (não se ouve).</summary>
    internal const double Tolerancia = 1.03;

    /// <summary>
    /// Quanto do fim da fala pode soar por cima da fala de outra pessoa, depois do atraso máximo, em vez de ser cortado
    /// (segundos). No Superman, 7 das 8 falas cortadas eram de quem foi interrompido por outra pessoa: "Não sei se é
    /// crítica." saía "Não sei", "Já é tarde." saía "Já é ta".
    /// </summary>
    internal const double SobreposicaoMaxima = 0.6;

    /// <summary>
    /// Corte tão pequeno (segundos) que a fala sai inteira, mesmo passando do limite: as duas se somam nesse pedaço, que
    /// fica na cauda da voz. No Superman (v22b), "Nada." (6:25) passava 0,04 s do limite e o corte, com o fade de
    /// <see cref="TrilhaVoz.Fade"/>, comia o fim da vogal.
    /// </summary>
    internal const double CortePequeno = 0.1;

    /// <summary>
    /// Voz mais curta que isto (segundos) não é acelerada se, no ritmo natural, termina antes da fala seguinte: ganha
    /// menos de 0,1 s e perde a palavra ("Como?" de 0,26 s acelerado para 0,23 s com 0,9 s de silêncio depois).
    /// Era 0,5; "Kino," de 0,51 s (Derry, 0:04) saía a 1,26× com 1 s livre depois. Nas 19 falas do Derry e do Superman que a mudança
    /// alcança, a voz passa da boca em 0,12 s no máximo.
    /// </summary>
    internal const double VozCurta = 0.7;

    /// <summary>
    /// Quanto a mais (segundos) que o atraso máximo a fala seguinte da mesma pessoa pode esperar, se ainda termina com a boca no
    /// ritmo natural. No Superman (6:25), "Nada." saía a 1,3× e cortada enquanto "Eu disse que namoro não é pra mim.", logo depois,
    /// era esticada para 0,9×.
    /// </summary>
    internal const double AtrasoComSobra = 0.4;

    /// <summary>
    /// Silêncio (segundos) entre a fala que tem tempo de sobra e a seguinte: esticada até encostar nela, "num cacto?" perdia o "to"
    /// debaixo da fala do Superman (1:40).
    /// </summary>
    internal const double Respiro = 0.1;

    /// <summary>
    /// Quanto a fala pode passar do fim da boca (segundos), no silêncio antes da seguinte, para não ser acelerada: o mesmo
    /// tempo que o encurtamento já dá à tradução (<see cref="Dublador.PassarDaBocaSemEncurtar"/>). Terminando sempre com a
    /// boca, 120 das 335 falas do Derry e do Superman (dub75) saíam até 1,29× mais rápidas com silêncio depois; a IA que ouviu
    /// ouviu "Você precisou de ajuda pra limpar o peixe!" corrida (1,15×) com 3,2 s de silêncio em seguida (2026-12-18).
    /// </summary>
    internal const double PassarDaBoca = Dublador.PassarDaBocaSemEncurtar;

    /// <summary>
    /// Voz com pelo menos isto por sílaba (segundos) já sai lenta do gerador e não é desacelerada: "Vem." (Derry, 0:32) tinha
    /// 0,57 s e ainda ia a 0,9× ("Vêeem"). Nas falas do Derry e do Superman (dub75) a mediana é 0,18 s por sílaba e 0,28 fica
    /// acima de 85% delas.
    /// </summary>
    internal const double VozLentaPorSilaba = 0.28;

    internal static IReadOnlyList<Encaixe> Calcular(IReadOnlyList<ItemEncaixe> itens, double duracaoTotal, OpcoesDublagem opcoes)
    {
        var saida = new List<Encaixe>(itens.Count);
        var fimAnterior = 0.0;
        for (var i = 0; i < itens.Count; i++)
        {
            var item = itens[i];
            var proximo = i + 1 < itens.Count ? itens[i + 1].Inicio : Math.Max(duracaoTotal, item.Fim);
            var limite = i + 1 < itens.Count ? proximo + opcoes.AtrasoMaximo : proximo;
            if (i + 1 < itens.Count && itens[i + 1] is var depois && item.Falante is { } quem && depois.Falante == quem)
            {
                // A seguinte é da mesma pessoa e tem tempo de sobra: começa mais tarde e ainda termina com a boca.
                limite = Math.Clamp(depois.Fim - depois.DuracaoNatural, limite, limite + AtrasoComSobra);
            }

            var natural = Math.Max(0.05, item.DuracaoNatural);

            var inicio = Math.Max(item.Inicio, fimAnterior);
            if (inicio + natural > proximo)
            {
                inicio = Math.Max(Math.Max(0, item.Inicio - opcoes.Antecipacao), fimAnterior);
            }

            var livre = proximo - inicio;
            var boca = Math.Min(livre, item.Fim - inicio + opcoes.FolgaFim);
            if (i + 1 < itens.Count && boca > natural)
            {
                boca = Math.Max(natural, Math.Min(boca, livre - Respiro));
            }

            // Mais longa que a boca e com silêncio depois: usa até PassarDaBoca dele antes de acelerar. A que nem acelerada até o
            // limite caberia na boca continua no caminho de antes (1,15× invadindo a seguinte), que acelera menos.
            if (boca > 0 && natural > boca * Tolerancia && natural <= boca * opcoes.AceleracaoLimite && livre > boca)
            {
                boca = Math.Max(boca, Math.Min(natural, Math.Min(boca + PassarDaBoca, i + 1 < itens.Count ? livre - Respiro : livre)));
            }

            var razao = boca > 0 ? natural / boca : double.MaxValue;
            Encaixe e;
            if (razao < 1 && item.Silabas is > 0 and var silabas && natural / silabas >= VozLentaPorSilaba && natural <= livre)
            {
                e = new(inicio, natural, 1, false);
            }
            else if (natural <= VozCurta && razao > 1 && natural <= livre)
            {
                e = new(inicio, natural, 1, false);
            }
            else if (boca > 0 && razao >= opcoes.DesaceleracaoMaxima && razao <= opcoes.AceleracaoMaxima)
            {
                // Termina junto com a boca; tão perto do natural que não se ouve a diferença, fica natural.
                e = razao is >= 1 / Tolerancia and <= Tolerancia ? new(inicio, natural, 1, false) : new(inicio, boca, razao, false);
            }
            else if (boca > 0 && razao < opcoes.DesaceleracaoMaxima)
            {
                e = new(inicio, natural / opcoes.DesaceleracaoMaxima, opcoes.DesaceleracaoMaxima, false);
            }
            else if (boca > 0 && razao <= opcoes.AceleracaoLimite)
            {
                // Não coube na boca nem encurtada: acelera até o limite para terminar com ela, em vez de invadir a pausa.
                e = new(inicio, boca, razao, false);
            }
            else if (natural / opcoes.AceleracaoMaxima <= livre)
            {
                // Já passa da boca: no silêncio até a seguinte, acelera só o que não couber nele (com o respiro).
                var ate = i + 1 < itens.Count ? livre - Respiro : livre;
                e = natural <= ate ? new(inicio, natural, 1, false)
                    : ate * opcoes.AceleracaoMaxima >= natural ? new(inicio, ate, natural / ate, false)
                    : new(inicio, natural / opcoes.AceleracaoMaxima, opcoes.AceleracaoMaxima, false);
            }
            else if (natural <= livre * Tolerancia)
            {
                e = new(inicio, natural, 1, false);
            }
            else if (livre > 0 && natural / livre <= opcoes.AceleracaoMaxima)
            {
                e = new(inicio, livre, natural / livre, false);
            }
            else
            {
                var comMaxima = natural / opcoes.AceleracaoMaxima;
                var ate = limite - inicio;
                if (inicio + comMaxima <= limite)
                {
                    e = new(inicio, comMaxima, opcoes.AceleracaoMaxima, false);
                }
                else if (ate > 0 && natural / ate <= opcoes.AceleracaoLimite)
                {
                    e = new(inicio, ate, natural / ate, false);
                }
                else
                {
                    e = new(inicio, Math.Max(0, ate), opcoes.AceleracaoLimite, true)
                    {
                        DuracaoGerada = natural / opcoes.AceleracaoLimite,
                    };
                }
            }

            // A seguinte começa onde começaria com esta cortada; só o som das duas se cruza.
            fimAnterior = e.Inicio + e.Duracao;
            if (e.Cortada && e.Duracao > 0 && ((i + 1 < itens.Count && e.DuracaoGerada - e.Duracao <= CortePequeno) || PodeSobrepor(itens, i, e)))
            {
                e = e with { Duracao = e.DuracaoGerada, Cortada = false };
            }

            saida.Add(e);
        }

        return saida;
    }

    /// <summary>
    /// O fim da fala cabe por cima da seguinte, de outra pessoa, sem chegar à fala depois dela (fora um pedaço de até
    /// <see cref="CortePequeno"/>: no Superman, 2:54, "O secretário de Defesa?" perdia o fim por menos que isso).
    /// </summary>
    private static bool PodeSobrepor(IReadOnlyList<ItemEncaixe> itens, int i, Encaixe e)
    {
        if (i + 1 >= itens.Count || itens[i].Falante is not { } quem || itens[i + 1].Falante is not { } outro || quem == outro
            || e.DuracaoGerada - e.Duracao > SobreposicaoMaxima)
        {
            return false;
        }

        return i + 2 >= itens.Count || e.Inicio + e.DuracaoGerada <= itens[i + 2].Inicio + CortePequeno;
    }
}
