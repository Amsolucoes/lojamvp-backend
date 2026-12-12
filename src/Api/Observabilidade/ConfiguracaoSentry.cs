using System.Globalization;
using Sentry.AspNetCore;
using Sentry.Extensibility;

namespace LojaApi.Observabilidade;

// Lê as variáveis de ambiente do Sentry. Sem SENTRY_DSN, Dsn() devolve null e o Program nem inicia o SDK.
public static class ConfiguracaoSentry
{
    public const double TaxaPadrao = 0.05;

    public static string? Dsn(IConfiguration config) =>
        string.IsNullOrWhiteSpace(config["SENTRY_DSN"]) ? null : config["SENTRY_DSN"]!.Trim();

    public static double TaxaTraces(IConfiguration config) =>
        double.TryParse(config["SENTRY_TRACES_SAMPLE_RATE"], NumberStyles.Float, CultureInfo.InvariantCulture, out var t) && t is >= 0 and <= 1
            ? t : TaxaPadrao;

    public static string Ambiente(IConfiguration config, string ambienteAspNet)
    {
        if (!string.IsNullOrWhiteSpace(config["SENTRY_ENVIRONMENT"])) return config["SENTRY_ENVIRONMENT"]!.Trim();
        if (!string.IsNullOrWhiteSpace(config["RAILWAY_ENVIRONMENT_NAME"])) return config["RAILWAY_ENVIRONMENT_NAME"]!.Trim().ToLowerInvariant();
        return ambienteAspNet.ToLowerInvariant();
    }

    public static string? Release(IConfiguration config)
    {
        var valor = config["SENTRY_RELEASE"];
        if (string.IsNullOrWhiteSpace(valor)) valor = config["RAILWAY_GIT_COMMIT_SHA"];
        return string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
    }

    public static void Aplicar(SentryAspNetCoreOptions o, IConfiguration config, string ambienteAspNet)
    {
        var taxa = TaxaTraces(config);
        o.Dsn = Dsn(config);
        o.Environment = Ambiente(config, ambienteAspNet);
        o.Release = Release(config);
        o.SendDefaultPii = false;
        o.MaxRequestBodySize = RequestSize.None;
        o.TracesSampleRate = taxa;
        o.TracesSampler = ctx => FiltroSentry.TaxaDeAmostragem(ctx.TransactionContext.Name, taxa);
        o.MinimumBreadcrumbLevel = LogLevel.Warning;   // migalhas de log só de aviso para cima (menos chance de carregar dado de cliente)
        o.MinimumEventLevel = LogLevel.Error;
        o.SetBeforeSend(FiltroSentry.Processar);
        o.SetBeforeSendTransaction(FiltroSentry.ProcessarTransacao);
        o.SetBeforeBreadcrumb(FiltroSentry.ProcessarBreadcrumb);
    }
}
