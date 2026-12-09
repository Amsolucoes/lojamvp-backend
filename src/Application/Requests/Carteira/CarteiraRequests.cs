namespace LojaApi.Application.Carteira;

// VendasIds (opcional): as compras em aberto que o cliente está pagando. Sem a lista, o valor abate as compras mais antigas primeiro.
public record ReceberCarteiraRequest(decimal Valor, string FormaPagamento, DateTime? Data, string? Observacao, Guid? ContaBancariaId, Guid[]? VendasIds = null);

public record DefinirLimiteCarteiraRequest(decimal? Limite);
