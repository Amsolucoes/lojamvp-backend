using System.Diagnostics;
using Microsoft.AspNetCore.Routing;

namespace LojaApi.Observabilidade;

// Primeiro middleware do pipeline: define o correlationId, abre o escopo de log da requisição e,
// no fim, escreve UMA linha de "requisição concluída". Não lê nem grava corpo, headers de autenticação ou query string.
public sealed class RequisicaoLogMiddleware(RequestDelegate next, ILoggerFactory fabrica)
{
    public const string CabecalhoLoja = "X-Loja-Id";

    private readonly ILogger _logger = fabrica.CreateLogger(FiltroSentry.CategoriaRequisicoes);

    public async Task InvokeAsync(HttpContext context)
    {
        var contexto = context.RequestServices.GetRequiredService<ContextoRequisicao>();
        contexto.CorrelationId = CorrelationId.Resolver(context.Request.Headers[CorrelationId.Cabecalho].FirstOrDefault());
        context.Response.Headers[CorrelationId.Cabecalho] = contexto.CorrelationId;

        // Devolve a loja do próprio usuário (descoberta durante a requisição) para o front marcar os erros dele no Sentry.
        context.Response.OnStarting(() =>
        {
            if (contexto.LojaId is { } loja) context.Response.Headers[CabecalhoLoja] = loja.ToString();
            return Task.CompletedTask;
        });

        using var _ = _logger.BeginScope(new EscopoDeLog(context, contexto));
        var relogio = Stopwatch.StartNew();
        var estourou = false;
        try
        {
            await next(context);
        }
        catch
        {
            estourou = true;
            throw;
        }
        finally
        {
            relogio.Stop();
            var status = estourou ? StatusCodes.Status500InternalServerError : context.Response.StatusCode;
            var nivel = NivelDeLog.PorStatus(status, NivelDeLog.EhRotaDeSaude(context.Request.Path));
            // A rota é o padrão ("api/vendas/{id:guid}"), nunca o caminho cru: ids e dados de cliente não entram no log.
            var rota = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "(sem rota)";
            _logger.Log(nivel, "HTTP {metodo} {rota} respondeu {status} em {duracaoMs}ms",
                context.Request.Method, rota, status, relogio.ElapsedMilliseconds);
        }
    }
}
