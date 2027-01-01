using System.Net.Http.Json;
using System.Text.RegularExpressions;
using LojaApi.Infrastructure.Plataforma;
using LojaApi.Models;
using LojaApi.Domain.Plataforma;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;
using NSubstitute;

namespace LojaApi.Tests.Api.PlataformaTeste;

// Confirmação de e-mail no cadastro: o signup cria a conta sem confirmar (sem token) e manda o link; o login só entra depois de confirmar;
// POST confirmar-email (token de uso único, 24 h, só o hash no banco); reenvio sempre responde igual e tem limite; admin confirma contas de teste.
[Collection(ColecaoApi.Nome)]
public class ConfirmacaoDeEmailApiTests(ApiFixture api)
{
    private const string Generica = "Link inválido ou expirado. Peça um novo.";
    private const string MensagemDoReenvio = "Se o e-mail existir e ainda não estiver confirmado, enviamos um novo link.";
    private static readonly Regex LinkDoEmail = new(@"confirmar-email\?token=([A-Za-z0-9_-]+)");

    private static async Task<(int, string)> Erro(Task<Resposta> r) { var x = await r; return (x.Codigo, x.Erro); }

    private static string NovoEmail() => $"novo-{Guid.NewGuid().ToString("N")[..10]}@teste.com";

    private static object Signup(string email, string nome = "Loja Conf") =>
        new { nomeLoja = $"{nome} {Guid.NewGuid():N}"[..30], perfilId = "zero", nomeResponsavel = "Maria Souza", email, senha = "123456", telefone = "67999990000" };

    private static ClienteApi Anonimo(ApiFixture api, string? ip = null)
    {
        var http = api.Fabrica.CreateClient();
        if (ip != null) http.DefaultRequestHeaders.Add("X-Forwarded-For", ip);
        return new ClienteApi(http);
    }

    private List<Resend.EmailMessage> Confirmacoes(string email) => api.Resend.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == nameof(Resend.IResend.EmailSendAsync))
        .Select(c => c.GetArguments()[0]).OfType<Resend.EmailMessage>()
        .Where(m => m.Subject == "Confirme seu e-mail — AldevSoftware" && m.To.Any(t => t.Email == email)).ToList();

    private static string TokenDe(Resend.EmailMessage m) => LinkDoEmail.Match(m.HtmlBody!).Groups[1].Value;

    private async Task<string> CadastrarAsync(string email)
    {
        var r = await Anonimo(api).Post("/api/auth/signup", Signup(email));
        r.DeveSerSucesso();
        return TokenDe(Confirmacoes(email).Last());
    }

    private Task<Usuario> UsuarioAsync(string email) => api.NoBancoAsync(db => db.Usuarios.AsNoTracking().FirstAsync(u => u.Email == email));
    private Task<List<ConfirmacaoEmail>> PedidosAsync(string email) => api.NoBancoAsync(db => db.ConfirmacoesEmail.AsNoTracking().Where(c => c.Usuario!.Email == email).OrderBy(c => c.CriadoEm).ToListAsync());

    // ── Cadastro ─────────────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Signup_cria_a_conta_sem_confirmar_nao_devolve_token_e_manda_o_link()
    {
        var email = NovoEmail();

        var r = await Anonimo(api).Post("/api/auth/signup", Signup(email));

        Assert.Equal(200, r.Codigo);
        Assert.Equal(["emailConfirmacaoEnviado", "email"], r.Json.EnumerateObject().Select(x => x.Name));
        Assert.Equal((true, email), (r.Json.GetProperty("emailConfirmacaoEnviado").GetBoolean(), r.Json.GetProperty("email").GetString()));
        Assert.Null((await UsuarioAsync(email)).EmailConfirmadoEm);
        var emailEnviado = Assert.Single(Confirmacoes(email));
        Assert.Contains("https://app.aldevsoftware.com.br/confirmar-email?token=", emailEnviado.HtmlBody);
        Assert.Equal("AldevSoftware <financeiro@aldevsoftware.com.br>", emailEnviado.From.ToString());
    }

    [FatoIntegracao]
    public async Task Pedido_guarda_so_o_hash_do_token_valido_por_24_horas()
    {
        var email = NovoEmail();
        var token = await CadastrarAsync(email);

        var pedido = Assert.Single(await PedidosAsync(email));

        Assert.NotEqual(token, pedido.TokenHash);
        Assert.Equal(ConfirmacaoDeEmailRegras.HashDoToken(token), pedido.TokenHash);
        Assert.Equal(64, pedido.TokenHash.Length);
        Assert.Equal(43, token.Length);
        Assert.InRange((pedido.ExpiraEm - pedido.CriadoEm).TotalHours, 23.99, 24.01);
        Assert.Equal((null, null), (pedido.UsadoEm, pedido.InvalidadoEm));
        // o token não aparece em nenhuma coluna da tabela
        var tokenNoBanco = await api.NoBancoAsync(db => db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM confirmacoes_email WHERE token_hash = {token} OR ip = {token}").SingleAsync());
        Assert.Equal(0, tokenNoBanco);
    }

    [FatoIntegracao]
    public async Task Falha_no_envio_nao_derruba_o_cadastro_e_avisa_que_o_link_nao_foi()
    {
        var email = NovoEmail();
        api.Resend.EmailSendAsync(Arg.Is<Resend.EmailMessage>(m => m.To.Any(t => t.Email == email) && m.Subject == "Confirme seu e-mail — AldevSoftware"))
            .Returns<Task<Resend.ResendResponse<Guid>>>(_ => throw new InvalidOperationException("Resend fora do ar"));

        var r = await Anonimo(api).Post("/api/auth/signup", Signup(email));

        Assert.Equal(200, r.Codigo);
        Assert.False(r.Json.GetProperty("emailConfirmacaoEnviado").GetBoolean());
        Assert.NotNull(await UsuarioAsync(email));
        Assert.Single(await PedidosAsync(email));   // o pedido existe; a pessoa pode pedir o reenvio
    }

    [FatoIntegracao]
    public async Task Signup_continua_mandando_o_aviso_interno_e_as_boas_vindas()
    {
        var email = NovoEmail();
        var corpo = Signup(email, "Loja Avisos");

        (await Anonimo(api).Post("/api/auth/signup", corpo)).DeveSerSucesso();

        var emails = api.Resend.ReceivedCalls().Where(c => c.GetMethodInfo().Name == nameof(Resend.IResend.EmailSendAsync))
            .Select(c => c.GetArguments()[0]).OfType<Resend.EmailMessage>().ToList();
        Assert.Contains(emails, m => m.Subject!.StartsWith("Bem-vindo(a) ao AldevSoftware") && m.To.Any(t => t.Email == email));
        Assert.Contains(emails, m => m.Subject!.StartsWith("🎉 Novo cadastro: Loja Avisos"));
    }

    // ── Aviso interno (cópia para a equipe) ──────────────────────────────────

    private const string EmailDoAviso = "andre.ivarras@gmail.com";   // padrão de Cadastro:EmailAvisoInterno

    private List<Resend.EmailMessage> Avisos(string assuntoContem) => api.Resend.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == nameof(Resend.IResend.EmailSendAsync))
        .Select(c => c.GetArguments()[0]).OfType<Resend.EmailMessage>()
        .Where(m => (m.Subject ?? "").Contains(assuntoContem) && m.To.Any(t => t.Email == EmailDoAviso)).ToList();

    [FatoIntegracao]
    public async Task Aviso_interno_sai_no_cadastro_mesmo_antes_de_confirmar_sem_link_nem_token_e_diz_que_nao_confirmou()
    {
        var email = NovoEmail();
        var corpo = Signup(email, "Loja Aviso");
        var nomeLoja = (string)corpo.GetType().GetProperty("nomeLoja")!.GetValue(corpo)!;

        (await Anonimo(api).Post("/api/auth/signup", corpo)).DeveSerSucesso();

        var aviso = Assert.Single(Avisos($"Novo cadastro: {nomeLoja}"));
        Assert.Contains("E-mail confirmado", aviso.HtmlBody);
        Assert.Contains("ainda não", aviso.HtmlBody);
        var token = TokenDe(Confirmacoes(email).Single());
        Assert.DoesNotContain(token, aviso.HtmlBody);
        Assert.DoesNotContain("confirmar-email", aviso.HtmlBody);
        Assert.DoesNotContain("token", aviso.HtmlBody!, StringComparison.OrdinalIgnoreCase);
    }

    [FatoIntegracao]
    public async Task Email_de_confirmacao_vai_so_para_a_pessoa_sem_copia_nem_copia_oculta()
    {
        var email = NovoEmail();
        await CadastrarAsync(email);

        var confirmacao = Assert.Single(Confirmacoes(email));

        Assert.Equal([email], confirmacao.To.Select(t => t.Email));
        Assert.True(confirmacao.Cc is null || confirmacao.Cc.Count == 0);
        Assert.True(confirmacao.Bcc is null || confirmacao.Bcc.Count == 0);
        Assert.Empty(Avisos("Confirme seu e-mail"));   // nada do e-mail com o link vai para a equipe
    }

    [FatoIntegracao]
    public async Task Ao_confirmar_sai_um_segundo_aviso_curto_sem_link_nem_token()
    {
        var email = NovoEmail();
        var corpo = Signup(email, "Loja Confirmou");
        var nomeLoja = (string)corpo.GetType().GetProperty("nomeLoja")!.GetValue(corpo)!;
        (await Anonimo(api).Post("/api/auth/signup", corpo)).DeveSerSucesso();
        var token = TokenDe(Confirmacoes(email).Single());
        Assert.Empty(Avisos($"E-mail confirmado: {nomeLoja}"));   // antes de confirmar não há

        (await Anonimo(api).Post("/api/auth/confirmar-email", new { token })).DeveSerSucesso();

        var aviso = Assert.Single(Avisos($"E-mail confirmado: {nomeLoja}"));
        Assert.Contains(email, aviso.Subject + aviso.HtmlBody);
        Assert.DoesNotContain(token, aviso.HtmlBody);
        Assert.DoesNotContain("confirmar-email", aviso.HtmlBody);
    }

    [FatoIntegracao]
    public async Task Confirmar_com_token_invalido_nao_manda_aviso()
    {
        var antes = Avisos("E-mail confirmado:").Count;

        await Anonimo(api).Post("/api/auth/confirmar-email", new { token = ConfirmacaoDeEmailRegras.NovoToken() });

        Assert.Equal(antes, Avisos("E-mail confirmado:").Count);
    }

    [FatoIntegracao]
    public async Task Falha_ao_mandar_o_aviso_de_confirmado_nao_impede_a_confirmacao()
    {
        var email = NovoEmail();
        var token = await CadastrarAsync(email);
        api.Resend.EmailSendAsync(Arg.Is<Resend.EmailMessage>(m => (m.Subject ?? "").StartsWith("E-mail confirmado:") && (m.HtmlBody ?? "").Contains(email)))
            .Returns<Task<Resend.ResendResponse<Guid>>>(_ => throw new InvalidOperationException("Resend fora do ar"));

        var r = await Anonimo(api).Post("/api/auth/confirmar-email", new { token });

        Assert.Equal(200, r.Codigo);
        Assert.NotNull((await UsuarioAsync(email)).EmailConfirmadoEm);
    }

    [Theory]
    [InlineData(null, "andre.ivarras@gmail.com")]
    [InlineData("", "andre.ivarras@gmail.com")]
    [InlineData("  ", "andre.ivarras@gmail.com")]
    [InlineData("equipe@exemplo.com", "equipe@exemplo.com")]
    [InlineData(" equipe@exemplo.com ", "equipe@exemplo.com")]
    public void Email_do_aviso_interno_vem_da_config_com_o_atual_como_padrao(string? configurado, string esperado) =>
        Assert.Equal(esperado, NotificadorDeCadastroResend.EmailDoAvisoInterno(configurado));

    // ── Login ────────────────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Login_de_conta_nao_confirmada_com_a_senha_certa_e_403_com_o_codigo_e_sem_token()
    {
        var email = NovoEmail();
        await CadastrarAsync(email);

        var r = await Anonimo(api).Post("/api/auth/login", new { email, senha = "123456" });

        Assert.Equal(403, r.Codigo);
        Assert.Equal(["erro", "codigo", "mensagem", "email"], r.Json.EnumerateObject().Select(x => x.Name));
        Assert.Equal(("email_nao_confirmado", $"Confirme seu e-mail para entrar. Enviamos um link para {email}.", email),
            (r.Json.GetProperty("codigo").GetString(), r.Json.GetProperty("mensagem").GetString(), r.Json.GetProperty("email").GetString()));
        Assert.Equal(r.Json.GetProperty("mensagem").GetString(), r.Json.GetProperty("erro").GetString());
        Assert.DoesNotContain("token", r.Json.EnumerateObject().Select(x => x.Name));
    }

    [FatoIntegracao]
    public async Task Login_de_conta_nao_confirmada_com_senha_errada_ou_email_inexistente_e_o_401_de_sempre()
    {
        var email = NovoEmail();
        await CadastrarAsync(email);

        Assert.Equal((401, "E-mail ou senha incorretos."), await Erro(Anonimo(api).Post("/api/auth/login", new { email, senha = "errada" })));   // não revela que a conta está pendente
        Assert.Equal((401, "E-mail ou senha incorretos."), await Erro(Anonimo(api).Post("/api/auth/login", new { email = "ninguem@teste.com", senha = "123456" })));
    }

    [FatoIntegracao]
    public async Task Conta_confirmada_entra_normalmente_e_o_login_nao_marca_a_data_de_quem_foi_barrado()
    {
        var email = NovoEmail();
        await CadastrarAsync(email);
        Assert.Equal(403, (await Anonimo(api).Post("/api/auth/login", new { email, senha = "123456" })).Codigo);
        Assert.Null((await UsuarioAsync(email)).UltimoLoginEm);   // barrado: nada de "último acesso"

        await api.NoBancoAsync(db => db.Usuarios.Where(u => u.Email == email).ExecuteUpdateAsync(s => s.SetProperty(u => u.EmailConfirmadoEm, DateTime.UtcNow)));

        var r = await Anonimo(api).Post("/api/auth/login", new { email, senha = "123456" });
        Assert.Equal(200, r.Codigo);
        Assert.Contains('.', r.Json.GetProperty("token").GetString());
    }

    // ── Confirmar ────────────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Confirmar_com_o_token_certo_confirma_marca_o_pedido_e_ja_devolve_o_login()
    {
        var email = NovoEmail();
        var token = await CadastrarAsync(email);

        var r = await Anonimo(api).Post("/api/auth/confirmar-email", new { token });

        Assert.Equal(200, r.Codigo);
        Assert.Equal(["token", "nome", "email", "role"], r.Json.EnumerateObject().Select(x => x.Name));
        Assert.Equal(("Maria Souza", email, "admin"), (r.Json.GetProperty("nome").GetString(), r.Json.GetProperty("email").GetString(), r.Json.GetProperty("role").GetString()));
        var usuario = await UsuarioAsync(email);
        Assert.InRange((DateTime.UtcNow - usuario.EmailConfirmadoEm!.Value).TotalMinutes, -1, 2);
        Assert.NotNull(Assert.Single(await PedidosAsync(email)).UsadoEm);

        var http = api.Fabrica.CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", r.Json.GetProperty("token").GetString());
        Assert.Equal(200, (await new ClienteApi(http).Get("/api/cliente/dashboard")).Codigo);                       // o token já vale
        Assert.Equal(200, (await Anonimo(api).Post("/api/auth/login", new { email, senha = "123456" })).Codigo);    // e o login comum também
    }

    [FatoIntegracao]
    public async Task Confirmar_com_token_errado_vazio_ou_inexistente_e_a_mesma_mensagem_generica()
    {
        var email = NovoEmail();
        await CadastrarAsync(email);

        Assert.Equal((400, Generica), await Erro(Anonimo(api).Post("/api/auth/confirmar-email", new { token = ConfirmacaoDeEmailRegras.NovoToken() })));
        Assert.Equal((400, Generica), await Erro(Anonimo(api).Post("/api/auth/confirmar-email", new { token = "" })));
        Assert.Equal((400, Generica), await Erro(Anonimo(api).Post("/api/auth/confirmar-email", new { token = "   " })));
        Assert.Equal((400, Generica), await Erro(Anonimo(api).Post("/api/auth/confirmar-email", new { token = "não é um token" })));
        Assert.Null((await UsuarioAsync(email)).EmailConfirmadoEm);
    }

    [FatoIntegracao]
    public async Task Confirmar_com_token_expirado_e_recusado_com_a_mesma_mensagem()
    {
        var email = NovoEmail();
        var token = await CadastrarAsync(email);
        await api.NoBancoAsync(db => db.ConfirmacoesEmail.Where(c => c.Usuario!.Email == email).ExecuteUpdateAsync(s => s.SetProperty(c => c.ExpiraEm, DateTime.UtcNow.AddMinutes(-1))));

        Assert.Equal((400, Generica), await Erro(Anonimo(api).Post("/api/auth/confirmar-email", new { token })));
        Assert.Null((await UsuarioAsync(email)).EmailConfirmadoEm);
    }

    [FatoIntegracao]
    public async Task Confirmar_de_novo_com_o_mesmo_token_e_recusado_uso_unico()
    {
        var email = NovoEmail();
        var token = await CadastrarAsync(email);
        Assert.Equal(200, (await Anonimo(api).Post("/api/auth/confirmar-email", new { token })).Codigo);
        var confirmadoEm = (await UsuarioAsync(email)).EmailConfirmadoEm;

        Assert.Equal((400, Generica), await Erro(Anonimo(api).Post("/api/auth/confirmar-email", new { token })));
        Assert.Equal(confirmadoEm, (await UsuarioAsync(email)).EmailConfirmadoEm);   // a data original não muda
    }

    [FatoIntegracao]
    public async Task Confirmar_pelo_get_nao_existe_para_o_verificador_de_links_do_email_nao_gastar_o_token()
    {
        var email = NovoEmail();
        var token = await CadastrarAsync(email);

        var r = await Anonimo(api).Get($"/api/auth/confirmar-email?token={token}");

        Assert.Equal(405, r.Codigo);
        Assert.Null((await UsuarioAsync(email)).EmailConfirmadoEm);
        Assert.Null(Assert.Single(await PedidosAsync(email)).UsadoEm);
    }

    [FatoIntegracao]
    public async Task Usuario_inativo_nao_confirma()
    {
        var email = NovoEmail();
        var token = await CadastrarAsync(email);
        await api.NoBancoAsync(db => db.Usuarios.Where(u => u.Email == email).ExecuteUpdateAsync(s => s.SetProperty(u => u.Ativo, false)));

        Assert.Equal((400, Generica), await Erro(Anonimo(api).Post("/api/auth/confirmar-email", new { token })));
    }

    // ── Reenviar ─────────────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Reenviar_manda_um_novo_link_e_o_anterior_deixa_de_valer()
    {
        var email = NovoEmail();
        var antigo = await CadastrarAsync(email);

        var r = await Anonimo(api).Post("/api/auth/reenviar-confirmacao", new { email = $"  {email.ToUpper()} " });

        Assert.Equal(200, r.Codigo);
        Assert.Equal(MensagemDoReenvio, r.Json.GetProperty("mensagem").GetString());
        var emails = Confirmacoes(email);
        Assert.Equal(2, emails.Count);
        var novo = TokenDe(emails.Last());
        Assert.NotEqual(antigo, novo);
        var pedidos = await PedidosAsync(email);
        Assert.Equal(2, pedidos.Count);
        Assert.NotNull(pedidos[0].InvalidadoEm);   // o anterior foi invalidado
        Assert.Null(pedidos[1].InvalidadoEm);
        Assert.Equal((400, Generica), await Erro(Anonimo(api).Post("/api/auth/confirmar-email", new { token = antigo })));
        Assert.Equal(200, (await Anonimo(api).Post("/api/auth/confirmar-email", new { token = novo })).Codigo);
    }

    [FatoIntegracao]
    public async Task Reenviar_para_email_inexistente_ou_ja_confirmado_responde_igual_e_nao_envia_nada()
    {
        var confirmado = NovoEmail();
        var token = await CadastrarAsync(confirmado);
        (await Anonimo(api).Post("/api/auth/confirmar-email", new { token })).DeveSerSucesso();
        var inexistente = NovoEmail();
        var antes = Confirmacoes(confirmado).Count;

        var a = await Anonimo(api).Post("/api/auth/reenviar-confirmacao", new { email = inexistente });
        var b = await Anonimo(api).Post("/api/auth/reenviar-confirmacao", new { email = confirmado });
        var c = await Anonimo(api).Post("/api/auth/reenviar-confirmacao", new { email = "" });

        Assert.All(new[] { a, b, c }, r => Assert.Equal((200, MensagemDoReenvio), (r.Codigo, r.Json.GetProperty("mensagem").GetString())));
        Assert.Equal(a.Json.GetRawText(), b.Json.GetRawText());   // o corpo é idêntico
        Assert.Empty(Confirmacoes(inexistente));
        Assert.Equal(antes, Confirmacoes(confirmado).Count);
    }

    [FatoIntegracao]
    public async Task Reenviar_tem_limite_de_3_envios_por_hora_por_email_mas_responde_sempre_igual()
    {
        var email = NovoEmail();
        await CadastrarAsync(email);                                                                  // envio 1 (o do cadastro)

        var respostas = new List<Resposta>();
        for (var i = 0; i < 4; i++) respostas.Add(await Anonimo(api).Post("/api/auth/reenviar-confirmacao", new { email }));   // envios 2 e 3; o 4º e o 5º passam do limite

        Assert.All(respostas, r => Assert.Equal((200, MensagemDoReenvio), (r.Codigo, r.Json.GetProperty("mensagem").GetString())));
        Assert.Equal(3, Confirmacoes(email).Count);
        Assert.Equal(3, (await PedidosAsync(email)).Count);
    }

    [FatoIntegracao]
    public async Task O_limite_e_por_hora_pedidos_antigos_nao_contam()
    {
        var email = NovoEmail();
        await CadastrarAsync(email);
        for (var i = 0; i < 2; i++) await Anonimo(api).Post("/api/auth/reenviar-confirmacao", new { email });
        Assert.Equal(3, Confirmacoes(email).Count);
        await api.NoBancoAsync(db => db.ConfirmacoesEmail.Where(c => c.Usuario!.Email == email).ExecuteUpdateAsync(s => s.SetProperty(c => c.CriadoEm, DateTime.UtcNow.AddHours(-2))));

        await Anonimo(api).Post("/api/auth/reenviar-confirmacao", new { email });

        Assert.Equal(4, Confirmacoes(email).Count);
    }

    [FatoIntegracao]
    public async Task Reenviar_tem_limite_por_ip_de_10_envios_por_hora()
    {
        var ip = $"203.0.113.{Random.Shared.Next(1, 250)}";
        var email = NovoEmail();
        await CadastrarAsync(email);
        var outroEmail = NovoEmail();
        await CadastrarAsync(outroEmail);
        var outro = await UsuarioAsync(outroEmail);
        // 10 pedidos recentes vindos desse IP (de outro usuário, para não pesar no limite por e-mail de quem vai pedir o reenvio)
        await api.NoBancoAsync(async db =>
        {
            for (var i = 0; i < 10; i++)
                db.ConfirmacoesEmail.Add(new ConfirmacaoEmail { UsuarioId = outro.Id, TokenHash = ConfirmacaoDeEmailRegras.HashDoToken(Guid.NewGuid().ToString()), ExpiraEm = DateTime.UtcNow.AddHours(24), InvalidadoEm = DateTime.UtcNow, Ip = ip });
            await db.SaveChangesAsync();
        });
        var antes = Confirmacoes(email).Count;

        var bloqueado = await Anonimo(api, ip).Post("/api/auth/reenviar-confirmacao", new { email });
        var deOutroIp = await Anonimo(api, "198.51.100.9").Post("/api/auth/reenviar-confirmacao", new { email });

        Assert.Equal((200, MensagemDoReenvio), (bloqueado.Codigo, bloqueado.Json.GetProperty("mensagem").GetString()));
        Assert.Equal(200, deOutroIp.Codigo);
        Assert.Equal(antes + 1, Confirmacoes(email).Count);   // só o pedido de outro IP foi enviado
    }

    // ── Admin e contas que não precisam confirmar ────────────────────────────

    [FatoIntegracao]
    public async Task Admin_da_plataforma_confirma_o_email_de_um_usuario_manualmente()
    {
        var loja = await api.NovaLojaAsync();
        var admin = await api.SuperadminAsync(loja);
        var email = NovoEmail();
        await CadastrarAsync(email);
        var usuario = await UsuarioAsync(email);

        var r = await admin.Post($"/api/admin/usuarios/{usuario.Id}/confirmar-email");

        Assert.Equal(200, r.Codigo);
        Assert.Equal("E-mail confirmado.", r.Json.GetProperty("mensagem").GetString());
        Assert.NotNull((await UsuarioAsync(email)).EmailConfirmadoEm);
        Assert.Equal(200, (await Anonimo(api).Post("/api/auth/login", new { email, senha = "123456" })).Codigo);
        Assert.NotNull(Assert.Single(await PedidosAsync(email)).InvalidadoEm);   // o link pendente deixa de valer
    }

    [FatoIntegracao]
    public async Task Confirmar_manualmente_exige_superadmin_e_usuario_existente()
    {
        var loja = await api.NovaLojaAsync();
        var admin = await api.SuperadminAsync(loja);
        var email = NovoEmail();
        await CadastrarAsync(email);
        var usuario = await UsuarioAsync(email);

        Assert.Equal(404, (await admin.Post($"/api/admin/usuarios/{Guid.NewGuid()}/confirmar-email")).Codigo);
        Assert.Equal(401, (await Anonimo(api).Post($"/api/admin/usuarios/{usuario.Id}/confirmar-email")).Codigo);
        Assert.Equal(403, (await loja.Painel.Post($"/api/admin/usuarios/{usuario.Id}/confirmar-email")).Codigo);   // dono de loja não é superadmin (o papel do Painel é admin)
        Assert.Null((await UsuarioAsync(email)).EmailConfirmadoEm);
    }

    [FatoIntegracao]
    public async Task Loja_criada_pelo_painel_do_superadmin_ja_tem_o_admin_confirmado()
    {
        var loja = await api.NovaLojaAsync();
        var admin = await api.SuperadminAsync(loja);
        var email = NovoEmail();

        var r = await admin.Post("/api/admin/lojas", new
        {
            nome = $"Loja Painel {Guid.NewGuid():N}"[..25], email, corPrimaria = "#c38228", telefone = "67999990000", adminNome = "Dono Painel", adminEmail = email, adminSenha = "123456",
            mensalidadeDia = 10, mensalidadeValor = 89.9m, tipoPlano = "loja", modulosAtivos = "",
        });

        r.DeveSerSucesso();
        Assert.NotNull((await UsuarioAsync(email)).EmailConfirmadoEm);
        Assert.Equal(200, (await Anonimo(api).Post("/api/auth/login", new { email, senha = "123456" })).Codigo);
    }

    // ── Trocar e-mail volta a exigir confirmação ─────────────────────────────

    [FatoIntegracao]
    public async Task Trocar_o_proprio_email_exige_confirmar_o_novo_antes_do_proximo_login()
    {
        var loja = await api.NovaLojaAsync();
        var emailAntigo = $"dono-{loja.Slug[2..]}@teste.com";
        var novo = NovoEmail();

        var r = await loja.Painel.Patch("/api/cliente/email", new { novoEmail = novo, senhaAtual = "123456" });

        Assert.Equal(200, r.Codigo);
        Assert.Equal("E-mail atualizado. Enviamos um link de confirmação para o novo e-mail: confirme para entrar no próximo login.", r.Json.GetProperty("mensagem").GetString());
        Assert.Null((await UsuarioAsync(novo)).EmailConfirmadoEm);
        var emailEnviado = Assert.Single(Confirmacoes(novo));
        Assert.Equal(403, (await Anonimo(api).Post("/api/auth/login", new { email = novo, senha = "123456" })).Codigo);
        Assert.Equal(401, (await Anonimo(api).Post("/api/auth/login", new { email = emailAntigo, senha = "123456" })).Codigo);   // o e-mail antigo já não existe

        Assert.Equal(200, (await Anonimo(api).Post("/api/auth/confirmar-email", new { token = TokenDe(emailEnviado) })).Codigo);
        Assert.Equal(200, (await Anonimo(api).Post("/api/auth/login", new { email = novo, senha = "123456" })).Codigo);
    }

    [FatoIntegracao]
    public async Task Superadmin_trocando_o_email_de_login_da_loja_tambem_exige_confirmar()
    {
        var loja = await api.NovaLojaAsync();
        var admin = await api.SuperadminAsync(loja);   // o dono da loja de teste vira superadmin aqui; a loja do teste é a dele mesmo
        var outra = await api.NovaLojaAsync();
        var novo = NovoEmail();

        var r = await admin.Patch($"/api/admin/lojas/{outra.Id}/email", new { novoEmail = novo, trocarLogin = true, trocarLoja = false });

        Assert.Equal(200, r.Codigo);
        Assert.Null((await UsuarioAsync(novo)).EmailConfirmadoEm);
        Assert.Single(Confirmacoes(novo));
        Assert.Equal(403, (await Anonimo(api).Post("/api/auth/login", new { email = novo, senha = "123456" })).Codigo);
    }

    // ── Detalhes ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(null, "abc", "https://app.aldevsoftware.com.br/confirmar-email?token=abc")]
    [InlineData("", "abc", "https://app.aldevsoftware.com.br/confirmar-email?token=abc")]
    [InlineData("https://teste.exemplo.com.br", "abc", "https://teste.exemplo.com.br/confirmar-email?token=abc")]
    [InlineData(" https://teste.exemplo.com.br/ ", "abc", "https://teste.exemplo.com.br/confirmar-email?token=abc")]
    public void Link_usa_a_url_do_front_configurada_ou_o_endereco_do_app(string? url, string token, string esperado) =>
        Assert.Equal(esperado, NotificadorDeConfirmacaoDeEmailResend.LinkDeConfirmacao(url, token));

    [FatoIntegracao]
    public async Task Migration_marca_todos_os_usuarios_existentes_como_confirmados()
    {
        var servidor = Environment.GetEnvironmentVariable("LOJA_TESTES_DB")!.TrimEnd(';');
        var nome = "loja_mig_" + Guid.NewGuid().ToString("N")[..10];
        var cadeia = $"{servidor};Database={nome}";
        var opcoes = new DbContextOptionsBuilder<LojaApi.Data.AppDbContext>().UseNpgsql(cadeia)
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning)).Options;
        try
        {
            await using (var db = new LojaApi.Data.AppDbContext(opcoes))
            {
                // banco no estado ANTERIOR à migration, com um usuário que já existia
                await db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().MigrateAsync("20261230140000_AdicionaTagsNasComprasDoCartao");
                await db.Database.ExecuteSqlRawAsync("INSERT INTO usuarios (id, nome, email, senha_hash, role, ativo, criado_em) VALUES ({0}, 'Antigo', 'antigo@teste.com', 'x', 'admin', true, now())", Guid.NewGuid());
                await db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().MigrateAsync();
            }

            await using var conferir = new LojaApi.Data.AppDbContext(opcoes);
            var usuarios = await conferir.Usuarios.AsNoTracking().ToListAsync();
            Assert.True(usuarios.Count >= 3);   // o antigo e os dois do seed
            Assert.All(usuarios, u => Assert.NotNull(u.EmailConfirmadoEm));
            Assert.NotNull(usuarios.Single(u => u.Email == "antigo@teste.com").EmailConfirmadoEm);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var conexao = new NpgsqlConnection($"{servidor};Database=postgres");
            await conexao.OpenAsync();
            await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{nome}\" WITH (FORCE)", conexao);
            await cmd.ExecuteNonQueryAsync();
        }
    }
}
