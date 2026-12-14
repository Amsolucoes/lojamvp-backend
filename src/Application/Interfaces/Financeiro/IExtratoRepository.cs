using LojaApi.Models;

namespace LojaApi.Application.Financeiro;

// Filtro da lista de linhas do extrato. Status nulo = todas.
public record FiltroLinhasExtrato(Guid LojaId, string? Status, Guid? ContaBancariaId, Guid? ImportacaoId, string? Busca, DateTime? De, DateTime? Ate);

// Acesso aos dados da conciliação bancária (importações e linhas do extrato OFX). Os handlers decidem as regras; aqui só se lê e grava.
// Implementado em Infrastructure/Financeiro (EF Core). Ao salvar, vale a mesma unidade de trabalho do ILancamentosRepository (uma transação só).
public interface IExtratoRepository
{
    // ── Importação ──
    Task<bool> ArquivoJaImportadoAsync(Guid lojaId, Guid contaId, string hash);
    Task<HashSet<string>> ListarChavesExistentesAsync(Guid lojaId, Guid contaId, IReadOnlyCollection<string> chaves);
    void Adicionar(ExtratoImportacao importacao);
    void Adicionar(IEnumerable<ExtratoLinha> linhas);
    Task<List<ExtratoImportacao>> ListarImportacoesAsync(Guid lojaId, Guid? contaId, int maximo);   // da mais nova para a mais antiga

    // ── Linhas ──
    Task<ExtratoLinha?> ObterLinhaAsync(Guid id, Guid lojaId);
    Task<List<ExtratoLinha>> ListarLinhasPorIdsAsync(IReadOnlyCollection<Guid> ids, Guid lojaId);
    Task<(List<ExtratoLinha> Itens, int Total)> ListarLinhasAsync(FiltroLinhasExtrato filtro, int pagina, int tamanho);   // por data (mais nova primeiro)
    Task<Dictionary<string, int>> ContarLinhasPorSituacaoAsync(FiltroLinhasExtrato filtroSemStatus);

    // ── Lançamentos (leitura para sugerir e para escolher) ──
    // Pendentes (que não vieram de cartão) e pagos que afetam o saldo, com vencimento ou pagamento perto do período (já com a folga das janelas)
    Task<List<LancamentoFinanceiro>> ListarLancamentosParaSugestaoAsync(Guid lojaId, DateTime de, DateTime ate);
    Task<List<LancamentoFinanceiro>> ListarLancamentosPorIdsAsync(IReadOnlyCollection<Guid> ids, Guid lojaId);
    Task<List<LancamentoFinanceiro>> BuscarPendentesAsync(Guid lojaId, string tipo, string? busca, DateTime? de, DateTime? ate, int maximo);
    // Já pagos (que afetam o saldo) na conta, ainda não ligados a nenhuma linha do extrato: para o "Já lançado" quando a sugestão automática não achou
    Task<List<LancamentoFinanceiro>> BuscarPagosAsync(Guid lojaId, Guid contaId, string tipo, string? busca, DateTime? de, DateTime? ate, int maximo);
    Task<HashSet<Guid>> ListarLancamentosJaLigadosAsync(IReadOnlyCollection<Guid> lancamentoIds, Guid lojaId, Guid? excetoLinhaId);

    // ── Transferências entre contas (ajustes em grupo de dois) ──
    Task<List<AjusteContaBancaria>> ListarAjustesDoGrupoAsync(Guid grupoId, Guid lojaId);     // com a conta
    Task<List<AjusteContaBancaria>> ListarAjustesDeTransferenciaAsync(Guid lojaId, IReadOnlyCollection<Guid> contaIds, DateTime de, DateTime ate);
    // Lados já ligados a uma linha do extrato: (grupo da transferência, conta da linha). Cada transferência tem um lado por conta.
    Task<HashSet<(Guid GrupoId, Guid ContaId)>> ListarLadosDeTransferenciaLigadosAsync(IReadOnlyCollection<Guid> grupoIds, Guid lojaId, Guid? excetoLinhaId);
    void Remover(IEnumerable<AjusteContaBancaria> ajustes);

    Task SalvarAsync();
}
