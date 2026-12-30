namespace LojaApi.Application.Financeiro;

// O que a API do Financeiro (faturas do cartão) RECEBE (os nomes das propriedades são o JSON do corpo)

// Juros: só no modo "total"; vira um lançamento de saída à parte (categoria "Juros"), já pago, na conta e na data do pagamento. Nos outros modos > 0 é recusado.
public record PagarFaturaRequest(string Modo, decimal? ValorPago, int? TotalParcelas, decimal? ValorEntrada, DateTime? PrimeiraParcela, Guid? ContaBancariaId = null, DateTime? DataPagamento = null, bool NaoAfetaSaldo = false, decimal Juros = 0);
public record AntecipadoFaturaRequest(decimal Valor, DateTime Data, Guid ContaBancariaId, string? Observacao);
public record ParcelarSaldoRotativoRequest(int TotalParcelas, decimal ValorParcela, DateTime PrimeiraParcela);
