using LojaApi.Data;
using Microsoft.EntityFrameworkCore;

namespace LojaApi.Observabilidade;

public interface IVerificadorProntidao
{
    Task<bool> VerificarAsync(TimeSpan limite, CancellationToken ct);
}

// "Estou pronto para receber tráfego?" = consigo fazer uma consulta trivial no Postgres dentro do limite.
public sealed class VerificadorProntidaoPostgres(AppDbContext db) : IVerificadorProntidao
{
    public async Task<bool> VerificarAsync(TimeSpan limite, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(limite);
        try
        {
            await db.Database.SqlQueryRaw<int>("SELECT 1 AS \"Value\"").ToListAsync(cts.Token);
            return true;
        }
        catch
        {
            return false;
        }
    }
}

public static class EndpointsDeSaude
{
    private const int LimitePadraoSegundos = 3;

    // /health/live: o processo está de pé (não toca no banco). /health/ready: o banco responde (200) ou não (503).
    // Anônimos, sem loja/tenant, sem detalhes na resposta.
    public static IEndpointRouteBuilder MapSaude(this IEndpointRouteBuilder rotas)
    {
        rotas.MapGet("/health/live", (HttpContext http) => Resposta(http, StatusCodes.Status200OK, "ok"))
            .AllowAnonymous().ExcludeFromDescription();

        rotas.MapGet("/health/ready", async (HttpContext http, IVerificadorProntidao verificador, IConfiguration config, ILoggerFactory fabrica) =>
        {
            var limite = Limite(config["HEALTH_READY_TIMEOUT_SEGUNDOS"]);
            var ok = false;
            try
            {
                ok = await verificador.VerificarAsync(limite, http.RequestAborted).WaitAsync(limite + TimeSpan.FromSeconds(1), http.RequestAborted);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !http.RequestAborted.IsCancellationRequested)
            {
                // sem a mensagem da exceção: ela pode trazer o endereço do banco
                fabrica.CreateLogger("LojaApi.Saude").LogWarning("Prontidão: falha ao consultar o banco ({Tipo})", ex.GetType().Name);
            }

            if (!ok) fabrica.CreateLogger("LojaApi.Saude").LogWarning("Prontidão: banco de dados não está pronto");
            return Resposta(http, ok ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable, ok ? "ok" : "indisponivel");
        }).AllowAnonymous().ExcludeFromDescription();

        return rotas;
    }

    public static TimeSpan Limite(string? configurado) =>
        int.TryParse(configurado, out var s) && s is >= 1 and <= 30 ? TimeSpan.FromSeconds(s) : TimeSpan.FromSeconds(LimitePadraoSegundos);

    private static IResult Resposta(HttpContext http, int status, string texto)
    {
        http.Response.Headers.CacheControl = "no-store";
        return Results.Json(new { status = texto }, statusCode: status);
    }
}
