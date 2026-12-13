namespace LojaApi.Application.Financeiro;

// Conciliação bancária (extrato OFX): o que a API recebe no corpo. Cada pedido é uma decisão explícita do usuário.
public record ConciliarLinhaExtratoRequest(Guid LancamentoId);
public record ConciliarLoteItemRequest(Guid LinhaId, Guid LancamentoId);
public record ConciliarLoteExtratoRequest(List<ConciliarLoteItemRequest>? Itens);
public record CriarLancamentoDoExtratoRequest(Guid? CategoriaId, string? Descricao);
public record MarcarJaLancadoExtratoRequest(Guid LancamentoId);
