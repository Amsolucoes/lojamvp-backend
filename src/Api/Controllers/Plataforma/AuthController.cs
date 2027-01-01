using System.Security.Claims;
using LojaApi.Application.Plataforma;
using LojaApi.Shared.Api;
using LojaApi.Shared.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LojaApi.Controllers.Plataforma;

// Login, sessão, cadastro público de loja e troca de senha.
[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req, [FromServices] ICommandHandler<LoginCommand> handler) =>
        (await handler.HandleAsync(new(req))).ParaResposta(this);

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> Me([FromServices] ICommandHandler<RegistrarSessaoCommand> handler) =>
        (await handler.HandleAsync(new(
            User.FindFirstValue(ClaimTypes.NameIdentifier), User.FindFirstValue(ClaimTypes.Name),
            User.FindFirstValue(ClaimTypes.Email), User.FindFirstValue(ClaimTypes.Role),
            User.FindFirstValue("acesso_suporte") == "true"))).ParaResposta(this);

    [HttpGet("gerar-hash/{senha}")]
    [AllowAnonymous]
    public async Task<IActionResult> GerarHash(string senha, [FromServices] IQueryHandler<GerarHashQuery> handler) =>
        (await handler.HandleAsync(new(senha))).ParaResposta(this);

    // Origem do pedido (IP), só para limitar reenvios do e-mail de confirmação; atrás do proxy vale o primeiro endereço do X-Forwarded-For
    private string? Ip => Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim() is { Length: > 0 } encaminhado
        ? encaminhado
        : HttpContext.Connection.RemoteIpAddress?.ToString();

    // Auto-cadastro (signup público): cria a conta sem confirmar e manda o link de confirmação (não devolve token)
    [HttpPost("signup")]
    [AllowAnonymous]
    public async Task<IActionResult> Signup([FromBody] SignupRequest req, [FromServices] ICommandHandler<CadastrarLojaCommand> handler) =>
        (await handler.HandleAsync(new(req, Ip))).ParaResposta(this);

    // Confirma o e-mail pelo token do link (POST, para um verificador de links do e-mail não consumir o token) e já devolve o login
    [HttpPost("confirmar-email")]
    [AllowAnonymous]
    public async Task<IActionResult> ConfirmarEmail([FromBody] ConfirmarEmailRequest req, [FromServices] ICommandHandler<ConfirmarEmailCommand> handler) =>
        (await handler.HandleAsync(new(req))).ParaResposta(this);

    // Pede um novo link de confirmação: responde sempre 200 com a mesma mensagem
    [HttpPost("reenviar-confirmacao")]
    [AllowAnonymous]
    public async Task<IActionResult> ReenviarConfirmacao([FromBody] ReenviarConfirmacaoRequest req, [FromServices] ICommandHandler<ReenviarConfirmacaoCommand> handler) =>
        (await handler.HandleAsync(new(req, Ip))).ParaResposta(this);

    // Trocar senha (usuário logado)
    [HttpPost("trocar-senha")]
    [Authorize]
    public async Task<IActionResult> TrocarSenha([FromBody] TrocarSenhaRequest req, [FromServices] ICommandHandler<TrocarSenhaCommand> handler) =>
        (await handler.HandleAsync(new(Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), req))).ParaResposta(this);
}
