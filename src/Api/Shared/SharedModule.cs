using LojaApi.Shared.Application;

namespace LojaApi.Shared;

// Serviços usados por todos os módulos
public static class SharedModule
{
    public static IServiceCollection AddSharedKernel(this IServiceCollection services)
    {
        services.AddScoped<LojaAtualService>();
        // Decorator: ao descobrir a loja, anota nos logs e no Sentry (veja Observabilidade/)
        services.AddScoped<ILojaAtual>(sp => new LojaApi.Observabilidade.LojaAtualObservada(
            sp.GetRequiredService<LojaAtualService>(), sp.GetRequiredService<LojaApi.Observabilidade.ContextoRequisicao>()));
        return services;
    }
}
