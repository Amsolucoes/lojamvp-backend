using LojaApi.Application.Vendas;
using LojaApi.Shared.Api;
using LojaApi.Shared.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace LojaApi.Controllers.Vendas;

// Vendas do caixa: registrar, listar, detalhar, excluir (com estorno e restauração), cancelar item e resolver vendas de um produto.
[ApiController]
[Route("api/vendas")]
[Authorize]
public class VendasController(ILojaAtual lojaAtual) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar([FromServices] IQueryHandler<ListarVendasQuery> handler,
        [FromQuery] DateTime? de, [FromQuery] DateTime? ate, [FromQuery] Guid? clienteId) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), de, ate, clienteId))).ParaResposta(this);

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Buscar(Guid id, [FromServices] IQueryHandler<BuscarVendaQuery> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id))).ParaResposta(this);

    [HttpPost]
    public async Task<IActionResult> Registrar([FromBody] CriarVendaRequest req, [FromServices] ICommandHandler<RegistrarVendaCommand> handler)
    {
        var podeBonificar = User.IsInRole("admin") || User.IsInRole("superadmin");
        var usuarioId = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : (Guid?)null;
        var resultado = await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), req, podeBonificar, usuarioId));
        return resultado.Sucesso
            ? CreatedAtAction(nameof(Buscar), new { id = ((VendaDto)resultado.Valor!).Id }, resultado.Valor)
            : resultado.ParaResposta(this);
    }

    // Excluir venda (só do mês atual, com estorno de estoque/agendamento/plano/crédito). É exclusão lógica: dá para restaurar em "Vendas excluídas".
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "admin,superadmin")]
    public async Task<IActionResult> Excluir(Guid id, [FromServices] ICommandHandler<ExcluirVendaCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id, UsuarioId(), UsuarioNome()))).ParaResposta(this);

    // Vendas excluídas e vendas com item cancelado (Fluxo de Caixa → Vendas excluídas)
    [HttpGet("excluidas")]
    [Authorize(Roles = "admin,superadmin")]
    public async Task<IActionResult> ListarExcluidas([FromServices] IQueryHandler<ListarVendasExcluidasQuery> handler,
        [FromQuery] DateTime? de, [FromQuery] DateTime? ate, [FromQuery] string? busca, [FromQuery] int pagina = 1, [FromQuery] int tamanho = 20) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), de, ate, busca, pagina, tamanho))).ParaResposta(this);

    // Vendas que têm o produto (tela de excluir produto)
    [HttpGet("por-produto/{produtoId:guid}")]
    [Authorize(Roles = "admin,superadmin")]
    public async Task<IActionResult> ListarDoProduto(Guid produtoId, [FromServices] IQueryHandler<ListarVendasDoProdutoQuery> handler,
        [FromQuery] int pagina = 1, [FromQuery] int tamanho = 20) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), produtoId, pagina, tamanho))).ParaResposta(this);

    [HttpPost("{id:guid}/restaurar")]
    [Authorize(Roles = "admin,superadmin")]
    public async Task<IActionResult> Restaurar(Guid id, [FromServices] ICommandHandler<RestaurarVendaCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id, UsuarioId(), UsuarioNome()))).ParaResposta(this);

    // Cancelar só um item (a venda continua); desfazer o cancelamento
    [HttpPost("{id:guid}/itens/{itemId:guid}/cancelar")]
    [Authorize(Roles = "admin,superadmin")]
    public async Task<IActionResult> CancelarItem(Guid id, Guid itemId, [FromServices] ICommandHandler<CancelarItemVendaCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id, itemId, UsuarioId(), UsuarioNome()))).ParaResposta(this);

    [HttpPost("{id:guid}/itens/{itemId:guid}/restaurar")]
    [Authorize(Roles = "admin,superadmin")]
    public async Task<IActionResult> RestaurarItem(Guid id, Guid itemId, [FromServices] ICommandHandler<RestaurarItemVendaCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id, itemId, UsuarioId(), UsuarioNome()))).ParaResposta(this);

    // Várias vendas de uma vez (tela de excluir produto)
    [HttpPost("lote/excluir")]
    [Authorize(Roles = "admin,superadmin")]
    public async Task<IActionResult> ExcluirEmLote([FromBody] VendasEmLoteRequest req, [FromServices] ICommandHandler<ResolverVendasEmLoteCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), "excluir", null, req.VendaIds, UsuarioId(), UsuarioNome()))).ParaResposta(this);

    [HttpPost("lote/cancelar-item")]
    [Authorize(Roles = "admin,superadmin")]
    public async Task<IActionResult> CancelarItemEmLote([FromBody] VendasEmLoteRequest req, [FromServices] ICommandHandler<ResolverVendasEmLoteCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), "cancelar-item", req.ProdutoId, req.VendaIds, UsuarioId(), UsuarioNome()))).ParaResposta(this);

    private Guid? UsuarioId() => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : null;
    private string? UsuarioNome() => User.FindFirstValue(ClaimTypes.Name) is { } n && n.Length > 150 ? n[..150] : User.FindFirstValue(ClaimTypes.Name);
}
