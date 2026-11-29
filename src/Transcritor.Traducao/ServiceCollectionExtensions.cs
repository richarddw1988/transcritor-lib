using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Transcritor.Core.Contratos;
using Transcritor.Core.Processos;
using Transcritor.Traducao.Cache;
using Transcritor.Traducao.Dicionario;
using Transcritor.Traducao.Ollama;

namespace Transcritor.Traducao;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registra <see cref="ITradutor"/>, <see cref="IAnalisadorSentido"/>, <see cref="ICorretorTranscricao"/>, o adaptador e a
    /// conferência do sentido da dublagem (<see cref="IAdaptadorDublagem"/>, <see cref="IConferenciaSentido"/>), todos pelo
    /// Ollama, e o cache de palavras em disco.
    /// </summary>
    public static IServiceCollection AddTranscritorTraducao(this IServiceCollection services, Action<OpcoesTraducao>? configurar = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var builder = services.AddOptions<OpcoesTraducao>();
        if (configurar is not null)
        {
            builder.Configure(configurar);
        }

        services.AddHttpClient<ClienteOllama>((sp, http) =>
        {
            var o = sp.GetRequiredService<IOptions<OpcoesTraducao>>().Value;
            http.BaseAddress = o.OllamaUrl.AbsoluteUri.EndsWith('/') ? o.OllamaUrl : new Uri(o.OllamaUrl.AbsoluteUri + "/");
            http.Timeout = o.Timeout;
        }).AddHttpMessageHandler(sp => new ConteinerSobDemanda(
            sp.GetRequiredService<GerenciadorConteineres>(), sp.GetRequiredService<IOptions<OpcoesTraducao>>().Value.ConteinerOllama, "api/version"));
        services.TryAddSingleton<IExecutorProcesso, ExecutorProcesso>();
        services.AddOptions<OpcoesConteineres>();
        services.TryAddSingleton(sp => new GerenciadorConteineres(
            sp.GetRequiredService<IExecutorProcesso>(), sp.GetRequiredService<IOptions<OpcoesConteineres>>().Value));
        services.TryAddSingleton<ICachePalavras, CachePalavrasEmDisco>();
        services.TryAddSingleton<FonteDicionario>();
        services.TryAddTransient<TradutorOllama>();
        services.TryAddTransient<ITradutor>(sp => sp.GetRequiredService<TradutorOllama>());
        services.AddTransient<IServicoVerificavel>(sp => sp.GetRequiredService<TradutorOllama>());

        services.TryAddTransient<Analise.AnalisadorOllama>();
        services.TryAddTransient<IAnalisadorSentido>(sp => sp.GetRequiredService<Analise.AnalisadorOllama>());
        services.AddTransient<IServicoVerificavel>(sp => sp.GetRequiredService<Analise.AnalisadorOllama>());

        services.TryAddTransient<AdaptadorDublagemOllama>();
        services.TryAddTransient<IAdaptadorDublagem>(sp => sp.GetRequiredService<AdaptadorDublagemOllama>());
        services.TryAddTransient<ConferenciaSentidoOllama>();
        services.TryAddTransient<IConferenciaSentido>(sp => sp.GetRequiredService<ConferenciaSentidoOllama>());

        services.TryAddSingleton<Correcoes.EscolhedorHomofonosBert>();
        services.TryAddSingleton<Correcoes.IEscolhedorHomofonos>(sp => sp.GetRequiredService<Correcoes.EscolhedorHomofonosBert>());
        services.TryAddTransient<Correcoes.CorretorOllama>();
        services.TryAddTransient<ICorretorTranscricao>(sp => sp.GetRequiredService<Correcoes.CorretorOllama>());
        services.AddTransient<IServicoVerificavel>(sp => sp.GetRequiredService<Correcoes.CorretorOllama>());
        return services;
    }
}
