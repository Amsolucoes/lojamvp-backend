namespace LojaApi.Application.Financeiro;

// Conciliação bancária (extrato OFX): o que a API recebe no corpo. Cada pedido é uma decisão explícita do usuário.
public record ConciliarLinhaExtratoRequest(Guid LancamentoId);
public record ConciliarLoteItemRequest(Guid LinhaId, Guid LancamentoId);
public record ConciliarLoteExtratoRequest(List<ConciliarLoteItemRequest>? Itens);
public record CriarLancamentoDoExtratoRequest(Guid? CategoriaId, string? Descricao, DateTime? Data = null);
public record MarcarJaLancadoExtratoRequest(Guid LancamentoId);

// Pagamento de fatura de cartão a partir de uma saída do extrato. Modo: total | parcial | parcelado | antecipado. O valor pago é o da linha do extrato.
// No parcelado, o valor da linha é a ENTRADA e o resto vira parcelas.
public record PagarFaturaDoExtratoRequest(Guid CartaoId, int Ano, int Mes, string? Modo, int? TotalParcelas = null, DateTime? PrimeiraParcela = null);
// Transferência entre contas suas: a outra conta, e (opcional) o grupo de uma transferência que já foi registrada (só liga a linha, sem mexer nos saldos)
public record TransferenciaDoExtratoRequest(Guid ContaOutraId, Guid? TransferenciaGrupoId = null);
