namespace Transcritor.Dublagem;

/// <summary>
/// Onde a voz original começa, para e termina, pela energia do áudio (canal central nos filmes), em quadros de 10 ms.
/// Os tempos das palavras do Whisper não bastam: no Malcolm o começo da frase vinha 0,10 s antes da voz (mediana; erro
/// típico 0,16 s, p90 0,31 s) e as palavras se esticam sobre as pausas (2 de 218 frases com pausa entre palavras, 49
/// com pausa de 0,25 s ou mais na energia).
/// </summary>
internal sealed class BocaOriginal
{
    /// <summary>Quadros por segundo do envelope.</summary>
    internal const int Quadros = 100;

    /// <summary>Abaixo do percentil 90 da fala menos isto (dB) conta como boca fechada.</summary>
    internal const double Queda = 12;

    /// <summary>Quanto o começo ou o fim pode mudar em relação ao Whisper (segundos).</summary>
    internal const double Busca = 0.3;

    /// <summary>Quanto o começo pode mudar em relação ao da 1ª palavra (segundos); ver <see cref="OpcoesDublagem.AjustarPelaVoz"/>.</summary>
    internal const double BuscaInicio = 0.4;

    /// <summary>Pedaço mínimo de cada lado de uma pausa para dividir a fala (segundos).</summary>
    internal const double ParteMinima = 0.8;

    /// <summary>Pausa a partir da qual basta <see cref="ParteMinimaPausaLonga"/> de cada lado (segundos).</summary>
    internal const double PausaLonga = 0.5;

    /// <summary>Pedaço mínimo de cada lado de uma pausa longa (segundos).</summary>
    internal const double ParteMinimaPausaLonga = 0.25;

    private const int Ativos = 5;
    private const int Inativos = 8;

    private readonly float[] _db;

    internal BocaOriginal(float[] db) => _db = db;

    /// <summary>Envelope (dB por quadro de 10 ms) de PCM 16 bits mono cru, lido aos pedaços.</summary>
    internal static BocaOriginal DePcm(Stream pcm, int taxa)
    {
        var porQuadro = taxa / Quadros;
        var lista = new List<float>((int)(pcm.Length / 2 / porQuadro) + 1);
        var bloco = new byte[porQuadro * 2 * 1000];
        int lidos;
        var resto = Array.Empty<byte>();
        while ((lidos = pcm.Read(bloco, 0, bloco.Length)) > 0)
        {
            var dados = resto.Length == 0 ? bloco.AsSpan(0, lidos) : [.. resto, .. bloco.AsSpan(0, lidos)];
            var inteiros = dados.Length / (porQuadro * 2);
            for (var q = 0; q < inteiros; q++)
            {
                double s = 0;
                for (var i = 0; i < porQuadro; i++)
                {
                    var a = (short)(dados[(q * porQuadro * 2) + (i * 2)] | (dados[(q * porQuadro * 2) + (i * 2) + 1] << 8));
                    s += (double)a * a;
                }

                lista.Add((float)(10 * Math.Log10((s / porQuadro / (32768.0 * 32768.0)) + 1e-10)));
            }

            resto = dados[(inteiros * porQuadro * 2)..].ToArray();
        }

        return new BocaOriginal([.. lista]);
    }

    /// <summary>
    /// Onde a voz abre perto de <paramref name="inicio"/> (até <see cref="BuscaInicio"/>) e fecha perto de
    /// <paramref name="fim"/> (até <see cref="Busca"/>); nulo onde não achar subida ou descida (fala colada na vizinha).
    /// </summary>
    /// <param name="inicio">Começo que o reconhecimento deu à fala.</param>
    /// <param name="fim">Fim que o reconhecimento deu à fala.</param>
    /// <param name="inicioMaximo">
    /// Até onde procurar a subida depois de <paramref name="inicio"/> (o Whisper às vezes estica a 1ª palavra para trás,
    /// e a voz abre depois); nulo = <see cref="BuscaInicio"/>. Para trás, sempre <see cref="BuscaInicio"/> (às vezes ele
    /// marca o começo atrasado).
    /// </param>
    internal (double? Inicio, double? Fim) Bordas(double inicio, double fim, double? inicioMaximo = null)
    {
        var limiar = Limiar(inicio, fim);
        if (limiar is null)
        {
            return (null, null);
        }

        return Bordas(inicio, fim, limiar.Value, inicioMaximo ?? (inicio + BuscaInicio));
    }

    /// <summary>Quanto o som achado antes da palavra passa do que há nela para a palavra contar como marcada no silêncio (dB).</summary>
    internal const double SomForaDaPalavra = 15;

    /// <summary>Até quanto antes da palavra marcada no silêncio o som dela é procurado (segundos).</summary>
    internal const double BuscaPalavraSolta = 1;

    /// <summary>Menor distância (segundos) entre a fala anterior e o som procurado.</summary>
    internal const double DistanciaDaAnterior = 0.15;

    /// <summary>
    /// Onde está o som da fala curta que o Whisper marcou no silêncio: o trecho mais forte até
    /// <see cref="BuscaPalavraSolta"/> antes dela, sem encostar na fala anterior, quando ele passa do que há na fala em
    /// <see cref="SomForaDaPalavra"/>. Nulo quando a fala tem som. No Derry (2026-12-13) "Nope." soa em 472,2 s (a legenda
    /// entra em 471,97 s) e foi marcado em 472,85 s, sobre silêncio.
    /// </summary>
    internal (double Inicio, double Fim)? SomAntes(double inicio, double fim, double fimAnterior)
    {
        const int margem = 5;
        var a = Q(inicio) - margem;
        var b = Math.Min(_db.Length - 1, Q(fim) + margem);
        var de = Math.Max(0, Math.Max(Q(fimAnterior + DistanciaDaAnterior), Q(inicio - BuscaPalavraSolta)));
        if (a <= de || a > b)
        {
            return null;
        }

        var pico = de;
        for (var q = de; q < a; q++)
        {
            pico = _db[q] > _db[pico] ? q : pico;
        }

        if (_db[a..(b + 1)].Max() > _db[pico] - SomForaDaPalavra)
        {
            return null;
        }

        // Do pico para os lados, enquanto a voz não some por mais de alguns quadros.
        var limiar = _db[pico] - Queda;
        int Borda(int passo, int limite)
        {
            var ultimo = pico;
            for (var q = pico; q != limite && Math.Abs(q - ultimo) <= Inativos; q += passo)
            {
                ultimo = _db[q] >= limiar ? q : ultimo;
            }

            return ultimo;
        }

        return (Borda(-1, de - 1) / (double)Quadros, (Borda(1, a) + 1) / (double)Quadros);
    }

    /// <summary>Há áudio nesse trecho para procurar a voz? (Falso além do fim do áudio ou em trecho curto demais.)</summary>
    internal bool TemAudio(double inicio, double fim) => Limiar(inicio, fim) is not null;

    private (double? Inicio, double? Fim) Bordas(double inicio, double fim, float limiarVoz, double inicioMaximo)
    {
        float? limiar = limiarVoz;

        var a = Q(inicio);
        var b = Q(fim);
        int? subida = null;
        int? descida = null;
        var frente = Math.Max(0, Q(inicioMaximo) - a);
        var tras = (int)(BuscaInicio * Quadros);
        for (var d = 0; d <= Math.Max(frente, tras) && subida is null; d++)
        {
            if (d <= frente && Sobe(a + d, limiar.Value))
            {
                subida = a + d;
            }
            else if (d <= tras && Sobe(a - d, limiar.Value))
            {
                subida = a - d;
            }
        }

        for (var d = 0; d <= (int)(Busca * Quadros) && descida is null; d++)
        {
            foreach (var q in new[] { b - d, b + d })
            {
                descida ??= Desce(q, limiar.Value) ? q : null;
            }
        }

        return (subida / (double?)Quadros, descida / (double?)Quadros);
    }

    /// <summary>
    /// Começo e fim da voz perto dos do Whisper, sem passar de <paramref name="minimo"/> e <paramref name="maximo"/>;
    /// onde não achar, fica o do Whisper.
    /// </summary>
    internal (double Inicio, double Fim) Ajustar(double inicio, double fim, double minimo, double maximo)
    {
        var (subida, descida) = Bordas(inicio, fim);
        var novoInicio = subida is { } s ? Math.Max(minimo, s) : inicio;
        var novoFim = descida is { } e ? Math.Min(maximo, e) : fim;
        return novoFim - novoInicio >= 0.2 ? (novoInicio, novoFim) : (inicio, fim);
    }

    /// <summary>
    /// Pausas da boca dentro da fala (início e fim, segundos), com pelo menos <paramref name="minima"/> segundos e, de cada
    /// lado, ao menos <see cref="ParteMinima"/> (<see cref="ParteMinimaPausaLonga"/> na pausa longa) ou
    /// <paramref name="ladoMinimo"/>, quando dado.
    /// </summary>
    internal IReadOnlyList<(double Inicio, double Fim)> Pausas(double inicio, double fim, double minima, double? ladoMinimo = null)
    {
        var pausas = new List<(double, double)>();
        var limiar = Limiar(inicio, fim);
        if (limiar is null)
        {
            return pausas;
        }

        var precisa = (int)Math.Round(minima * Quadros);
        var comeco = -1;
        for (var q = Math.Max(0, Q(inicio)); q <= Math.Min(_db.Length - 1, Q(fim)); q++)
        {
            var fechada = _db[q] < limiar;
            if (fechada && comeco < 0)
            {
                comeco = q;
            }
            else if (!fechada && comeco >= 0)
            {
                // Pausa longa divide mesmo com um pedaço curto de um lado ("Você... quer vir conosco?").
                var lado = ladoMinimo ?? (q - comeco >= (int)(PausaLonga * Quadros) ? ParteMinimaPausaLonga : ParteMinima);
                if (q - comeco >= precisa && comeco >= Q(inicio + lado) && q <= Q(fim - lado))
                {
                    pausas.Add((comeco / (double)Quadros, q / (double)Quadros));
                }

                comeco = -1;
            }
        }

        return pausas;
    }

    private static int Q(double segundos) => (int)Math.Round(segundos * Quadros);

    private float? Limiar(double inicio, double fim)
    {
        var a = Math.Max(0, Q(inicio));
        var b = Math.Min(_db.Length, Q(fim));
        if (b - a < 10)
        {
            return null;
        }

        var trecho = _db[a..b];
        Array.Sort(trecho);
        return trecho[(int)(0.9 * (trecho.Length - 1))] - (float)Queda;
    }

    /// <summary>A boca abre em <paramref name="q"/>: ativos daqui em diante e fechada antes.</summary>
    private bool Sobe(int q, float limiar)
    {
        if (q - Inativos < 0 || q + Ativos > _db.Length)
        {
            return false;
        }

        for (var i = q; i < q + Ativos; i++)
        {
            if (_db[i] < limiar)
            {
                return false;
            }
        }

        for (var i = q - Inativos; i < q; i++)
        {
            if (_db[i] >= limiar)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A boca fecha em <paramref name="q"/>: ativos antes e fechada daqui em diante.</summary>
    private bool Desce(int q, float limiar)
    {
        if (q - Ativos < 0 || q + Inativos > _db.Length)
        {
            return false;
        }

        for (var i = q - Ativos; i < q; i++)
        {
            if (_db[i] < limiar)
            {
                return false;
            }
        }

        for (var i = q; i < q + Inativos; i++)
        {
            if (_db[i] >= limiar)
            {
                return false;
            }
        }

        return true;
    }
}
