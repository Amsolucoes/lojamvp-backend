namespace LojaApi.Application.Financeiro;

// O que a API do Financeiro (cartões de crédito) RECEBE (os nomes das propriedades são o JSON do corpo)

// Cor (opcional, "#RRGGBB"): campo ausente = não mexe (no PUT) / automática (no POST); null ou "" = limpa; valor inválido = 400. É um JsonElement para distinguir ausente de null.
public record SalvarCartaoRequest(string Nome, decimal Limite, int DiaFechamento, int DiaVencimento, Guid ContaBancariaId, decimal TaxaJurosMensal = 0, string? Bandeira = null, System.Text.Json.JsonElement Cor = default);
public record SalvarLancamentoCartaoRequest(string Descricao, decimal Valor, DateTime DataCompra, Guid? CategoriaId, string? Observacao = null, List<string>? Tags = null);
public record CompraParceladaCartaoRequest(string Descricao, decimal ValorParcela, int TotalParcelas, DateTime DataCompra, Guid? CategoriaId, string? Observacao = null, List<string>? Tags = null);
public record CartaoFixoRequest(string Descricao, decimal Valor, Guid? CategoriaId, string? Observacao = null, int DiaCompra = 1, List<string>? Tags = null);
// Tags (opcional, mesmas regras dos lançamentos; veja TagsRegras): na criação, ausente = sem tags; na edição, ausente = não mexe e [] = limpa.
public record EditarLancamentoCartaoRequest(string Descricao, decimal Valor, DateTime DataCompra, Guid? CategoriaId, string? Observacao = null, List<string>? Tags = null);
