using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Transcritor.Arquivo;
using Transcritor.Arquivo.Separacao;
using Transcritor.Core.Contratos;
using Transcritor.Core.Processos;

namespace Transcritor.Dublagem;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registra <see cref="IDublador"/> (com a avaliação automática, <see cref="OpcoesAvaliacaoDublagem"/>), o cliente do
    /// serviço de voz (contêiner <c>dublador</c>) e o do medidor da avaliação (contêiner <c>avaliador</c>), ligados sob demanda.
    /// Precisa de AddTranscritorArquivo (ffmpeg e separador) e, para traduzir e encurtar, de AddTranscritorTraducao.
    /// </summary>
    public static IServiceCollection AddTranscritorDublagem(this IServiceCollection services, Action<OpcoesDublagem>? configurar = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var builder = services.AddOptions<OpcoesDublagem>();
        if (configurar is not null)
        {
            builder.Configure(configurar);
        }

        services.AddHttpClient<ClienteDublador>((sp, http) =>
        {
            var o = sp.GetRequiredService<IOptions<OpcoesDublagem>>().Value;
            http.BaseAddress = o.DubladorUrl.AbsoluteUri.EndsWith('/') ? o.DubladorUrl : new Uri(o.DubladorUrl.AbsoluteUri + "/");
            http.Timeout = o.Timeout;
        }).AddHttpMessageHandler(sp => new ConteinerSobDemanda(
            sp.GetRequiredService<GerenciadorConteineres>(), sp.GetRequiredService<IOptions<OpcoesDublagem>>().Value.ConteinerDublador, "health"));
        services.TryAddTransient<IVozDublagem>(sp => sp.GetRequiredService<ClienteDublador>());
        services.TryAddTransient<IImpressaoVoz>(sp => sp.GetRequiredService<ClienteDublador>());
        services.TryAddTransient<IConversorTimbre>(sp => sp.GetRequiredService<ClienteDublador>());
        services.TryAddTransient<IEstimadorAcustica>(sp => sp.GetRequiredService<ClienteDublador>());
        services.AddTransient<IServicoVerificavel>(sp => sp.GetRequiredService<ClienteDublador>());
        services.AddHttpClient<ClienteAvaliador>((sp, http) =>
        {
            var o = sp.GetRequiredService<IOptions<OpcoesDublagem>>().Value.Avaliacao;
            http.BaseAddress = o.AvaliadorUrl.AbsoluteUri.EndsWith('/') ? o.AvaliadorUrl : new Uri(o.AvaliadorUrl.AbsoluteUri + "/");
            http.Timeout = o.Timeout;
        }).AddHttpMessageHandler(sp => new ConteinerSobDemanda(
            sp.GetRequiredService<GerenciadorConteineres>(),
            sp.GetRequiredService<IOptions<OpcoesDublagem>>().Value.Avaliacao.ConteinerAvaliador, "health"));
        services.TryAddTransient<IMedidorVoz>(sp => sp.GetRequiredService<ClienteAvaliador>());
        services.TryAddTransient<FfmpegDublagem>();
        services.TryAddTransient<IAvaliacaoDublagem>(sp => new AvaliacaoDublagem(
            sp.GetRequiredService<IMedidorVoz>(),
            sp.GetRequiredService<Arquivo.Midia.IConversorMidia>(),
            sp.GetRequiredService<FfmpegDublagem>(),
            sp.GetRequiredService<IOptions<OpcoesDublagem>>(),
            sp.GetService<ISeparadorVoz>(),
            sp.GetService<IImpressaoVoz>(),
            sp.GetService<IMotorTranscricao>(),
            sp.GetService<IAdaptadorDublagem>(),
            sp.GetService<IAvaliadorEmocao>()));

        // A dublagem passa sempre pela avaliação (DubladorAvaliado): só a liberada fica no nome pedido.
        services.TryAddTransient<IDublador>(sp => new DubladorAvaliado(new Dublador(
            sp.GetRequiredService<IVozDublagem>(),
            sp.GetRequiredService<Arquivo.Midia.IConversorMidia>(),
            sp.GetRequiredService<FfmpegDublagem>(),
            sp.GetRequiredService<IOptions<OpcoesDublagem>>(),
            sp.GetRequiredService<IOptions<OpcoesArquivo>>(),
            sp.GetService<ITradutor>(),
            sp.GetService<IAdaptadorDublagem>(),
            sp.GetService<ISeparadorFundo>(),
            sp.GetService<IImpressaoVoz>(),
            sp.GetService<IConversorTimbre>(),
            sp.GetService<IEstimadorAcustica>(),
            intencao: sp.GetService<IAnalisadorIntencao>(),
            transcricao: sp.GetService<IMotorTranscricao>()),
            sp.GetRequiredService<IOptions<OpcoesDublagem>>(),
            sp.GetService<IAvaliacaoDublagem>()));
        return services;
    }
}
