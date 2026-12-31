using LojaApi.Models;

namespace LojaApi.Application.Financeiro;

// Acesso aos dados dos lançamentos financeiros (avulsos, parcelados e fixos). Os handlers decidem as regras; aqui só se lê e grava.
// Implementado em Infrastructure/Financeiro (EF Core). Ao salvar, vale a mesma unidade de trabalho do IFinanceiroRepository.
public interface ILancamentosRepository
{
    // ── Leituras prontas para a API ──
    Task<List<LancamentoAReceberDto>> ListarAReceberAsync(Guid lojaId, DateTime? de, DateTime? ate, bool pelaDataDoPagamento = false);   // com a opção, traz também as com pago_em no período (o handler filtra pela regra)
    Task<List<MensalidadeDePlanoDto>> ListarMensalidadesDePlanosAsync(Guid lojaId, DateTime? de, DateTime? ate, bool pelaDataDoPagamento = false);
    Task<List<LancamentoListadoDto>> ListarPorTipoAsync(Guid lojaId, string tipo, DateTime? inicio, DateTime? fim);   // por vencimento; [inicio, fim) se informado
    Task<List<string>> ListarTagsMaisUsadasAsync(Guid lojaId, int maximo);                          // tags distintas dos lançamentos e das compras de cartão da loja, as mais usadas primeiro (empate: ordem alfabética)
    Task<List<string>> ListarDescricoesRecentesAsync(Guid lojaId, string tipo);                     // distintas, da mais nova, até 50

    // ── Lançamentos ──
    Task<LancamentoFinanceiro?> ObterAsync(Guid id, Guid lojaId);
    Task<List<LancamentoFinanceiro>> ListarGrupoAsync(Guid grupoId, Guid lojaId);                    // por número da parcela e vencimento
    Task<List<LancamentoFinanceiro>> ListarPendentesParaPagarEmLoteAsync(List<Guid> ids, Guid lojaId); // a pagar, pendentes e que não vieram de cartão
    Task<List<LancamentoFinanceiro>> ListarPendentesDoGrupoAsync(Guid grupoId, Guid lojaId, DateTime? aPartirDe);
    Task<List<LancamentoFinanceiro>> ListarPendentesDoFixoAsync(Guid fixoId, Guid lojaId, DateTime aPartirDe);
    Task<LancamentoFinanceiro?> ObterPrimeiraOcorrenciaDoFixoAsync(Guid fixoId);
    Task<List<LancamentoFinanceiro>> ListarTodosDoFixoAsync(Guid fixoId, Guid lojaId);              // todas as ocorrências, qualquer status
    void Adicionar(LancamentoFinanceiro lancamento);
    void Adicionar(IEnumerable<LancamentoFinanceiro> lancamentos);
    void Remover(LancamentoFinanceiro lancamento);
    void Remover(IEnumerable<LancamentoFinanceiro> lancamentos);

    // ── Fixos ──
    Task<LancamentoFixo?> ObterFixoAsync(Guid id, Guid lojaId);
    void Adicionar(LancamentoFixo fixo);

    // ── Cartão (pagamento em lote no cartão) ──
    Task<CartaoCredito?> ObterCartaoAsync(Guid id, Guid lojaId);
    void Adicionar(LancamentoCartao compra);

    Task SalvarAsync();
}

// Gera e limpa as ocorrências mensais de um lançamento fixo (hoje o FinanceiroService; ver Infrastructure/Financeiro).
public interface IGeradorDeLancamentosFixos
{
    Task GerarLoteAsync(LancamentoFixo fixo, DateTime desde);
    Task LimparFuturosAsync(Guid lancamentoFixoId);
}
