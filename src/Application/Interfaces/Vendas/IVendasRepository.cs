using LojaApi.Domain.Bonificacoes;
using LojaApi.Models;
using LojaApi.src.Models.Funcionarios;

namespace LojaApi.Application.Vendas;

// Acesso aos dados de Vendas (vendas, trocas, caixa, origens e relatórios) e aos dados de outros módulos que a venda toca
// (produto, serviço, plano, agendamento, cliente, funcionário). Os handlers decidem as regras; aqui só se lê e grava.
// Implementado em Infrastructure/Vendas (EF Core).
public interface IVendasRepository
{
    // ── Vendas ──
    Task<List<Venda>> ListarVendasAsync(Guid? lojaId, DateTime? de, DateTime? ate, Guid? clienteId);   // com cliente, itens e produto; mais nova primeiro
    Task<Venda?> ObterVendaCompletaAsync(Guid id);                                                    // com cliente, itens e produto
    Task<Venda?> ObterVendaComItensAsync(Guid id);
    Task<Venda?> ObterVendaParaGestaoAsync(Guid id);                                                  // com itens, INCLUSIVE se estiver excluída (rastreada)
    Task<List<Venda>> ObterVendasParaGestaoAsync(Guid lojaId, IEnumerable<Guid> ids);                 // idem, várias de uma vez, só da loja
    Task<(List<ItemVenda> Itens, int Total)> ListarItensDoProdutoNasVendasAsync(Guid lojaId, Guid produtoId, int pagina, int tamanho);   // itens não cancelados, com a venda (e os itens dela); mais nova primeiro
    Task<(List<Venda> Vendas, int Total)> ListarVendasExcluidasAsync(Guid lojaId, DateTime? de, DateTime? ate, string? busca, int pagina, int tamanho);   // excluídas ou com item cancelado, com itens
    Task<List<ProdutoParaReligar>> ListarProdutosParaReligarAsync(Guid lojaId);                       // id, nome e código de todos os produtos da loja (para religar item de venda restaurada)
    Task<bool> TemNotaFiscalAutorizadaAsync(Guid vendaId);
    Task<ComissaoFuncionario?> ObterComissaoDaVendaAsync(Guid vendaId);
    Task<List<Agendamento>> ListarAgendamentosDaVendaAsync(Guid vendaId);
    Task<int> ContarConsumosDePlanoDaVendaAsync(Guid vendaId);
    Task RemoverConsumosDePlanoDaVendaAsync(Guid vendaId);                                           // executa na hora, fora do SalvarAsync
    void Adicionar(Venda venda);
    void Adicionar(ItemVenda item);
    void Adicionar(ConsumoPlano consumo);
    void Adicionar(MovimentoEstoque movimento);
    void Adicionar(Bonificacao bonificacao);
    Task<List<Bonificacao>> ListarBonificacoesDaVendaAsync(Guid vendaId);
    Task<List<KitItem>> ListarComponentesDoKitAsync(Guid kitId);                                    // na ordem do kit, com o produto de cada item (rastreado)
    void Adicionar(ItemVendaKitComponente baixa);
    Task<List<ItemVendaKitComponente>> ListarBaixasDeKitDaVendaAsync(Guid vendaId);                 // o que cada kit da venda tirou do estoque
    void Adicionar(ComissaoFuncionario comissao);
    void Remover(Bonificacao bonificacao);
    void Remover(Venda venda);
    void Remover(ComissaoFuncionario comissao);
    void RemoverItens(IEnumerable<ItemVenda> itens);

    // ── Dados de outros módulos usados na venda e na troca (quando há loja, só o que é dela) ──
    Task<Produto?> ObterProdutoAsync(Guid id, Guid? lojaId);
    Task<ProdutoVariacao?> ObterVariacaoAsync(Guid id, Guid? lojaId);
    Task<Servico?> ObterServicoAsync(Guid id, Guid? lojaId);
    Task<Cliente?> ObterClienteAsync(Guid id, Guid? lojaId);
    Task<AssinaturaCliente?> ObterAssinaturaAsync(Guid id, Guid? lojaId);
    Task<Plano?> ObterPlanoAsync(Guid id);
    Task<int> ContarConsumosDeAssinaturaAsync(Guid assinaturaId, DateTime inicioUtc, DateTime fimUtc);
    Task<Agendamento?> ObterAgendamentoAsync(Guid id);
    Task<Profissional?> ObterFuncionarioDaLojaAsync(Guid id, Guid? lojaId);

    // ── Trocas ──
    Task<List<TrocaListaDto>> ListarTrocasAsync(Guid? lojaId);                                       // as 50 mais novas
    void Adicionar(Troca troca);
    void Adicionar(ItemTroca item);

    // ── Caixa ──
    Task<List<MovimentoCaixaDto>> ListarMovimentosCaixaAsync(Guid lojaId, DateTime? deUtc, DateTime? ateUtc);
    Task<MovimentoCaixa?> ObterMovimentoCaixaAsync(Guid id, Guid? lojaId);
    Task<ContaBancaria?> ObterContaBancariaAsync(Guid id, Guid? lojaId);
    Task<AjusteContaBancaria?> ObterAjusteDaContaAsync(Guid id);
    void Adicionar(MovimentoCaixa movimento);
    void Remover(MovimentoCaixa movimento);
    void Adicionar(AjusteContaBancaria ajuste);
    void Remover(AjusteContaBancaria ajuste);

    // ── Origens de venda ──
    Task<List<OrigemVendaResumoDto>> ListarOrigensAtivasAsync(Guid lojaId);
    Task<List<OrigemVenda>> ListarOrigensAsync(Guid lojaId);
    Task<OrigemVenda?> ObterOrigemAsync(Guid id, Guid? lojaId);
    Task<bool> OrigemComNomeExisteAsync(Guid? lojaId, string nome);
    Task<bool> OrigemEmUsoAsync(Guid id);
    Task<bool> LojaTemOrigensAsync(Guid? lojaId);
    void Adicionar(OrigemVenda origem);
    void Remover(OrigemVenda origem);

    // ── Relatórios ──
    Task<List<Venda>> ListarVendasComItensDoPeriodoAsync(Guid? lojaId, DateTime? de, DateTime? ate);
    Task<List<ItemVenda>> ListarItensVendidosAsync(Guid? lojaId, DateTime? de, DateTime? ate);       // com o produto
    Task<List<Venda>> ListarVendasEntreAsync(Guid? lojaId, DateTime deInclusivo, DateTime ateExclusivo);

    Task SalvarAsync();
}
