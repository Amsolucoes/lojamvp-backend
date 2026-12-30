namespace LojaApi.Application.Financeiro;

// O que a API do Financeiro (lançamentos, parcelas e fixos) RECEBE (os nomes das propriedades são o JSON do corpo)
// Tags (opcional, até 10 de 30 caracteres): na criação, ausente = sem tags; na edição, ausente = não mexe e [] = limpa. Veja TagsRegras.

public record SalvarLancamentoAvulsoRequest(Guid ContaBancariaId, string Tipo, string Descricao, Guid? CategoriaId, decimal Valor, DateTime Vencimento, string? Observacao, bool JaPago = false, bool Avisar = true, string? FormaPagamento = null, List<string>? Tags = null);
public record SalvarLancamentoParceladoRequest(Guid ContaBancariaId, string Tipo, string Descricao, Guid? CategoriaId, decimal ValorParcela, int? TotalParcelas, DateTime PrimeiroVencimento, DateTime? DataFim, string? Observacao, bool JaPago = false, bool Avisar = true, string? FormaPagamento = null, List<string>? Tags = null);
public record SalvarLancamentoFixoRequest(Guid ContaBancariaId, string Tipo, string Descricao, Guid? CategoriaId, decimal Valor, int DiaVencimento, string? Observacao, DateTime? DataInicio = null, bool JaPago = false, bool Avisar = true, string? FormaPagamento = null, List<string>? Tags = null);
public record MarcarPagamentoRequest(bool Pago, bool AbsorvidaSemConta = false);
// FormaPagamento (só da conta já paga, só da linha editada): ausente/null = não mexe; "" = limpa; valor = grava (lista fechada: pix, boleto, debito, credito, dinheiro, transferencia, outro)
public record EditarLancamentoRequest(string Descricao, Guid? CategoriaId, Guid ContaBancariaId, decimal Valor, DateTime Vencimento, string? Observacao, string? FormaPagamento = null, List<string>? Tags = null);
public record ToggleAvisarRequest(bool Avisar);
public record ParcelasIdsRequest(List<Guid> Ids);
public record ParcelasPagamentoRequest(List<Guid> Ids, bool Pago);
public record ParcelasTotalRequest(int Total);
public record PagarLoteRequest(List<Guid> Ids, string Forma, Guid? ContaBancariaId, Guid? CartaoId, int Parcelas = 1, DateTime? Data = null, decimal Acrescimo = 0, List<PagarDivisaoRequest>? Divisoes = null, string? FormaPagamento = null, decimal Juros = 0, decimal Multa = 0, decimal Taxa = 0, decimal Desconto = 0);
// Acrescimo: campo antigo (juros/multa juntos), mantido para telas em cache. Juros, Multa, Taxa e Desconto são opcionais (R$); o desconto reduz o valor pago.
public record PagarDivisaoRequest(Guid? ContaBancariaId, decimal Valor);
