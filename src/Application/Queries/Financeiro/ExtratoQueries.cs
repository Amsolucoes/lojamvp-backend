namespace LojaApi.Application.Financeiro;

// Consultas da conciliação bancária (só leem).

public record ListarImportacoesExtratoQuery(Guid? LojaId, Guid? ContaBancariaId);
public record ListarLinhasExtratoQuery(Guid? LojaId, string? Status, Guid? ContaBancariaId, Guid? ImportacaoId, string? Busca, DateTime? De, DateTime? Ate, int Pagina, int Tamanho);
public record BuscarLancamentosParaConciliarQuery(Guid? LojaId, Guid LinhaId, string? Busca, bool Pagos = false);
public record PrevisaoFaturaDoExtratoQuery(Guid? LojaId, Guid LinhaId, Guid CartaoId, int? Ano, int? Mes);
