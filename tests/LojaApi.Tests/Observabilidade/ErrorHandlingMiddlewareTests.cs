using LojaApi.src.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace LojaApi.Tests.Observabilidade;

public class ErrorHandlingMiddlewareTests
{
    private static DefaultHttpContext Contexto(CancellationToken abortada = default) =>
        new() { RequestAborted = abortada, Response = { Body = new MemoryStream() } };

    [Fact]
    public async Task Excecao_comum_vira_500_generico_e_e_logada_como_Error()
    {
        var logger = Substitute.For<ILogger<ErrorHandlingMiddleware>>();
        var ctx = Contexto();

        await new ErrorHandlingMiddleware(_ => throw new InvalidOperationException("detalhe interno"), logger).InvokeAsync(ctx);

        Assert.Equal(500, ctx.Response.StatusCode);
        ctx.Response.Body.Position = 0;
        var corpo = await new StreamReader(ctx.Response.Body).ReadToEndAsync();
        Assert.DoesNotContain("detalhe interno", corpo);
        logger.Received(1).Log(LogLevel.Error, Arg.Any<EventId>(), Arg.Any<object>(), Arg.Any<InvalidOperationException>(), Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task Cliente_que_desistiu_nao_e_erro_nem_vira_500()
    {
        var logger = Substitute.For<ILogger<ErrorHandlingMiddleware>>();
        using var cts = new CancellationTokenSource();
        var ctx = Contexto(cts.Token);
        await cts.CancelAsync();

        await new ErrorHandlingMiddleware(_ => throw new OperationCanceledException(cts.Token), logger).InvokeAsync(ctx);

        Assert.Equal(499, ctx.Response.StatusCode);
        Assert.Equal(0, ctx.Response.Body.Length);
        logger.DidNotReceive().Log(LogLevel.Error, Arg.Any<EventId>(), Arg.Any<object>(), Arg.Any<Exception?>(), Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task Cancelamento_sem_o_cliente_ter_desistido_continua_sendo_erro()
    {
        var logger = Substitute.For<ILogger<ErrorHandlingMiddleware>>();
        var ctx = Contexto();

        await new ErrorHandlingMiddleware(_ => throw new OperationCanceledException(), logger).InvokeAsync(ctx);

        Assert.Equal(500, ctx.Response.StatusCode);
    }
}
