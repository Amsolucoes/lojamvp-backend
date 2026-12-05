namespace LojaApi.Application.Vendas;

// Comandos de Vendas: o que muda dados (cada um tem o seu handler em Application/Handlers/Vendas).

// Vendas
public record RegistrarVendaCommand(Guid? LojaId, CriarVendaRequest Req, bool PodeBonificar = false, Guid? UsuarioId = null);
public record ExcluirVendaCommand(Guid? LojaId, Guid Id, Guid? UsuarioId = null, string? UsuarioNome = null);
public record RestaurarVendaCommand(Guid? LojaId, Guid Id, Guid? UsuarioId = null, string? UsuarioNome = null);
public record CancelarItemVendaCommand(Guid? LojaId, Guid VendaId, Guid ItemId, Guid? UsuarioId = null, string? UsuarioNome = null);
public record RestaurarItemVendaCommand(Guid? LojaId, Guid VendaId, Guid ItemId, Guid? UsuarioId = null, string? UsuarioNome = null);
// Resolve várias vendas de uma vez (tela de excluir produto): "excluir" a venda inteira ou "cancelar-item" (os itens do ProdutoId em cada venda)
public record ResolverVendasEmLoteCommand(Guid? LojaId, string Acao, Guid? ProdutoId, List<Guid> VendaIds, Guid? UsuarioId = null, string? UsuarioNome = null);

// Trocas
public record RegistrarTrocaCommand(Guid? LojaId, CriarTrocaRequest Req);

// Caixa
public record CriarMovimentoCaixaCommand(Guid? LojaId, CriarMovimentoRequest Req);
public record EditarMovimentoCaixaCommand(Guid? LojaId, Guid Id, EditarMovimentoRequest Req);
public record ExcluirMovimentoCaixaCommand(Guid? LojaId, Guid Id);

// Origens de venda
public record CriarOrigemVendaCommand(Guid? LojaId, SalvarOrigemRequest Req);
public record AtualizarOrigemVendaCommand(Guid? LojaId, Guid Id, SalvarOrigemRequest Req);
public record ExcluirOrigemVendaCommand(Guid? LojaId, Guid Id);
public record CriarOrigensPadraoCommand(Guid? LojaId);
