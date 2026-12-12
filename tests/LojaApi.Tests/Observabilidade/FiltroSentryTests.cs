using LojaApi.Observabilidade;
using Microsoft.AspNetCore.Http;
using Sentry;
using Sentry.Protocol;

namespace LojaApi.Tests.Observabilidade;

public class FiltroSentryTests
{
    private static SentryEvent Evento(Exception? ex = null) => new(ex);

    [Fact]
    public void Descarta_cancelamento_de_requisicao()
    {
        Assert.Null(FiltroSentry.Processar(Evento(new OperationCanceledException()), new SentryHint()));
        Assert.Null(FiltroSentry.Processar(Evento(new TaskCanceledException()), new SentryHint()));
    }

    [Fact]
    public void Descarta_cancelamento_embrulhado_em_outra_excecao()
    {
        var ex = new InvalidOperationException("x", new OperationCanceledException());
        Assert.Null(FiltroSentry.Processar(Evento(ex), new SentryHint()));
    }

    [Fact]
    public void Descarta_requisicao_malformada_que_vira_400() =>
        Assert.Null(FiltroSentry.Processar(Evento(new BadHttpRequestException("ruim")), new SentryHint()));

    [Fact]
    public void Descarta_o_log_de_requisicao_concluida_para_nao_duplicar_o_erro()
    {
        var evt = Evento();
        evt.Logger = FiltroSentry.CategoriaRequisicoes;
        Assert.Null(FiltroSentry.Processar(evt, new SentryHint()));
    }

    [Fact]
    public void Mantem_erro_de_verdade()
    {
        var evt = Evento(new InvalidOperationException("falha real"));
        Assert.Same(evt, FiltroSentry.Processar(evt, new SentryHint()));
    }

    [Fact]
    public void Remove_headers_sensiveis_e_cookies_e_corpo_e_query()
    {
        var evt = Evento(new Exception("x"));
        evt.Request.Headers["Authorization"] = "Bearer abc.def.ghi";
        evt.Request.Headers["authorization"] = "Bearer outro";
        evt.Request.Headers["Cookie"] = "sessao=1";
        evt.Request.Headers["Set-Cookie"] = "sessao=1";
        evt.Request.Headers["X-Api-Key"] = "segredo";
        evt.Request.Headers["User-Agent"] = "teste";
        evt.Request.Cookies = "sessao=1";
        evt.Request.Data = "{\"senha\":\"123\"}";
        evt.Request.QueryString = "cpf=12345678900&token=abc";

        var r = FiltroSentry.Processar(evt, new SentryHint())!;

        Assert.DoesNotContain(r.Request.Headers.Keys, k => k.Equals("authorization", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(r.Request.Headers.Keys, k => k.Contains("cookie", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(r.Request.Headers.Keys, k => k.Equals("X-Api-Key", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("teste", r.Request.Headers["User-Agent"]);
        Assert.Null(r.Request.Cookies);
        Assert.Null(r.Request.Data);
        Assert.True(string.IsNullOrEmpty(r.Request.QueryString));
    }

    [Fact]
    public void Usuario_fica_so_com_id_sem_nome_email_ou_ip()
    {
        var evt = Evento(new Exception("x"));
        evt.User = new SentryUser { Id = "u-1", Email = "a@b.com", Username = "Maria", IpAddress = "1.2.3.4" };

        var r = FiltroSentry.Processar(evt, new SentryHint())!;

        Assert.Equal("u-1", r.User.Id);
        Assert.Null(r.User.Email);
        Assert.Null(r.User.Username);
        Assert.Null(r.User.IpAddress);
    }

    [Fact]
    public void Mascara_campos_sensiveis_em_extras_e_texto_de_excecao_nao_vaza_headers()
    {
        var evt = Evento(new Exception("x"));
        evt.SetExtra("senha", "123");
        evt.SetExtra("Token", "abc");
        evt.SetExtra("cpfCliente", "12345678900");
        evt.SetExtra("emailCliente", "a@b.com");
        evt.SetExtra("quantidade", 3);

        var r = FiltroSentry.Processar(evt, new SentryHint())!;

        Assert.Equal(FiltroSentry.Mascara, r.Extra["senha"]);
        Assert.Equal(FiltroSentry.Mascara, r.Extra["Token"]);
        Assert.Equal(FiltroSentry.Mascara, r.Extra["cpfCliente"]);
        Assert.Equal(FiltroSentry.Mascara, r.Extra["emailCliente"]);
        Assert.Equal(3, r.Extra["quantidade"]);
    }

    [Fact]
    public void Mascara_emails_e_cpf_que_aparecam_em_mensagens()
    {
        var evt = Evento(new Exception("x"));
        evt.Message = new SentryMessage { Message = "Erro ao enviar para dono@loja.com.br (CPF 123.456.789-00)", Formatted = "Erro ao enviar para dono@loja.com.br (CPF 12345678900)" };
        evt.SentryExceptions = [new SentryException { Value = "falha com maria.silva+x@gmail.com" }];

        var r = FiltroSentry.Processar(evt, new SentryHint())!;

        Assert.DoesNotContain("dono@loja.com.br", r.Message!.Message);
        Assert.DoesNotContain("123.456.789-00", r.Message.Message);
        Assert.DoesNotContain("dono@loja.com.br", r.Message.Formatted);
        Assert.DoesNotContain("12345678900", r.Message.Formatted);
        Assert.DoesNotContain("maria.silva", r.SentryExceptions!.Single().Value);
        Assert.Contains("Erro ao enviar para", r.Message.Message);
    }

    [Fact]
    public void Nao_quebra_com_evento_sem_request_user_ou_extras() =>
        Assert.NotNull(FiltroSentry.Processar(new SentryEvent(), new SentryHint()));

    [Theory]
    [InlineData("GET /health/live", 0.0)]
    [InlineData("GET /health/ready", 0.0)]
    [InlineData("GET api/vendas", 0.05)]
    [InlineData("POST api/auth/login", 0.05)]
    public void Amostragem_de_performance_ignora_health_check(string nome, double esperado) =>
        Assert.Equal(esperado, FiltroSentry.TaxaDeAmostragem(nome, 0.05));

    [Fact]
    public void Mascara_email_e_cpf_no_valor_de_extras_mesmo_com_chave_neutra()
    {
        var evt = Evento(new Exception("x"));
        evt.SetExtra("detalhe", "cliente maria@x.com cpf 123.456.789-00");
        var r = FiltroSentry.Processar(evt, new SentryHint())!;
        Assert.Equal($"cliente {FiltroSentry.Mascara} cpf {FiltroSentry.Mascara}", r.Extra["detalhe"]);
    }

    [Fact]
    public void Breadcrumb_tem_a_mensagem_limpa_e_a_url_sem_query()
    {
        var b = new Breadcrumb("falha para dono@loja.com", "http", new Dictionary<string, string> { ["url"] = "https://api.x/y?cpf=1", ["method"] = "GET" }, "http", BreadcrumbLevel.Warning);
        var r = FiltroSentry.ProcessarBreadcrumb(b, new SentryHint())!;
        Assert.DoesNotContain("dono@", r.Message);
        Assert.Equal("https://api.x/y", r.Data!["url"]);
        Assert.Equal("GET", r.Data["method"]);
    }

    [Fact]
    public void Transacao_perde_query_headers_corpo_e_usuario_completo()
    {
        var t = new SentryTransaction("GET api/x", "http.server");
        t.Request.QueryString = "cpf=1";
        t.Request.Headers["Authorization"] = "Bearer x";
        t.Request.Data = "corpo";
        t.User = new SentryUser { Id = "u1", Email = "a@b.com" };
        var r = FiltroSentry.ProcessarTransacao(t, new SentryHint())!;

        Assert.True(string.IsNullOrEmpty(r.Request.QueryString));
        Assert.Empty(r.Request.Headers);
        Assert.Null(r.Request.Data);
        Assert.Equal("u1", r.User.Id);
        Assert.Null(r.User.Email);
    }

    [Fact]
    public void Descricao_de_span_perde_a_query_e_dados_pessoais() =>
        Assert.Equal("POST https://api.resend.com/emails", FiltroSentry.LimparDescricaoDeSpan("POST https://api.resend.com/emails?token=abc&cpf=1"));

    [Fact]
    public void Descricao_de_span_mascara_email() =>
        Assert.DoesNotContain("a@b.com", FiltroSentry.LimparDescricaoDeSpan("GET /clientes/a@b.com"));
}
