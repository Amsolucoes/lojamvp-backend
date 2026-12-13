namespace LojaApi.Application.Financeiro;

public record ImportacaoExtratoDto(Guid Id, Guid ContaBancariaId, string NomeArquivo, DateTime? PeriodoInicio, DateTime? PeriodoFim, int QtdLinhas, int QtdNovas, int QtdDuplicadas, DateTime CriadoEm, string? UsuarioNome);

public record ResultadoImportacaoExtratoDto(Guid ImportacaoId, string NomeArquivo, DateTime? PeriodoInicio, DateTime? PeriodoFim, int QtdLinhas, int QtdNovas, int QtdDuplicadas, bool ArquivoJaImportado, decimal? SaldoFinal, DateTime? DataSaldoFinal);

public record LancamentoDoExtratoDto(Guid Id, string Tipo, string Status, string Descricao, decimal Valor, DateTime Vencimento, Guid ContaBancariaId, string? ContaNome);

public record CandidatoExtratoDto(Guid LancamentoId, string Descricao, decimal Valor, DateTime Vencimento, int Pontos, string Motivo, bool ValorDiferente);

public record SugestaoExtratoDto(List<CandidatoExtratoDto> Candidatos, CandidatoExtratoDto? JaLancado, string? Dica, string? TextoDica, bool Ambigua);

public record LinhaExtratoDto(Guid Id, Guid ImportacaoId, Guid ContaBancariaId, DateTime Data, decimal Valor, string Descricao, string Tipo, string Status, string? Decisao,
    Guid? LancamentoId, LancamentoDoExtratoDto? Lancamento, SugestaoExtratoDto? Sugestao, DateTime? DecididoEm, string? DecididoPorNome);

public record ResultadoLoteExtratoItemDto(Guid LinhaId, bool Ok, string? Erro);
