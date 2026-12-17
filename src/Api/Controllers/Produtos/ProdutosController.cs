using LojaApi.Application.Produtos;
using LojaApi.Shared.Api;
using LojaApi.Shared.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LojaApi.Controllers.Produtos;

// Cadastro de produtos: listar, buscar, criar, editar, preços e status em lote, excluir, códigos de barras e variações.
[ApiController]
[Route("api/produtos")]
[Authorize]
public class ProdutosController(ILojaAtual lojaAtual) : ControllerBase
{
    // Gera códigos de barras EAN-13 de uso interno (prefixo 2 = faixa reservada pela GS1 para uso restrito
    // à loja). Não são válidos para NF-e/marketplaces, mas funcionam em leitores e etiquetas.
    // "ignorar" recebe códigos já usados na tela (ainda não salvos) para não repetir dentro do mesmo formulário.
    [HttpGet("gerar-codigos")]
    public async Task<IActionResult> GerarCodigos([FromServices] IQueryHandler<GerarCodigosQuery> handler, [FromQuery] int quantidade = 1, [FromQuery] string? ignorar = null) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), quantidade, ignorar))).ParaResposta(this);

    [HttpGet]
    public async Task<IActionResult> Listar([FromServices] IQueryHandler<ListarProdutosQuery> handler,
        [FromQuery] string? busca, [FromQuery] string? categoria, [FromQuery] bool? ativo, [FromQuery] Guid? marcaId) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), busca, categoria, ativo, marcaId))).ParaResposta(this);

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Buscar(Guid id, [FromServices] IQueryHandler<BuscarProdutoQuery> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id))).ParaResposta(this);

    [HttpPost]
    [Authorize(Roles = "admin,superadmin")]
    public async Task<IActionResult> Criar([FromBody] SalvarProdutoRequest req, [FromServices] ICommandHandler<CriarProdutoCommand> handler)
    {
        var resultado = await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), req));
        return resultado.Sucesso
            ? CreatedAtAction(nameof(Buscar), new { id = ((ProdutoDto)resultado.Valor!).Id }, resultado.Valor)
            : resultado.ParaResposta(this);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "admin,superadmin")]
    public async Task<IActionResult> Atualizar(Guid id, [FromBody] SalvarProdutoRequest req, [FromServices] ICommandHandler<AtualizarProdutoCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id, req))).ParaResposta(this);

    // ── Atualização de custo/venda em lote (tela de Precificação) ──────
    [HttpPut("precos-em-lote")]
    [Authorize(Roles = "admin,superadmin")]
    public async Task<IActionResult> AtualizarPrecosEmLote([FromBody] AtualizarPrecosEmLoteRequest req, [FromServices] ICommandHandler<AtualizarPrecosEmLoteCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), req))).ParaResposta(this);

    // ── Ativar/inativar em lote (seleção múltipla na lista de Produtos) ──
    [HttpPut("status-em-lote")]
    [Authorize(Roles = "admin,superadmin")]
    public async Task<IActionResult> AtualizarStatusEmLote([FromBody] AtualizarStatusEmLoteRequest req, [FromServices] ICommandHandler<AtualizarStatusEmLoteCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), req))).ParaResposta(this);

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "admin,superadmin")]
    public async Task<IActionResult> Deletar(Guid id, [FromServices] ICommandHandler<ExcluirProdutoCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id))).ParaResposta(this);

    // ── Foto (uma por produto; o navegador já redimensiona: "media" ~800px e "miniatura" ~160px) ──
    [HttpPut("{id:guid}/foto")]
    [Authorize(Roles = "admin,superadmin")]
    [RequestSizeLimit(LimiteDoEnvioDeFoto)]
    [RequestFormLimits(MultipartBodyLengthLimit = LimiteDoEnvioDeFoto)]
    public async Task<IActionResult> AtualizarFoto(Guid id, [FromServices] ICommandHandler<AtualizarFotoProdutoCommand> handler)
    {
        var lojaId = await lojaAtual.ObterIdAsync(User);
        var form = Request.HasFormContentType ? await Request.ReadFormAsync() : null;   // sem formulário: cai no "Envie a foto" (400)
        var resultado = await handler.HandleAsync(new(lojaId, id, await LerArquivoAsync(form, "media"), await LerArquivoAsync(form, "miniatura")));
        return resultado.ParaResposta(this);
    }

    [HttpDelete("{id:guid}/foto")]
    [Authorize(Roles = "admin,superadmin")]
    public async Task<IActionResult> RemoverFoto(Guid id, [FromServices] ICommandHandler<RemoverFotoProdutoCommand> handler)
    {
        var resultado = await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id));
        return resultado.Sucesso ? NoContent() : resultado.ParaResposta(this);
    }

    // Apaga a foto de um ou vários produtos (corpo { produtoId, produtoIds }); POST porque DELETE com corpo costuma ser barrado por proxies
    [HttpPost("fotos/remover")]
    [Authorize(Roles = "admin,superadmin")]
    public async Task<IActionResult> RemoverFotos([FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] RemoverFotosDeProdutosRequest? req, [FromServices] ICommandHandler<RemoverFotosDeProdutosCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), req))).ParaResposta(this);

    // Dois arquivos de até 2 MB (a regra está no Domain) mais o formulário
    private const int LimiteDoEnvioDeFoto = 5 * 1024 * 1024;

    private static async Task<byte[]?> LerArquivoAsync(IFormCollection? form, string campo)
    {
        var arquivo = form?.Files.GetFile(campo);
        if (arquivo is null) return null;
        await using var origem = arquivo.OpenReadStream();
        using var memoria = new MemoryStream();
        await origem.CopyToAsync(memoria);
        return memoria.ToArray();
    }

    // ── Variações ─────────────────────────────────────────────────────
    [HttpGet("{id:guid}/variacoes")]
    public async Task<IActionResult> ListarVariacoes(Guid id, [FromServices] IQueryHandler<ListarVariacoesQuery> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id))).ParaResposta(this);

    [HttpPost("{id:guid}/variacoes")]
    [Authorize(Roles = "admin,superadmin")]
    public async Task<IActionResult> AdicionarVariacao(Guid id, [FromBody] SalvarVariacaoRequest req, [FromServices] ICommandHandler<AdicionarVariacaoCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id, req))).ParaResposta(this);

    [HttpPut("{id:guid}/variacoes/{varId:guid}")]
    [Authorize(Roles = "admin,superadmin")]
    public async Task<IActionResult> AtualizarVariacao(Guid id, Guid varId, [FromBody] SalvarVariacaoRequest req, [FromServices] ICommandHandler<AtualizarVariacaoCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id, varId, req))).ParaResposta(this);

    [HttpDelete("{id:guid}/variacoes/{varId:guid}")]
    [Authorize(Roles = "admin,superadmin")]
    public async Task<IActionResult> RemoverVariacao(Guid id, Guid varId, [FromServices] ICommandHandler<RemoverVariacaoCommand> handler)
    {
        var resultado = await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id, varId));
        return resultado.Sucesso ? NoContent() : resultado.ParaResposta(this);
    }
}
