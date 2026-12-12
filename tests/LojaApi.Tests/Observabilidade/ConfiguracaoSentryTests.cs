using LojaApi.Observabilidade;
using Microsoft.Extensions.Configuration;
using Sentry.AspNetCore;

namespace LojaApi.Tests.Observabilidade;

public class ConfiguracaoSentryTests
{
    private static IConfiguration Config(params (string, string?)[] valores) =>
        new ConfigurationBuilder().AddInMemoryCollection(valores.Select(v => new KeyValuePair<string, string?>(v.Item1, v.Item2))).Build();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Sem_DSN_o_Sentry_fica_desligado(string? dsn) =>
        Assert.Null(ConfiguracaoSentry.Dsn(Config(("SENTRY_DSN", dsn))));

    [Fact]
    public void Com_DSN_liga() =>
        Assert.Equal("https://k@o0.ingest.sentry.io/1", ConfiguracaoSentry.Dsn(Config(("SENTRY_DSN", " https://k@o0.ingest.sentry.io/1 "))));

    [Theory]
    [InlineData(null, 0.05)]
    [InlineData("", 0.05)]
    [InlineData("abc", 0.05)]
    [InlineData("0.2", 0.2)]
    [InlineData("0", 0.0)]
    [InlineData("1", 1.0)]
    [InlineData("-1", 0.05)]
    [InlineData("1.5", 0.05)]
    public void Taxa_de_amostragem_padrao_baixa_e_configuravel(string? valor, double esperado) =>
        Assert.Equal(esperado, ConfiguracaoSentry.TaxaTraces(Config(("SENTRY_TRACES_SAMPLE_RATE", valor))));

    [Theory]
    [InlineData(null, null, "Production", "production")]
    [InlineData(null, null, "Development", "development")]
    [InlineData(null, "production", "Production", "production")]
    [InlineData(null, "staging", "Production", "staging")]
    [InlineData("preview", "production", "Production", "preview")]
    public void Ambiente(string? sentryEnv, string? railwayEnv, string aspnet, string esperado) =>
        Assert.Equal(esperado, ConfiguracaoSentry.Ambiente(Config(("SENTRY_ENVIRONMENT", sentryEnv), ("RAILWAY_ENVIRONMENT_NAME", railwayEnv)), aspnet));

    [Fact]
    public void Release_vem_do_commit_do_Railway()
    {
        Assert.Equal("abc123", ConfiguracaoSentry.Release(Config(("RAILWAY_GIT_COMMIT_SHA", "abc123"))));
        Assert.Equal("v9", ConfiguracaoSentry.Release(Config(("SENTRY_RELEASE", "v9"), ("RAILWAY_GIT_COMMIT_SHA", "abc123"))));
        Assert.Null(ConfiguracaoSentry.Release(Config()));
    }

    [Fact]
    public void Aplica_as_opcoes_de_privacidade_e_filtros()
    {
        var o = new SentryAspNetCoreOptions();
        ConfiguracaoSentry.Aplicar(o, Config(("SENTRY_DSN", "https://k@o0.ingest.sentry.io/1"), ("RAILWAY_GIT_COMMIT_SHA", "sha1")), "Production");

        Assert.Equal("https://k@o0.ingest.sentry.io/1", o.Dsn);
        Assert.Equal("production", o.Environment);
        Assert.Equal("sha1", o.Release);
        Assert.False(o.SendDefaultPii);
        Assert.Equal(0.05, o.TracesSampleRate);
        Assert.NotNull(o.TracesSampler);
        Assert.Equal(Sentry.Extensibility.RequestSize.None, o.MaxRequestBodySize);
    }
}
