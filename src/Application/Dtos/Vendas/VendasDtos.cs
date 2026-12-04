namespace LojaApi.Application.Vendas;

// O que Vendas DEVOLVE (os nomes das propriedades viram o JSON da API)

public record ItemVendaDto(
    Guid Id, Guid? ProdutoId, string NomeProduto,
    decimal Quantidade, decimal PrecoUnitario, decimal Subtotal,
    Guid? ServicoId = null,
    bool Bonificacao = false,
    bool Cancelado = false,
    DateTime? CanceladoEm = null,
    string? CanceladoPorNome = null,
    string? CodigoBarras = null
);

public record VendaDto(
    Guid Id,
    Guid? ClienteId, string? NomeCliente,
    decimal Total, decimal Desconto, decimal TotalFinal,
    string FormaPagamento, string? FormasPagamento,
    decimal? Troco,
    DateTime CriadaEm,
    List<ItemVendaDto> Itens,
    string? OrigemNome,
    decimal? CreditoUsado = null,
    Guid? FuncionarioId = null,
    string? NomeFuncionario = null,
    decimal? ValorCarteira = null
);

public record ProdutoRankingDto(
    Guid Id, string Nome, string Categoria,
    decimal QtdVendida, decimal Receita, decimal LucroEstimado
);

public record FluxoDiaDto(string Data, int QtdVendas, decimal Entradas, decimal Descontos);
public record FluxoMesDto(int Mes, string NomeMes, int QtdVendas, decimal Entradas, decimal Descontos);

public record ResumoVendasDto(
    decimal TotalVendido, decimal TotalDescontos,
    decimal TicketMedio, decimal TotalItensVendidos,
    int TotalVendas
);

// Lista de origens ativas (só estes campos)
public record OrigemVendaResumoDto(Guid Id, string Nome, int Ordem);

// Linha da lista de movimentos de caixa
public record MovimentoCaixaDto(
    Guid Id, string Tipo, decimal Valor, DateTime Data, Guid? OrigemVendaId, string? OrigemNome,
    string? Observacao, Guid? ContaBancariaId, DateTime CriadoEm);

// Lista de trocas
public record TrocaItemDto(string NomeProduto, int Quantidade, decimal PrecoUnitario, string Tipo, bool VoltaEstoque);

public record TrocaListaDto(
    Guid Id, Guid ClienteId, string NomeCliente, decimal TotalDevolvido, decimal TotalNovo, decimal Diferenca,
    decimal CreditoGerado, string? FormaPagamento, DateTime CriadaEm, List<TrocaItemDto> Itens);

// ── Vendas que têm um produto (tela de excluir produto) ──
public record VendaDoProdutoDto(
    Guid VendaId, DateTime CriadaEm, string? NomeCliente, string FormaPagamento, decimal TotalFinal,
    Guid ItemId, string NomeProduto, decimal Quantidade, decimal PrecoUnitario, decimal Subtotal,
    int ItensAtivos, bool PodeCancelarItem, string? MotivoNaoCancelaItem);

public record PaginaDeVendasDoProduto(List<VendaDoProdutoDto> Itens, int Total, int Pagina, int Tamanho);   // Total = quantas vendas têm o produto

// Resultado de resolver várias vendas de uma vez (uma linha por venda)
public record ResultadoDaVendaEmLote(Guid VendaId, bool Sucesso, string Mensagem);

// ── Vendas excluídas e itens cancelados (Fluxo de Caixa → Vendas excluídas) ──
public record ItemExcluidoDto(
    Guid Id, Guid? ProdutoId, string NomeProduto, string? CodigoBarras,
    decimal Quantidade, decimal PrecoUnitario, decimal Subtotal, bool EhServico,
    bool Cancelado, DateTime? CanceladoEm, string? CanceladoPorNome,
    bool ProdutoExiste, bool PodeRestaurar, string? MotivoNaoRestaura);

public record VendaExcluidaDto(
    Guid Id, string Situacao,                       // "excluida" | "item_cancelado"
    DateTime CriadaEm, string? NomeCliente,
    decimal Total, decimal Desconto, decimal TotalFinal,
    string FormaPagamento, string? FormasPagamento,
    DateTime? ExcluidaEm, string? ExcluidaPorNome,
    bool PodeRestaurar, string? MotivoNaoRestaura,
    List<ItemExcluidoDto> Itens);

public record PaginaDeVendasExcluidas(List<VendaExcluidaDto> Itens, int Total, int Pagina, int Tamanho);

// Produto (por id, nome e código) para religar o item de uma venda restaurada a um produto recriado
public record ProdutoParaReligar(Guid Id, string Nome, string? CodigoBarras);
