using System.Buffers.Binary;
using Transcritor.Arquivo.Midia;

namespace Transcritor.Dublagem;

/// <summary>
/// Acertos na voz gerada antes de entrar na trilha: tira o silêncio que o OmniVoice põe nas pontas (mediana de 0,20 s no
/// começo e 0,19 s no fim, em 200 falas do Malcolm: sem tirar, a voz entra depois da boca e cada fala perde ~0,4 s do
/// tempo dela) e acerta o volume para seguir a intensidade da fala original.
/// </summary>
internal static partial class VozGerada
{
    /// <summary>Quadro abaixo do pico menos isto (dB) conta como silêncio.</summary>
    internal const double LimiarSilencio = 35;

    /// <summary>Folga deixada antes e depois da voz ao aparar (segundos).</summary>
    internal const double Margem = 0.03;

    private const double Quadro = 0.01;

    /// <summary>Duração máxima (segundos) do ruído solto no começo (<see cref="FimDoRuido"/>); mais longo pode ser palavra.</summary>
    internal const double RuidoMaximo = 0.15;

    /// <summary>Silêncio mínimo (segundos) entre o ruído solto e a voz: o fechamento de um "p" ou "t" é mais curto.</summary>
    internal const double PausaDepoisDoRuido = 0.05;

    /// <summary>
    /// WAV 16 bits mono sem o silêncio das pontas (mantém <see cref="Margem"/>); sem voz, devolve o mesmo. Com o
    /// <paramref name="texto"/>, sai também o ruído solto antes da fala (<see cref="FimDoRuido"/>).
    /// </summary>
    internal static byte[] Aparar(byte[] wav, string? texto = null)
    {
        var (amostras, taxa) = Ler(wav);
        var h = Math.Max(1, (int)(Quadro * taxa));
        var quadros = amostras.Length / h;
        if (quadros == 0)
        {
            return wav;
        }

        var energia = new double[quadros];
        for (var q = 0; q < quadros; q++)
        {
            double s = 0;
            for (var i = q * h; i < (q + 1) * h; i++)
            {
                s += (double)amostras[i] * amostras[i];
            }

            energia[q] = s / h;
        }

        var limiar = energia.Max() * Math.Pow(10, -LimiarSilencio / 10);
        var primeiro = Array.FindIndex(energia, e => e > limiar);
        var ultimo = Array.FindLastIndex(energia, e => e > limiar);
        if (primeiro < 0)
        {
            return wav;
        }

        if (texto is not null && !ComecaComChiado().IsMatch(texto))
        {
            primeiro = FimDoRuido(amostras, energia, h, primeiro);
        }

        var vogal = texto is not null && !ComecaComChiado().IsMatch(texto) && ComecaComVogal().IsMatch(texto) ? FimDoChiado(amostras, energia, h, primeiro) : primeiro;
        if (vogal == primeiro && texto is not null && VogalAntesDeChiado().IsMatch(texto))
        {
            vogal = FimDoRepetido(amostras, energia, h, primeiro);
        }

        var margem = (int)(Margem * taxa);
        var de = vogal > primeiro ? vogal * h : Math.Max(0, (primeiro * h) - margem); // a margem traria o chiado de volta
        var ate = Math.Min(amostras.Length, ((ultimo + 1) * h) + margem);
        return de == 0 && ate == amostras.Length ? wav : Escrever(amostras.AsSpan(de, ate - de), taxa);
    }

    /// <summary>
    /// Quadro em que a voz começa de verdade, quando antes dela há um ruído solto: até <see cref="RuidoMaximo"/> de som, depois
    /// <see cref="PausaDepoisDoRuido"/> ou mais de silêncio, bem mais baixo que a voz e agudo como um "s" (ou quase inaudível).
    /// O OmniVoice faz isso em cerca de 5% das vozes: "ss-Não é seguro." (Derry, 3:42). Sem ele, <paramref name="primeiro"/>.
    /// </summary>
    private static int FimDoRuido(short[] amostras, double[] energia, int h, int primeiro)
    {
        var pico = energia.Max();
        var limiar = pico * Math.Pow(10, -LimiarSilencio / 10);
        var pausa = (int)Math.Round(PausaDepoisDoRuido / Quadro);
        var fim = primeiro;
        while (true)
        {
            while (fim < energia.Length && energia[fim] > limiar)
            {
                fim++;
            }

            var volta = fim;
            while (volta < energia.Length && energia[volta] <= limiar)
            {
                volta++;
            }

            if (volta >= energia.Length || fim - primeiro > RuidoMaximo / Quadro)
            {
                return primeiro;
            }

            if (volta - fim < pausa)
            {
                fim = volta;
                continue;
            }

            var nivel = 10 * Math.Log10(energia.AsSpan(primeiro, fim - primeiro).ToArray().Max() / pico);
            double som = 0, diferenca = 0;
            for (var i = Math.Max(1, primeiro * h); i < fim * h; i++)
            {
                double d = amostras[i] - amostras[i - 1];
                som += (double)amostras[i] * amostras[i];
                diferenca += d * d;
            }

            return nivel <= -20 || (nivel <= -10 && diferenca >= 0.5 * som) ? volta : primeiro;
        }
    }

    /// <summary>Duração mínima e máxima (segundos) do chiado colado na vogal (<see cref="FimDoChiado"/>).</summary>
    internal const double ChiadoMinimo = 0.04, ChiadoMaximo = 0.2;

    /// <summary>
    /// Quadro em que a vogal começa, quando um chiado de "s" vem colado nela: "E eu destruí" saía "Se eu destruir" (Superman, 0:31),
    /// com 0,1 s de som agudo antes do "e". Cada quadro do chiado tem a maior parte da energia no agudo (a diferença entre amostras
    /// vizinhas passa a amostra), o que uma vogal nunca tem. Sem ele, <paramref name="primeiro"/>.
    /// </summary>
    private static int FimDoChiado(short[] amostras, double[] energia, int h, int primeiro)
    {
        var limiar = energia.Max() * Math.Pow(10, -LimiarSilencio / 10);
        var fim = primeiro;
        while (fim < energia.Length && (energia[fim] <= limiar || Agudo(fim)))
        {
            fim++;
        }

        var duracao = (fim - primeiro) * Quadro;
        return fim < energia.Length && duracao is >= ChiadoMinimo - 1e-9 and <= ChiadoMaximo ? fim : primeiro;

        bool Agudo(int q) => VozGerada.Agudo(amostras, energia, h, q);
    }

    /// <summary>Quanto dura (segundos) o "s" do fim da fala, no máximo, quando a seguinte vem a menos de <see cref="TraducaoLegenda.PausaColada"/> (<see cref="EncurtarChiadoFinal"/>).</summary>
    internal const double ChiadoFinalMaximo = 0.14;

    /// <summary>
    /// A fala com o "s" do fim encurtado para <see cref="ChiadoFinalMaximo"/>: em "Tá bom, mas..." ele durava 0,24 s e soava como chiado no
    /// começo do "Kino" da outra pessoa (Derry, 0:04). Só o chiado que vai até o fim da voz sai; sem ele, devolve o mesmo.
    /// </summary>
    internal static byte[] EncurtarChiadoFinal(byte[] wav)
    {
        var (amostras, taxa) = Ler(wav);
        var h = Math.Max(1, (int)(Quadro * taxa));
        var energia = new double[amostras.Length / h];
        for (var q = 0; q < energia.Length; q++)
        {
            for (var i = q * h; i < (q + 1) * h; i++)
            {
                energia[q] += (double)amostras[i] * amostras[i] / h;
            }
        }

        var limiar = energia.Length == 0 ? 0 : energia.Max() * Math.Pow(10, -LimiarSilencio / 10);
        var ultimo = Array.FindLastIndex(energia, e => e > limiar);
        var primeiro = ultimo;
        while (primeiro >= 0 && energia[primeiro] > limiar && Agudo(amostras, energia, h, primeiro))
        {
            primeiro--;
        }

        var ate = (primeiro + 1 + (int)Math.Round(ChiadoFinalMaximo / Quadro)) * h;
        if (primeiro < 0 || ate >= (ultimo + 1) * h)
        {
            return wav;
        }

        var saida = amostras.AsSpan(0, ate).ToArray();
        var queda = Math.Min(ate, (int)(0.04 * taxa));
        for (var i = 0; i < queda; i++)
        {
            saida[ate - 1 - i] = (short)(saida[ate - 1 - i] * i / (double)queda);
        }

        return Escrever(saida, taxa);
    }

    /// <summary>O quadro tem a maior parte da energia no agudo, como um "s".</summary>
    private static bool Agudo(short[] amostras, double[] energia, int h, int q)
    {
        double diferenca = 0;
        for (var i = Math.Max(1, q * h); i < (q + 1) * h; i++)
        {
            double d = amostras[i] - amostras[i - 1];
            diferenca += d * d;
        }

        return diferenca / h >= 0.5 * energia[q];
    }

    /// <summary>
    /// Quadro em que a vogal recomeça, quando a voz a diz duas vezes: "A... a Floresta Ocidental." (Derry, 1:15). Um toque de até
    /// <see cref="VogalRepetidaMaxima"/>, um buraco e de novo uma vogal. Só vale quando depois da vogal vem um som de "f" ou "s": dito
    /// uma vez só, ele seria agudo, e o "t" de "A torre" também faz buraco. Sem repetição, <paramref name="primeiro"/>.
    /// </summary>
    private static int FimDoRepetido(short[] amostras, double[] energia, int h, int primeiro)
    {
        var fim = Math.Min(energia.Length, primeiro + (int)Math.Round((VogalRepetidaMaxima + 0.02) / Quadro));
        var pico = energia.AsSpan(primeiro, fim - primeiro).ToArray().Max();
        var baixo = pico / 12; // 11 dB
        var buraco = primeiro;
        while (buraco < fim && energia[buraco] > baixo)
        {
            buraco++;
        }

        var volta = buraco;
        while (volta < energia.Length && energia[volta] <= baixo)
        {
            volta++;
        }

        return buraco < fim && volta - buraco is >= 4 and <= 15 && volta + 4 < energia.Length
            && Enumerable.Range(volta, 4).All(q => energia[q] > baixo && !Agudo(amostras, energia, h, q)) ? volta : primeiro;
    }

    /// <summary>Duração máxima (segundos) da vogal dita duas vezes (<see cref="FimDoRepetido"/>).</summary>
    internal const double VogalRepetidaMaxima = 0.1;

    /// <summary>Texto que começa com uma vogal sozinha antes de palavra com som de "f" ou "s": "A Floresta", "O senhor", "E se".</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"^\W*[aeoé] (?:f|s|x|c[eiéí]|ch)", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex VogalAntesDeChiado();

    /// <summary>Texto que começa com vogal que não chia ("Está" e "Isso" ficam fora em <see cref="ComecaComChiado"/>).</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"^\W*h?[aeiouáéíóúâêôãõà]", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ComecaComVogal();

    /// <summary>Texto que começa com som de "s", "x", "ch" ou "j" ("Está", "Sim", "Ele" não): o chiado solto pode ser dele.</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"^\W*(h?[eéê]?[sxz]|c[eéêiíh]|ç|j|g[eéêií]|p?s)", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ComecaComChiado();

    /// <summary>Nível (<see cref="Nivel(byte[])"/>, dBFS) abaixo do qual o áudio gerado não é fala: a fala fica de −17 a −28.</summary>
    internal const double NivelSemFala = -40;

    /// <summary>
    /// O gerador não falou: áudio vazio, quase mudo (nível abaixo de <see cref="NivelSemFala"/>) ou com parte audível
    /// curta demais para o texto (menos de 0,03 s por letra, mínimo 0,1 s; a fala normal fica perto de 0,07 s por letra).
    /// No Malcolm (en → pt, voz clonada por personagem) 16 de 734 falas voltaram com 0 amostras; com a voz masculina de
    /// alguns personagens, texto curto ("Minha vida é", "E.") voltava com 1,4 s a −51 dBFS ou menos em 2 de cada 3
    /// tentativas, e a lib montava isso como voz: a boca mexia sem som.
    /// </summary>
    internal static bool SemFala(byte[] wav, string texto)
    {
        var letras = texto.Count(char.IsLetterOrDigit);
        if (letras == 0)
        {
            return false;
        }

        var minimo = Math.Max(0.1, 0.03 * letras);
        return TrilhaVoz.Duracao(wav) < minimo || DuracaoAudivel(wav) < minimo || Nivel(wav) is not { } nivel || nivel < NivelSemFala;
    }

    /// <summary>Quadro abaixo do percentil 90 menos isto (dB) conta como pausa dentro da fala.</summary>
    internal const double LimiarPausa = 25;

    /// <summary>
    /// Encurta para <paramref name="maximo"/> segundos as pausas que a voz gerada faz no meio da fala (depois de ponto
    /// ou vírgula; até 0,6 s nas 201 falas medidas do Malcolm): a fala já é dividida onde a boca original para, então
    /// dentro dela a boca não para, e a pausa da voz deixava a boca mexendo sem som. 0 = não mexe.
    /// </summary>
    internal static byte[] EncurtarPausas(byte[] wav, double maximo)
    {
        var (amostras, taxa) = Ler(wav);
        var h = Math.Max(1, (int)(Quadro * taxa));
        var quadros = amostras.Length / h;
        if (maximo <= 0 || quadros < 20)
        {
            return wav;
        }

        var db = new double[quadros];
        for (var q = 0; q < quadros; q++)
        {
            double soma = 0;
            for (var k = q * h; k < (q + 1) * h; k++)
            {
                soma += (double)amostras[k] * amostras[k];
            }

            db[q] = 10 * Math.Log10((soma / h) + 1e-3);
        }

        var ordenados = (double[])db.Clone();
        Array.Sort(ordenados);
        var limiar = ordenados[(int)(0.9 * (quadros - 1))] - LimiarPausa;
        var primeiro = Array.FindIndex(db, d => d >= limiar);
        var ultimo = Array.FindLastIndex(db, d => d >= limiar);
        var manter = (int)Math.Round(maximo / Quadro);
        var saida = new List<short>(amostras.Length);
        var copiado = 0;
        var rampa = Math.Max(1, (int)(0.005 * taxa));
        for (var q = primeiro + 1; q < ultimo; q++)
        {
            if (db[q] >= limiar)
            {
                continue;
            }

            var fim = q;
            while (fim < ultimo && db[fim] < limiar)
            {
                fim++;
            }

            if (fim - q > manter)
            {
                // Fica metade da pausa permitida de cada lado; some o meio, com 5 ms de rampa em cada ponta do corte.
                var ate = (q + (manter / 2)) * h;
                var de = (fim - (manter - (manter / 2))) * h;
                var inicioTrecho = saida.Count;
                saida.AddRange(amostras.AsSpan(copiado, ate - copiado));
                for (var i = 0; i < rampa && i < saida.Count - inicioTrecho; i++)
                {
                    saida[^(i + 1)] = (short)(saida[^(i + 1)] * i / rampa);
                }

                copiado = de;
                for (var i = 0; i < rampa && de + i < amostras.Length; i++)
                {
                    amostras[de + i] = (short)(amostras[de + i] * i / rampa);
                }
            }

            q = fim;
        }

        if (copiado == 0)
        {
            return wav;
        }

        saida.AddRange(amostras.AsSpan(copiado));
        return Escrever(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(saida), taxa);
    }

    /// <summary>Menor pausa da voz gerada (segundos) que serve para abrir a pausa da boca nela.</summary>
    internal const double PausaInternaMinima = 0.03;

    /// <summary>
    /// Quanto a posição da pausa na voz pode se afastar da posição da pausa na boca (fração da fala). Em 1:29 do Malcolm
    /// a pausa depois de "Mas, ei," fica a 37% da voz e a de "But hey" a 14% da boca (0,22 s): o português gasta mais da
    /// fala no começo. A voz volta 0,25 s depois da boca, mas "Mas, ei" cai no "But hey" em vez de a boca abrir sem voz.
    /// </summary>
    internal const double DesvioPausa = 0.25;

    /// <summary>
    /// A voz com a pausa da boca aberta nela: quando a boca original para no meio da fala (hesitação) e a voz gerada é
    /// mais curta que a boca, a pausa interna da voz (quadros abaixo do percentil 90 menos <see cref="LimiarPausa"/>, de
    /// pelo menos <see cref="PausaInternaMinima"/>) que cai na mesma fração da fala (até <see cref="DesvioPausa"/> de
    /// diferença) ganha o silêncio que falta para a voz voltar junto com a boca. No Malcolm, em 1:29, "But hey… everything about me is different."
    /// tem 0,4 s de boca parada depois de "But hey"; "Mas, ei, tudo em mim mudou." começava depois da pausa e o "But hey"
    /// ficava de boca aberta sem voz. Nulo se a voz não tem pausa perto da posição certa.
    /// </summary>
    /// <param name="wav">Voz gerada (WAV 16 bits mono).</param>
    /// <param name="falaBoca">Tempo de boca falando, sem a pausa (segundos).</param>
    /// <param name="antesDaPausa">Tempo de boca falando antes da pausa (segundos).</param>
    /// <param name="pausa">Duração da pausa da boca (segundos).</param>
    internal static byte[]? ComPausa(byte[] wav, double falaBoca, double antesDaPausa, double pausa)
    {
        var (amostras, taxa) = Ler(wav);
        var h = Math.Max(1, (int)(Quadro * taxa));
        var quadros = amostras.Length / h;
        if (quadros < 20 || falaBoca <= 0 || pausa <= 0)
        {
            return null;
        }

        var db = new double[quadros];
        for (var q = 0; q < quadros; q++)
        {
            double soma = 0;
            for (var k = q * h; k < (q + 1) * h; k++)
            {
                soma += (double)amostras[k] * amostras[k];
            }

            db[q] = 10 * Math.Log10((soma / h) + 1e-3);
        }

        var ordenados = (double[])db.Clone();
        Array.Sort(ordenados);
        var limiar = ordenados[(int)(0.9 * (quadros - 1))] - LimiarPausa;
        var primeiro = Array.FindIndex(db, d => d >= limiar);
        var ultimo = Array.FindLastIndex(db, d => d >= limiar);
        if (primeiro < 0 || ultimo <= primeiro)
        {
            return null;
        }

        var alvo = antesDaPausa / falaBoca;
        var melhor = -1;
        var fimMelhor = -1;
        var desvio = DesvioPausa;
        for (var q = primeiro + 1; q < ultimo; q++)
        {
            if (db[q] >= limiar)
            {
                continue;
            }

            var fim = q;
            while (fim < ultimo && db[fim] < limiar)
            {
                fim++;
            }

            var meio = (q + fim) / 2;
            var d = Math.Abs(((meio - primeiro) / (double)(ultimo - primeiro)) - alvo);
            if ((fim - q) * Quadro >= PausaInternaMinima - 1e-9 && d <= desvio)
            {
                (melhor, fimMelhor, desvio) = (meio * h, fim, d);
            }

            q = fim;
        }

        if (melhor < 0)
        {
            return null;
        }

        // O silêncio que entra é o que falta para a voz voltar junto com a boca: o português gasta mais tempo antes da
        // pausa ("Mas, ei," 0,46 s para 0,22 s de "But hey") e a pausa da própria voz já conta. Inteira, a pausa da boca
        // deixava a voz voltar 0,5 s depois do ator.
        // Nunca mais que a pausa da boca: em 0:35 do Malcolm a voz curta pedia 0,8 s de silêncio numa respiração de 0,3 s
        // e a mãe ficava muda no meio de "…inside of mommy and take out this baby!".
        var falta = antesDaPausa + pausa - ((fimMelhor - primeiro) * Quadro);
        var extra = (int)(Math.Clamp(falta, 0, pausa) * taxa);
        var saida = new short[amostras.Length + extra];
        amostras.AsSpan(0, melhor).CopyTo(saida);
        amostras.AsSpan(melhor).CopyTo(saida.AsSpan(melhor + extra));
        return Escrever(saida, taxa);
    }

    /// <summary>Abaixo do percentil 90 dos quadros menos isto (dB), a voz ainda não é ouvida (ver <see cref="Ataque"/>).</summary>
    internal const double LimiarAudivel = 15;

    /// <summary>
    /// Quanto a voz demora, desde o começo do WAV, para ser ouvida (ataque) e quanto antes do fim ela deixa de ser
    /// (cauda): o 1º e o último quadro de 10 ms acima do percentil 90 menos <see cref="LimiarAudivel"/> (até 0,3 s cada).
    /// A voz gerada sobe e some devagar: no Malcolm, no arquivo final, ela era ouvida 0,08 s depois do começo planejado
    /// e deixava de ser 0,17 s antes do fim da fala original, com 0,85 da duração dela (na dublagem profissional, 1,03).
    /// </summary>
    internal static (double Ataque, double Cauda) Bordas(byte[] wav)
    {
        var (amostras, taxa) = Ler(wav);
        var h = Math.Max(1, (int)(Quadro * taxa));
        var quadros = amostras.Length / h;
        if (quadros < 5)
        {
            return (0, 0);
        }

        var db = new double[quadros];
        for (var q = 0; q < quadros; q++)
        {
            double soma = 0;
            for (var k = q * h; k < (q + 1) * h; k++)
            {
                soma += (double)amostras[k] * amostras[k];
            }

            db[q] = 10 * Math.Log10((soma / h) + 1e-3);
        }

        var ordenados = (double[])db.Clone();
        Array.Sort(ordenados);
        var limiar = ordenados[(int)(0.9 * (quadros - 1))] - LimiarAudivel;
        var primeiro = Array.FindIndex(db, d => d >= limiar);
        var ultimo = Array.FindLastIndex(db, d => d >= limiar);
        if (primeiro < 0)
        {
            return (0, 0);
        }

        var cauda = (amostras.Length / (double)taxa) - ((ultimo + 1) * Quadro);
        return (Math.Min(0.3, primeiro * Quadro), Math.Clamp(cauda, 0, 0.3));
    }

    /// <summary>Quanto a voz cai (dB abaixo do nível normal dela) no começo e no fim da <see cref="QuedaFinal"/>.</summary>
    internal const double QuedaDe = 6, QuedaAte = 20;

    /// <summary>
    /// Queda final menor que isto (ms) deixa a semente atrás das outras (<see cref="OpcoesDublagem.EvitarFimSeco"/>). Nos 14
    /// trechos da escuta do Derry v3, menos de 40 ms pegava 3 dos que soaram secos e nenhum outro. Não serve para
    /// reprovar: 5 a 24% das falas da dublagem profissional ficam abaixo (Superman, Derry, Malcolm).
    /// </summary>
    internal const double QuedaBoa = 40;

    /// <summary>Queda final menor que isto (ms) é fim seco: só 0 a 4% das falas profissionais e 8% das geradas.</summary>
    internal const double QuedaSeca = 25;

    /// <summary>
    /// Quanto tempo (ms) a voz leva, no fim da fala, para cair de <see cref="QuedaDe"/> a <see cref="QuedaAte"/> dB abaixo do
    /// nível normal dela (mediana dos quadros a menos de 30 dB do mais forte; quadros de 10 ms a cada 5 ms). Nula se a voz
    /// não chega a cair (fala colada na seguinte) ou é curta demais.
    /// </summary>
    /// <param name="amostras">A fala.</param>
    /// <param name="taxa">Amostras por segundo.</param>
    /// <param name="isolada">Depois da última amostra só há silêncio (a voz gerada, e não um trecho da trilha).</param>
    internal static double? QuedaFinal(ReadOnlySpan<short> amostras, int taxa, bool isolada)
    {
        var h = Math.Max(1, taxa / 200);
        var quadros = (amostras.Length / h) - 1;
        if (quadros < 10)
        {
            return null;
        }

        var db = new double[quadros + (isolada ? 2 : 0)];
        Array.Fill(db, double.NegativeInfinity);
        for (var q = 0; q < db.Length; q++)
        {
            double s = 0;
            for (var i = q * h; i < Math.Min((q + 2) * h, amostras.Length); i++)
            {
                s += (double)amostras[i] * amostras[i];
            }

            db[q] = s > 0 ? 10 * Math.Log10(s / (2 * h)) : double.NegativeInfinity;
        }

        var normal = Mediana(db.Where(d => d > db.Max() - 30).Select(d => (double?)d));
        var alto = Array.FindLastIndex(db, d => d > normal - QuedaDe);
        var baixo = alto < 0 ? -1 : Array.FindIndex(db, alto, d => d < normal - QuedaAte);
        return baixo >= 0 ? (baixo - alto) * 5 : isolada && alto >= 0 ? (db.Length - alto) * 5 : null;
    }

    /// <summary>Tempo até a voz ser ouvida (ver <see cref="Bordas"/>).</summary>
    internal static double Ataque(byte[] wav) => Bordas(wav).Ataque;

    /// <summary>Duração da parte que se ouve: sem o ataque e a cauda (ver <see cref="Bordas"/>).</summary>
    internal static double DuracaoAudivel(byte[] wav)
    {
        var (ataque, cauda) = Bordas(wav);
        return Math.Max(0.05, TrilhaVoz.Duracao(wav) - ataque - cauda);
    }

    /// <summary>Silêncio tirado por <see cref="Aparar"/> (segundos).</summary>
    internal static double Silencio(byte[] bruto, byte[] aparado) => TrilhaVoz.Duracao(bruto) - TrilhaVoz.Duracao(aparado);

    /// <summary>
    /// Nível da fala (dB relativo ao fundo de escala): média de energia da metade mais forte dos quadros de 20 ms, para
    /// não contar pausas. Nulo sem amostras.
    /// </summary>
    internal static double? Nivel(ReadOnlySpan<short> amostras, int taxa)
    {
        var h = Math.Max(1, (int)(0.02 * taxa));
        var quadros = amostras.Length / h;
        if (quadros == 0)
        {
            return null;
        }

        var energia = new double[quadros];
        for (var q = 0; q < quadros; q++)
        {
            double s = 0;
            for (var i = q * h; i < (q + 1) * h; i++)
            {
                s += (double)amostras[i] * amostras[i];
            }

            energia[q] = s / h;
        }

        return NivelDosQuadros(energia);
    }

    /// <summary>
    /// Nível (dBFS) a partir da energia (média dos quadrados, amostras de 16 bits) de quadros de 20 ms: média da metade mais
    /// forte, para não contar pausas. Nulo sem quadros ou sem energia.
    /// </summary>
    internal static double? NivelDosQuadros(IEnumerable<double> energias)
    {
        var energia = energias.ToArray();
        if (energia.Length == 0)
        {
            return null;
        }

        Array.Sort(energia);
        var fortes = energia.AsSpan(energia.Length / 2);
        double media = 0;
        foreach (var e in fortes)
        {
            media += e / fortes.Length;
        }

        return media <= 0 ? null : 10 * Math.Log10(media / (32768.0 * 32768.0));
    }

    /// <summary>
    /// Energia dos quadros de 20 ms de <paramref name="amostras"/> (que começam em <paramref name="inicio"/> segundos da
    /// mídia) cujo meio cai num dos <paramref name="trechos"/> (segundos da mídia), para <see cref="NivelDosQuadros"/>.
    /// </summary>
    internal static void QuadrosNosTrechos(
        ReadOnlySpan<short> amostras, int taxa, double inicio, IEnumerable<(double Inicio, double Fim)> trechos, List<double> energias)
    {
        var h = Math.Max(1, (int)(0.02 * taxa));
        var quadros = amostras.Length / h;
        var dentro = new bool[quadros];
        foreach (var (de, ate) in trechos)
        {
            var a = Math.Max(0, (int)Math.Ceiling((((de - inicio) * taxa) - (h / 2.0)) / h));
            var b = Math.Min(quadros - 1, (int)Math.Floor((((ate - inicio) * taxa) - (h / 2.0)) / h));
            for (var q = a; q <= b; q++)
            {
                dentro[q] = true;
            }
        }

        for (var q = 0; q < quadros; q++)
        {
            if (!dentro[q])
            {
                continue;
            }

            double s = 0;
            for (var i = q * h; i < (q + 1) * h; i++)
            {
                s += (double)amostras[i] * amostras[i];
            }

            energias.Add(s / h);
        }
    }

    /// <summary>
    /// Quanto a voz mono perde ao ser posta nos dois canais de uma mistura estéreo pelo ffmpeg (<c>aformat</c>): cada
    /// canal leva a voz a −3 dB (medido com um seno de 440 Hz: −27,1 dB no mono, −30,1 dB em cada canal).
    /// </summary>
    internal const double PerdaMonoEstereo = 3.0;

    /// <summary>Maior ganho aplicado à trilha inteira para chegar ao volume da voz original (dB).</summary>
    internal const double VolumeVozMaximo = 6;

    /// <summary>
    /// Ganho da trilha dublada (dB) para ela ter, na mistura estéreo, o volume da voz original (a mistura menos o fundo,
    /// nas palavras): no Malcolm a voz dublada saía 10 dB acima da original, 30 dB acima do fundo (original 15, dublagem
    /// profissional 17), e o usuário ouviu "como se estivesse sendo gravado no microfone". Nulo sem os dois níveis.
    /// </summary>
    /// <param name="nivelOriginal">Nível da voz original, por canal da mistura (dBFS).</param>
    /// <param name="nivelDubladaMono">Nível da trilha dublada, mono (dBFS).</param>
    /// <param name="acima">Quanto a voz dublada fica acima da original (dB).</param>
    internal static double? GanhoVolumeVoz(double? nivelOriginal, double? nivelDubladaMono, double acima = 0) =>
        nivelOriginal is { } o && nivelDubladaMono is { } d
            ? Math.Round(Math.Clamp(o + acima - (d - PerdaMonoEstereo), -30, VolumeVozMaximo), 1)
            : null;

    /// <summary>Nível de um WAV 16 bits mono (ver <see cref="Nivel(ReadOnlySpan{short}, int)"/>).</summary>
    internal static double? Nivel(byte[] wav)
    {
        var (amostras, taxa) = Ler(wav);
        return Nivel(amostras, taxa);
    }

    /// <summary>Rampa (segundos) nas pontas de um trecho com ganho próprio (<see cref="GanhoNosTrechos"/>).</summary>
    internal const double RampaGanho = 0.05;

    /// <summary>
    /// Aplica a cada trecho (segundos, sem sobreposição) o seu ganho em dB, com rampa de <see cref="RampaGanho"/> s nas
    /// pontas; fora dos trechos, nada muda. Amostra que passaria do limite fica no limite.
    /// </summary>
    internal static byte[] GanhoNosTrechos(byte[] wav, IReadOnlyList<(double Inicio, double Fim, double Db)> trechos)
    {
        var (amostras, taxa) = Ler(wav);
        var rampa = Math.Max(1, (int)(RampaGanho * taxa));
        foreach (var (inicio, fim, db) in trechos)
        {
            var a = Math.Clamp((int)(inicio * taxa), 0, amostras.Length);
            var b = Math.Clamp((int)(fim * taxa), a, amostras.Length);
            var alvo = Math.Pow(10, db / 20);
            for (var i = a; i < b; i++)
            {
                var borda = Math.Min(1.0, Math.Min(i - a, b - 1 - i) / (double)rampa);
                var g = 1 + ((alvo - 1) * borda);
                amostras[i] = (short)Math.Clamp(Math.Round(amostras[i] * g), short.MinValue, short.MaxValue);
            }
        }

        return Escrever(amostras, taxa);
    }

    /// <summary>Rampa de <paramref name="segundos"/> no começo e no fim (o som recortado de dentro da cena não começa nem acaba de golpe).</summary>
    internal static byte[] BordasSuaves(byte[] wav, double segundos)
    {
        var (amostras, taxa) = Ler(wav);
        var n = Math.Min(amostras.Length / 2, (int)(segundos * taxa));
        for (var i = 0; i < n; i++)
        {
            var f = i / (double)n;
            amostras[i] = (short)(amostras[i] * f);
            amostras[amostras.Length - 1 - i] = (short)(amostras[amostras.Length - 1 - i] * f);
        }

        return Escrever(amostras, taxa);
    }

    /// <summary>Aplica <paramref name="db"/> de ganho, sem deixar o pico passar de −1 dBFS.</summary>
    internal static byte[] Ganho(byte[] wav, double db)
    {
        if (Math.Abs(db) < 0.1)
        {
            return wav;
        }

        var (amostras, taxa) = Ler(wav);
        var pico = 1;
        foreach (var a in amostras)
        {
            pico = Math.Max(pico, Math.Abs((int)a));
        }

        var fator = Math.Min(Math.Pow(10, db / 20), 0.89 * 32767 / pico);
        var saida = new short[amostras.Length];
        for (var i = 0; i < amostras.Length; i++)
        {
            saida[i] = (short)Math.Clamp(Math.Round(amostras[i] * fator), short.MinValue, short.MaxValue);
        }

        return Escrever(saida, taxa);
    }

    /// <summary>
    /// Ganho (dB) para a fala dublada seguir a intensidade da original: a diferença da original para a mediana das
    /// originais, vezes <paramref name="proporcao"/> e limitada a ±<paramref name="variacao"/>, aplicada sobre a mediana das
    /// dubladas.
    /// </summary>
    internal static double GanhoIntensidade(
        double? original, double medianaOriginal, double? dublada, double medianaDublada, double variacao, double proporcao = 1)
    {
        if (original is null || dublada is null)
        {
            return 0;
        }

        // Mais que GanhoMaximo é áudio sem fala (o gerador falhou): amplificar só traria chiado.
        var alvo = medianaDublada + Math.Clamp(proporcao * (original.Value - medianaOriginal), -variacao, variacao);
        return Math.Min(GanhoMaximo, alvo - dublada.Value);
    }

    /// <summary>Maior ganho aplicado a uma fala para seguir a intensidade da original (dB).</summary>
    internal const double GanhoMaximo = 15;

    /// <summary>Mediana dos valores não nulos (0 sem nenhum).</summary>
    internal static double Mediana(IEnumerable<double?> valores)
    {
        var v = valores.OfType<double>().Order().ToList();
        return v.Count == 0 ? 0 : v.Count % 2 == 1 ? v[v.Count / 2] : (v[(v.Count / 2) - 1] + v[v.Count / 2]) / 2;
    }

    /// <summary>Amostras e taxa de um WAV 16 bits mono.</summary>
    internal static (short[] Amostras, int Taxa) Amostras(byte[] wav) => Ler(wav);

    /// <summary>Soma <paramref name="outra"/> em <paramref name="trilha"/> a partir de <paramref name="de"/>; o que passaria do limite fica nele.</summary>
    internal static void Somar(short[] trilha, ReadOnlySpan<short> outra, int de)
    {
        for (var i = 0; i < outra.Length && de + i < trilha.Length; i++)
        {
            trilha[de + i] = (short)Math.Clamp(trilha[de + i] + outra[i], short.MinValue, short.MaxValue);
        }
    }

    internal static (short[] Amostras, int Taxa) Ler(byte[] wav)
    {
        var (formato, inicio, tamanho) = RecorteWav.LerChunks(wav);
        var taxa = BinaryPrimitives.ReadInt32LittleEndian(formato.AsSpan(4));
        var n = (int)Math.Min(tamanho, wav.Length - inicio) / 2;
        var amostras = new short[n];
        for (var i = 0; i < n; i++)
        {
            amostras[i] = BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(inicio + (i * 2)));
        }

        return (amostras, taxa);
    }

    internal static byte[] Escrever(ReadOnlySpan<short> amostras, int taxa)
    {
        var dados = amostras.Length * 2;
        var c = new byte[44 + dados];
        "RIFF"u8.CopyTo(c);
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(4), 36 + dados);
        "WAVE"u8.CopyTo(c.AsSpan(8));
        "fmt "u8.CopyTo(c.AsSpan(12));
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(16), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(20), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(24), taxa);
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(28), taxa * 2);
        BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(32), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(34), 16);
        "data"u8.CopyTo(c.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(40), dados);
        for (var i = 0; i < amostras.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(c.AsSpan(44 + (i * 2)), amostras[i]);
        }

        return c;
    }
}
