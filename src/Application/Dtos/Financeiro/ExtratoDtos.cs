namespace LojaApi.Application.Financeiro;

public record ImportacaoExtratoDto(Guid Id, Guid ContaBancariaId, string NomeArquivo, DateTime? PeriodoInicio, DateTime? PeriodoFim, int QtdLinhas, int QtdNovas, int QtdDuplicadas, DateTime CriadoEm, string? UsuarioNome);

public record ResultadoImportacaoExtratoDto(Guid ImportacaoId, string NomeArquivo, DateTime? PeriodoInicio, DateTime? PeriodoFim, int QtdLinhas, int QtdNovas, int QtdDuplicadas, bool ArquivoJaImportado, decimal? SaldoFinal, DateTime? DataSaldoFinal);

public record LancamentoDoExtratoDto(Guid Id, string Tipo, string Status, string Descricao, decimal Valor, DateTime Vencimento, Guid ContaBancariaId, string? ContaNome);

public record CandidatoExtratoDto(Guid LancamentoId, string Descricao, decimal Valor, DateTime Vencimento, int Pontos, string Motivo, bool ValorDiferente);

public record TransferenciaExistenteDto(Guid GrupoId, decimal Valor, DateTime Data, string? Observacao);

public record SugestaoExtratoDto(List<CandidatoExtratoDto> Candidatos, CandidatoExtratoDto? JaLancado, string? Dica, string? TextoDica, bool Ambigua,
    Guid? CartaoSugeridoId = null, string? CartaoSugeridoNome = null, TransferenciaExistenteDto? TransferenciaExistente = null);

// O que uma linha decidida fez além de lançamentos: pagou uma fatura de cartão ou registrou uma transferência
public record FaturaDaLinhaDto(Guid FaturaId, string CartaoNome, int Ano, int Mes, string Status, bool Antecipado);
public record TransferenciaDaLinhaDto(Guid GrupoId, string? OutraContaNome, decimal Valor);

public record LinhaExtratoDto(Guid Id, Guid ImportacaoId, Guid ContaBancariaId, DateTime Data, decimal Valor, string Descricao, string Tipo, string Status, string? Decisao,
    Guid? LancamentoId, LancamentoDoExtratoDto? Lancamento, SugestaoExtratoDto? Sugestao, DateTime? DecididoEm, string? DecididoPorNome,
    FaturaDaLinhaDto? Fatura = null, TransferenciaDaLinhaDto? Transferencia = null);

public record ResultadoLoteExtratoItemDto(Guid LinhaId, bool Ok, string? Erro);
