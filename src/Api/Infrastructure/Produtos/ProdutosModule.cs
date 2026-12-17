using LojaApi.Application.Produtos;

namespace LojaApi.Infrastructure.Produtos;

public static class ProdutosModule
{
    public static IServiceCollection AddProdutosModule(this IServiceCollection services)
    {
        services.AddScoped<IProdutosRepository, ProdutosRepository>();
        // Fotos no Cloudflare R2 (variáveis R2_*); sem elas, fica "desligado" (veja ArmazenamentoDeFotos.cs)
        services.AddSingleton<IArmazenamentoDeFotos>(_ =>
            ArmazenamentoDeFotosConfig.Ler(Environment.GetEnvironmentVariable) is { } config
                ? new ArmazenamentoDeFotosR2(config)
                : new ArmazenamentoDeFotosDesligado());
        services.AddScoped<IFotosDeProdutos, FotosDeProdutosService>();   // usado também por Plataforma e NfImportacao ao remover produtos
        services.AddHandlersDoModulo("Produtos");   // todos os handlers de Application/Handlers/Produtos
        return services;
    }
}
