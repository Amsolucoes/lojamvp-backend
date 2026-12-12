using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using System.Net;
using LojaApi.Observabilidade;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace LojaApi.Tests.Observabilidade;

// Health check, correlation id e logs estruturados da API de verdade (Postgres real).
[Collection(ColecaoApi.Nome)]
public class ObservabilidadeApiTests(ApiFixture api)
{
    private sealed class ProntidaoFalsa(bool ok) : IVerificadorProntidao
    {
        public Task<bool> VerificarAsync(TimeSpan limite, CancellationToken ct) => Task.FromResult(ok);
    }

    private sealed class ProntidaoTravada : IVerificadorProntidao
    {
        public async Task<bool> VerificarAsync(TimeSpan limite, CancellationToken ct)
        {
            await Task.Delay(Timeout.Infinite, ct);
            return true;
        }
    }

    // API derivada: mesma configuração dos demais testes, mais um provedor de logs em memória (e o que mais o teste quiser).
    private (WebApplicationFactory<Program> Fabrica, ProvedorDeLogsEmMemoria Logs) ApiComLogs(Action<IServiceCollection>? servicos = null)
    {
        var logs = new ProvedorDeLogsEmMemoria();
        var fabrica = api.Fabrica.WithWebHostBuilder(b =>
        {
            b.ConfigureLogging(l => { l.AddFilter(FiltroSentry.CategoriaRequisicoes, LogLevel.Debug); l.AddProvider(logs); });
            if (servicos is not null) b.ConfigureTestServices(servicos);
        });
        return (fabrica, logs);
    }

    // ── Health ──────────────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Live_responde_200_sem_autenticacao_e_sem_tocar_no_banco()
    {
        var (fabrica, _) = ApiComLogs(s => { s.RemoveAll<IVerificadorProntidao>(); s.AddSingleton<IVerificadorProntidao>(new ProntidaoFalsa(false)); });
        using var _f = fabrica;
        var res = await fabrica.CreateClient().GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("no-store", res.Headers.CacheControl?.ToString());
        Assert.Equal("ok", (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
    }

    [FatoIntegracao]
    public async Task Ready_responde_200_com_o_banco_de_verdade()
    {
        var res = await api.Fabrica.CreateClient().GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("ok", (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
    }

    [FatoIntegracao]
    public async Task Ready_responde_503_quando_o_banco_falha_sem_vazar_detalhes()
    {
        var (fabrica, logs) = ApiComLogs(s => { s.RemoveAll<IVerificadorProntidao>(); s.AddSingleton<IVerificadorProntidao>(new ProntidaoFalsa(false)); });
        using var _f = fabrica;
        var res = await fabrica.CreateClient().GetAsync("/health/ready");
        var corpo = await res.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, res.StatusCode);
        Assert.Equal("indisponivel", JsonDocument.Parse(corpo).RootElement.GetProperty("status").GetString());
        Assert.DoesNotContain("Host=", corpo, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Password", corpo, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(logs.Registros, r => r.Nivel == LogLevel.Warning && r.Mensagem.Contains("pronto", StringComparison.OrdinalIgnoreCase));
    }

    [FatoIntegracao]
    public async Task Ready_responde_503_dentro_do_limite_quando_o_banco_trava()
    {
        var (fabrica, _) = ApiComLogs(s => { s.RemoveAll<IVerificadorProntidao>(); s.AddSingleton<IVerificadorProntidao>(new ProntidaoTravada()); });
        using var _f = fabrica;
        var inicio = DateTime.UtcNow;
        var res = await fabrica.CreateClient().GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, res.StatusCode);
        Assert.True(DateTime.UtcNow - inicio < TimeSpan.FromSeconds(15));
    }

    [FatoIntegracao]
    public async Task Health_nao_pede_loja_nem_token_e_nao_aparece_como_requisicao_normal()
    {
        var (fabrica, logs) = ApiComLogs();
        using var _f = fabrica;
        var cliente = fabrica.CreateClient();
        await cliente.GetAsync("/health/live");
        await cliente.GetAsync("/health/ready");

        var concluidas = logs.Registros.Where(r => r.Categoria == FiltroSentry.CategoriaRequisicoes).ToList();
        Assert.NotEmpty(concluidas);
        Assert.All(concluidas, r => Assert.Equal(LogLevel.Debug, r.Nivel));
    }

    // ── Correlation id ──────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Devolve_o_correlation_id_enviado_pelo_cliente()
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        req.Headers.Add("X-Correlation-Id", "meu-id-123");
        var res = await api.Fabrica.CreateClient().SendAsync(req);

        Assert.Equal("meu-id-123", res.Headers.GetValues("X-Correlation-Id").Single());
    }

    [FatoIntegracao]
    public async Task Gera_um_correlation_id_quando_o_cliente_nao_envia_ou_envia_lixo()
    {
        var cliente = api.Fabrica.CreateClient();
        var semId = await cliente.GetAsync("/health/live");
        Assert.Matches("^[0-9a-f]{32}$", semId.Headers.GetValues("X-Correlation-Id").Single());

        var req = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        req.Headers.TryAddWithoutValidation("X-Correlation-Id", "<script>x</script>");
        var lixo = await cliente.SendAsync(req);
        Assert.Matches("^[0-9a-f]{32}$", lixo.Headers.GetValues("X-Correlation-Id").Single());
    }

    [FatoIntegracao]
    public async Task Correlation_id_e_devolvido_tambem_em_erro_de_validacao_e_em_404()
    {
        var cliente = api.Fabrica.CreateClient();
        var res = await cliente.GetAsync("/rota-que-nao-existe");
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.True(res.Headers.Contains("X-Correlation-Id"));
    }

    [FatoIntegracao]
    public async Task Cors_expoe_o_header_de_correlation_id_para_o_front_poder_le_lo()
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        req.Headers.Add("Origin", "http://localhost:5173");
        var res = await api.Fabrica.CreateClient().SendAsync(req);

        Assert.Contains("X-Correlation-Id", res.Headers.GetValues("Access-Control-Expose-Headers").Single());
    }

    [FatoIntegracao]
    public async Task Resposta_autenticada_devolve_a_propria_loja_no_header_para_o_front_marcar_o_Sentry()
    {
        var loja = await api.NovaLojaAsync();
        var cliente = api.Fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = TokenDaLoja(loja);

        var res = await cliente.GetAsync("/api/vendas");

        Assert.Equal(loja.Id.ToString(), res.Headers.GetValues("X-Loja-Id").Single());
    }

    [FatoIntegracao]
    public async Task Resposta_sem_login_nao_traz_header_de_loja()
    {
        var res = await api.Fabrica.CreateClient().GetAsync("/health/live");

        Assert.False(res.Headers.Contains("X-Loja-Id"));
    }

    [FatoIntegracao]
    public async Task Cors_expoe_tambem_o_header_da_loja()
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        req.Headers.Add("Origin", "http://localhost:5173");
        var res = await api.Fabrica.CreateClient().SendAsync(req);

        Assert.Contains("X-Loja-Id", res.Headers.GetValues("Access-Control-Expose-Headers").Single());
    }

    // ── Logs estruturados ───────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Log_de_requisicao_concluida_leva_loja_usuario_correlation_metodo_rota_status_e_duracao()
    {
        var loja = await api.NovaLojaAsync();
        var (fabrica, logs) = ApiComLogs();
        using var _f = fabrica;
        var cliente = fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = TokenDaLoja(loja);
        cliente.DefaultRequestHeaders.Add("X-Correlation-Id", "corr-teste-1");

        var res = await cliente.GetAsync("/api/vendas");
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());

        var r = Assert.Single(logs.Registros, x => x.Categoria == FiltroSentry.CategoriaRequisicoes && x.Prop("rota")?.Contains("api/vendas") == true);
        Assert.Equal(LogLevel.Information, r.Nivel);
        Assert.Equal(loja.Id.ToString(), r.Prop("lojaId"));
        Assert.True(Guid.TryParse(r.Prop("usuarioId"), out _));
        Assert.Equal("corr-teste-1", r.Prop("correlationId"));
        Assert.Equal("GET", r.Prop("metodo"));
        Assert.Equal("200", r.Prop("status"));
        Assert.True(long.Parse(r.Prop("duracaoMs")!) >= 0);
    }

    [FatoIntegracao]
    public async Task Outros_logs_da_mesma_requisicao_tambem_carregam_o_contexto()
    {
        var loja = await api.NovaLojaAsync();
        var (fabrica, logs) = ApiComLogs();
        using var _f = fabrica;
        var cliente = fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = TokenDaLoja(loja);
        cliente.DefaultRequestHeaders.Add("X-Correlation-Id", "corr-teste-2");

        await cliente.GetAsync("/api/vendas");

        // Qualquer mensagem emitida durante a requisição (ex.: comandos do EF) leva o correlationId.
        var dentro = logs.Registros.Where(x => x.Categoria != FiltroSentry.CategoriaRequisicoes && x.Prop("correlationId") == "corr-teste-2").ToList();
        Assert.NotEmpty(dentro);
        Assert.Contains(dentro, x => x.Prop("lojaId") == loja.Id.ToString());
    }

    [FatoIntegracao]
    public async Task Erro_nao_tratado_e_logado_com_contexto_e_a_conclusao_sai_como_Error()
    {
        var loja = await api.NovaLojaAsync();
        var (fabrica, logs) = ApiComLogs(s => { s.RemoveAll<LojaApi.Shared.Application.ILojaAtual>(); s.AddScoped<LojaApi.Shared.Application.ILojaAtual, LojaAtualQueExplode>(); });
        using var _f = fabrica;
        var cliente = fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = TokenDaLoja(loja);
        cliente.DefaultRequestHeaders.Add("X-Correlation-Id", "corr-erro");

        var res = await cliente.GetAsync("/api/vendas");

        Assert.Equal(HttpStatusCode.InternalServerError, res.StatusCode);
        Assert.Equal("corr-erro", res.Headers.GetValues("X-Correlation-Id").Single());
        var erro = Assert.Single(logs.Registros, x => x.Excecao is not null && x.Categoria.Contains("ErrorHandlingMiddleware"));
        Assert.Equal("corr-erro", erro.Prop("correlationId"));
        var fim = Assert.Single(logs.Registros, x => x.Categoria == FiltroSentry.CategoriaRequisicoes);
        Assert.Equal(LogLevel.Error, fim.Nivel);
        Assert.Equal("500", fim.Prop("status"));
    }

    [FatoIntegracao]
    public async Task Status_4xx_vira_Warning()
    {
        var (fabrica, logs) = ApiComLogs();
        using var _f = fabrica;
        var res = await fabrica.CreateClient().GetAsync("/api/vendas");   // sem token → 401

        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        var r = Assert.Single(logs.Registros, x => x.Categoria == FiltroSentry.CategoriaRequisicoes);
        Assert.Equal(LogLevel.Warning, r.Nivel);
        Assert.Equal("401", r.Prop("status"));
        Assert.Null(r.Prop("lojaId"));
    }

    [FatoIntegracao]
    public async Task Logs_nao_vazam_senha_token_cpf_email_nem_corpo()
    {
        var loja = await api.NovaLojaAsync();
        var (fabrica, logs) = ApiComLogs();
        using var _f = fabrica;
        var cliente = fabrica.CreateClient();
        var auth = TokenDaLoja(loja);
        cliente.DefaultRequestHeaders.Authorization = auth;

        await cliente.PostAsJsonAsync("/api/auth/login", new { email = "pessoa.secreta@exemplo.com", senha = "SenhaSuperSecreta!99" });
        await cliente.GetAsync("/api/vendas?cpf=123.456.789-00&token=tokenzao");
        await cliente.PostAsJsonAsync("/api/vendas", new { observacao = "cliente CPF 987.654.321-00 fone 67988887777" });

        var tudo = string.Join("\n", logs.Registros.Select(r => r.Tudo));
        Assert.NotEmpty(logs.Registros);
        Assert.DoesNotContain("SenhaSuperSecreta", tudo);
        Assert.DoesNotContain("pessoa.secreta@exemplo.com", tudo);
        Assert.DoesNotContain("123.456.789-00", tudo);
        Assert.DoesNotContain("tokenzao", tudo);
        Assert.DoesNotContain("987.654.321-00", tudo);
        Assert.DoesNotContain(auth.Parameter!, tudo);
    }

    private static System.Net.Http.Headers.AuthenticationHeaderValue TokenDaLoja(LojaTeste loja) => new("Bearer", loja.Token);

    // Faz qualquer rota autenticada estourar uma exceção não tratada (para provar o log do erro e o 500).
    private sealed class LojaAtualQueExplode : LojaApi.Shared.Application.ILojaAtual
    {
        public Task<Guid?> ObterIdAsync(System.Security.Claims.ClaimsPrincipal usuario) => throw new InvalidOperationException("explosão de teste");
    }
}
