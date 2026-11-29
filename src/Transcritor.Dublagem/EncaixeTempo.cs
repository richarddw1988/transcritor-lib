namespace Transcritor.Dublagem;

/// <summary>Fala a encaixar: onde o original começa e quanto a fala dublada dura no ritmo natural.</summary>
internal sealed record ItemEncaixe(double Inicio, double Fim, double DuracaoNatural);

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
/// atrasada que isso.
/// </summary>
internal static class EncaixeTempo
{
    /// <summary>Aceleração tão pequena que não vale gerar a fala de novo (não se ouve).</summary>
    internal const double Tolerancia = 1.03;

    internal static IReadOnlyList<Encaixe> Calcular(IReadOnlyList<ItemEncaixe> itens, double duracaoTotal, OpcoesDublagem opcoes)
    {
        var saida = new List<Encaixe>(itens.Count);
        var fimAnterior = 0.0;
        for (var i = 0; i < itens.Count; i++)
        {
            var item = itens[i];
            var proximo = i + 1 < itens.Count ? itens[i + 1].Inicio : Math.Max(duracaoTotal, item.Fim);
            var limite = i + 1 < itens.Count ? proximo + opcoes.AtrasoMaximo : proximo;
            var natural = Math.Max(0.05, item.DuracaoNatural);

            var inicio = Math.Max(item.Inicio, fimAnterior);
            if (inicio + natural > proximo)
            {
                inicio = Math.Max(Math.Max(0, item.Inicio - opcoes.Antecipacao), fimAnterior);
            }

            var livre = proximo - inicio;
            var boca = Math.Min(livre, item.Fim - inicio + opcoes.FolgaFim);
            var razao = boca > 0 ? natural / boca : double.MaxValue;
            Encaixe e;
            if (boca > 0 && razao >= opcoes.DesaceleracaoMaxima && razao <= opcoes.AceleracaoMaxima)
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
                e = new(inicio, natural / opcoes.AceleracaoMaxima, opcoes.AceleracaoMaxima, false);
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

            saida.Add(e);
            fimAnterior = e.Inicio + e.Duracao;
        }

        return saida;
    }
}
