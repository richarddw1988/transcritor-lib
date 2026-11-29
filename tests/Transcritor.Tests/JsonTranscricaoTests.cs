using Transcritor.Core;
using Transcritor.Core.Modelos;

namespace Transcritor.Tests;

public sealed class JsonTranscricaoTests
{
    private static ResultadoTranscricao R(int? faixa) =>
        new(new InfoArquivo("h", 600, "en", faixa), [new Frase(1, 2, "Hi.", "Oi.", [new Palavra("Hi.", 1, 2)])]);

    [Fact]
    public void Grava_a_versao_do_formato_no_comeco_e_a_faixa_no_arquivo()
    {
        var json = JsonTranscricao.Serializar(R(faixa: 1));

        // A versão vem antes de "arquivo", para o app que lê o JSON decidir como ler antes do resto.
        Assert.StartsWith("{\n  \"versao\": 2,", json.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("\"faixa\": 1", json, StringComparison.Ordinal);

        var lido = JsonTranscricao.Desserializar(json);
        Assert.Equal(JsonTranscricao.VersaoFormato, lido.Versao);
        Assert.Equal(1, lido.Arquivo.Faixa);
    }

    [Fact]
    public void Json_antigo_sem_versao_nem_faixa_le_com_os_dois_nulos()
    {
        const string antigo = """
            { "arquivo": { "hash": "h", "duracao": 600, "idioma": "en" },
              "frases": [ { "inicio": 1, "fim": 2, "texto": "Hi.", "palavras": [ { "texto": "Hi.", "inicio": 1, "fim": 2 } ] } ] }
            """;

        var lido = JsonTranscricao.Desserializar(antigo);

        Assert.Null(lido.Versao);
        Assert.Null(lido.Arquivo.Faixa);
    }

    [Fact]
    public void Faixa_nula_nao_vai_para_o_json()
    {
        var json = JsonTranscricao.Serializar(R(faixa: null));

        Assert.DoesNotContain("faixa", json, StringComparison.Ordinal);
    }
}
