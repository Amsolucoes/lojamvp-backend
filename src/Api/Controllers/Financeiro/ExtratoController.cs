using System.Security.Claims;
using LojaApi.Application.Financeiro;
using LojaApi.Domain.Financeiro;
using LojaApi.Shared.Api;
using LojaApi.Shared.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace LojaApi.Controllers.Financeiro;

// Conciliação bancária: importa o extrato OFX da conta e deixa o usuário CONFIRMAR, um a um ou em lote, com quê cada movimentação se parece.
// A importação só grava as linhas (pendentes); pagar, criar, ligar ou ignorar acontece só quando o usuário pede.
[ApiController]
[Route("api/financeiro/extrato")]
[Authorize]
public class ExtratoController(ILojaAtual lojaAtual) : ControllerBase
{
    private const long LimiteDoCorpo = 4 * 1024 * 1024;   // o OFX tem no máximo 2 MB; o resto é folga do formulário

    private Guid? UsuarioId => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    private string? UsuarioNome => User.FindFirstValue(ClaimTypes.Name);

    [HttpPost("importar")]
    [RequestSizeLimit(LimiteDoCorpo)]
    [RequestFormLimits(MultipartBodyLengthLimit = LimiteDoCorpo)]
    public async Task<IActionResult> Importar([FromForm] Guid contaBancariaId, IFormFile? arquivo, [FromServices] ICommandHandler<ImportarExtratoCommand> handler)
    {
        if (arquivo is null || arquivo.Length == 0) return BadRequest(new { erro = "Escolha o arquivo do extrato (OFX, CSV ou Excel)." });
        if (arquivo.Length > OfxParser.TamanhoMaximoBytes) return BadRequest(new { erro = "O arquivo é grande demais (máximo de 2 MB). Baixe um período menor do extrato." });

        using var memoria = new MemoryStream((int)arquivo.Length);
        await arquivo.CopyToAsync(memoria);
        return (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), contaBancariaId, arquivo.FileName, memoria.ToArray(), UsuarioId, UsuarioNome))).ParaResposta(this);
    }

    [HttpGet("importacoes")]
    public async Task<IActionResult> ListarImportacoes([FromQuery] Guid? contaBancariaId, [FromServices] IQueryHandler<ListarImportacoesExtratoQuery> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), contaBancariaId))).ParaResposta(this);

    [HttpGet("linhas")]
    public async Task<IActionResult> ListarLinhas([FromQuery] string? status, [FromQuery] Guid? contaBancariaId, [FromQuery] Guid? importacaoId, [FromQuery] string? busca,
        [FromQuery] DateTime? de, [FromQuery] DateTime? ate, [FromServices] IQueryHandler<ListarLinhasExtratoQuery> handler, [FromQuery] int pagina = 1, [FromQuery] int tamanho = 20) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), status, contaBancariaId, importacaoId, busca, de, ate, pagina, tamanho))).ParaResposta(this);

    // "Outra conta…": contas pendentes que combinam com o tipo da linha (a pagar para saída, a receber para entrada)
    [HttpGet("linhas/{id:guid}/lancamentos")]
    public async Task<IActionResult> BuscarLancamentos(Guid id, [FromQuery] string? busca, [FromServices] IQueryHandler<BuscarLancamentosParaConciliarQuery> handler, [FromQuery] bool pagos = false) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id, busca, pagos))).ParaResposta(this);

    [HttpPost("linhas/{id:guid}/conciliar")]
    public async Task<IActionResult> Conciliar(Guid id, [FromBody] ConciliarLinhaExtratoRequest req, [FromServices] ICommandHandler<ConciliarLinhaExtratoCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id, req, UsuarioId, UsuarioNome))).ParaResposta(this);

    [HttpPost("linhas/conciliar-lote")]
    public async Task<IActionResult> ConciliarLote([FromBody] ConciliarLoteExtratoRequest req, [FromServices] ICommandHandler<ConciliarLoteExtratoCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), req, UsuarioId, UsuarioNome))).ParaResposta(this);

    [HttpPost("linhas/{id:guid}/criar-lancamento")]
    public async Task<IActionResult> CriarLancamento(Guid id, [FromBody] CriarLancamentoDoExtratoRequest req, [FromServices] ICommandHandler<CriarLancamentoDoExtratoCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id, req, UsuarioId, UsuarioNome))).ParaResposta(this);

    [HttpPost("linhas/{id:guid}/ja-lancado")]
    public async Task<IActionResult> JaLancado(Guid id, [FromBody] MarcarJaLancadoExtratoRequest req, [FromServices] ICommandHandler<MarcarLinhaExtratoJaLancadoCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id, req, UsuarioId, UsuarioNome))).ParaResposta(this);

    // Prévia do pagamento de fatura de um cartão a partir de uma saída do extrato (só leitura)
    [HttpGet("linhas/{id:guid}/fatura")]
    public async Task<IActionResult> PrevisaoDaFatura(Guid id, [FromQuery] Guid cartaoId, [FromServices] IQueryHandler<PrevisaoFaturaDoExtratoQuery> handler, [FromQuery] int? ano = null, [FromQuery] int? mes = null) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id, cartaoId, ano, mes))).ParaResposta(this);

    [HttpPost("linhas/{id:guid}/pagar-fatura")]
    public async Task<IActionResult> PagarFatura(Guid id, [FromBody] PagarFaturaDoExtratoRequest req, [FromServices] ICommandHandler<PagarFaturaDoExtratoCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id, req, UsuarioId, UsuarioNome))).ParaResposta(this);

    [HttpPost("linhas/{id:guid}/transferencia")]
    public async Task<IActionResult> Transferencia(Guid id, [FromBody] TransferenciaDoExtratoRequest req, [FromServices] ICommandHandler<RegistrarTransferenciaDoExtratoCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id, req, UsuarioId, UsuarioNome))).ParaResposta(this);

    [HttpPost("linhas/{id:guid}/ignorar")]
    public async Task<IActionResult> Ignorar(Guid id, [FromServices] ICommandHandler<IgnorarLinhaExtratoCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id, UsuarioId, UsuarioNome))).ParaResposta(this);

    [HttpPost("linhas/{id:guid}/desfazer")]
    public async Task<IActionResult> Desfazer(Guid id, [FromServices] ICommandHandler<DesfazerLinhaExtratoCommand> handler) =>
        (await handler.HandleAsync(new(await lojaAtual.ObterIdAsync(User), id))).ParaResposta(this);
}
