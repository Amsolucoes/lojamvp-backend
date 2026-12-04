using LojaApi.Application.Vendas;
using LojaApi.Data;
using LojaApi.Domain.Bonificacoes;
using LojaApi.Models;
using LojaApi.src.Models.Funcionarios;
using Microsoft.EntityFrameworkCore;

namespace LojaApi.Infrastructure.Vendas;

// Acesso aos dados de Vendas (EF Core). Só lê e grava; as regras ficam nos handlers.
// Nas buscas "(id, lojaId)": com loja, só devolve o que é dela; sem loja (usuário sem vínculo), não filtra — igual ao comportamento antigo.
public class VendasRepository(AppDbContext db) : IVendasRepository
{
    // ── Vendas ──

    public async Task<List<Venda>> ListarVendasAsync(Guid? lojaId, DateTime? de, DateTime? ate, Guid? clienteId)
    {
        var q = db.Vendas
            .Include(v => v.Cliente)
            .Include(v => v.Itens).ThenInclude(i => i.Produto)
            .AsQueryable();

        if (lojaId.HasValue) q = q.Where(v => v.LojaId == lojaId);
        if (de.HasValue) q = q.Where(v => v.CriadaEm >= de.Value);
        if (ate.HasValue) q = q.Where(v => v.CriadaEm <= ate.Value.AddDays(1));
        if (clienteId.HasValue) q = q.Where(v => v.ClienteId == clienteId);

        return await q.OrderByDescending(v => v.CriadaEm).ToListAsync();
    }

    public Task<Venda?> ObterVendaCompletaAsync(Guid id) =>
        db.Vendas
            .Include(v => v.Cliente)
            .Include(v => v.Itens).ThenInclude(i => i.Produto)
            .FirstOrDefaultAsync(v => v.Id == id);

    public Task<Venda?> ObterVendaComItensAsync(Guid id) =>
        db.Vendas.Include(v => v.Itens).FirstOrDefaultAsync(v => v.Id == id);

    // Gestão da venda (excluir/restaurar/cancelar item): enxerga também a excluída e os itens dela
    public Task<Venda?> ObterVendaParaGestaoAsync(Guid id) =>
        db.Vendas.IgnoreQueryFilters().Include(v => v.Itens).FirstOrDefaultAsync(v => v.Id == id);

    public Task<List<Venda>> ObterVendasParaGestaoAsync(Guid lojaId, IEnumerable<Guid> ids)
    {
        var lista = ids.Distinct().ToList();
        return db.Vendas.IgnoreQueryFilters().Include(v => v.Itens).Where(v => v.LojaId == lojaId && lista.Contains(v.Id)).ToListAsync();
    }

    // Itens do produto (ou do kit que baixou o produto) ainda não cancelados, nas vendas ativas da loja
    public async Task<(List<ItemVenda> Itens, int Total)> ListarItensDoProdutoNasVendasAsync(Guid lojaId, Guid produtoId, int pagina, int tamanho)
    {
        var q = db.ItensVenda.Where(i => i.Venda.LojaId == lojaId && !i.Cancelado
            && (i.ProdutoId == produtoId || db.ItensVendaKitComponentes.Any(c => c.ItemVendaId == i.Id && c.ProdutoId == produtoId)));

        var total = await q.CountAsync();
        var itens = await q.OrderByDescending(i => i.Venda.CriadaEm).ThenBy(i => i.Id)
            .Skip((pagina - 1) * tamanho).Take(tamanho)
            .Include(i => i.Venda).ThenInclude(v => v.Cliente)
            .Include(i => i.Venda).ThenInclude(v => v.Itens)
            .AsNoTrackingWithIdentityResolution()   // a venda traz os itens dela, que apontam de volta para a venda
            .ToListAsync();
        return (itens, total);
    }

    // Excluídas, ou com algum item cancelado. A busca olha o nome, o código de barras e a descrição do produto (e o começo do código da venda).
    public async Task<(List<Venda> Vendas, int Total)> ListarVendasExcluidasAsync(Guid lojaId, DateTime? de, DateTime? ate, string? busca, int pagina, int tamanho)
    {
        var q = db.Vendas.IgnoreQueryFilters().Where(v => v.LojaId == lojaId && (v.Excluida || v.Itens.Any(i => i.Cancelado)));
        if (de.HasValue) q = q.Where(v => v.CriadaEm >= DateTime.SpecifyKind(de.Value.Date, DateTimeKind.Utc));
        if (ate.HasValue) q = q.Where(v => v.CriadaEm < DateTime.SpecifyKind(ate.Value.Date.AddDays(1), DateTimeKind.Utc));

        if (!string.IsNullOrWhiteSpace(busca))
        {
            var padrao = $"%{busca.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            q = q.Where(v => v.Itens.Any(i =>
                EF.Functions.ILike(i.NomeProduto, padrao)
                || (i.CodigoBarras != null && EF.Functions.ILike(i.CodigoBarras, padrao))
                || (i.Produto != null && (EF.Functions.ILike(i.Produto.Nome, padrao)
                    || (i.Produto.CodigoBarras != null && EF.Functions.ILike(i.Produto.CodigoBarras, padrao))
                    || (i.Produto.Descricao != null && EF.Functions.ILike(i.Produto.Descricao, padrao)))))
                || EF.Functions.ILike(v.Id.ToString(), padrao));
        }

        var total = await q.CountAsync();
        var vendas = await q.OrderByDescending(v => v.ExcluidaEm ?? v.CriadaEm).ThenBy(v => v.Id)
            .Skip((pagina - 1) * tamanho).Take(tamanho)
            .Include(v => v.Itens)
            .AsNoTracking()
            .ToListAsync();
        return (vendas, total);
    }

    public Task<List<ProdutoParaReligar>> ListarProdutosParaReligarAsync(Guid lojaId) =>
        db.Produtos.Where(p => p.LojaId == lojaId).Select(p => new ProdutoParaReligar(p.Id, p.Nome, p.CodigoBarras)).ToListAsync();

    public Task<bool> TemNotaFiscalAutorizadaAsync(Guid vendaId) =>
        db.EmissoesFiscais.AnyAsync(e => e.VendaId == vendaId && e.Status == "autorizada");

    public Task<ComissaoFuncionario?> ObterComissaoDaVendaAsync(Guid vendaId) =>
        db.ComissoesFuncionario.FirstOrDefaultAsync(c => c.OrigemTipo == "venda" && c.OrigemId == vendaId);

    public Task<List<Agendamento>> ListarAgendamentosDaVendaAsync(Guid vendaId) =>
        db.Agendamentos.Where(a => a.VendaId == vendaId).ToListAsync();

    public Task<int> ContarConsumosDePlanoDaVendaAsync(Guid vendaId) => db.ConsumosPlano.CountAsync(c => c.VendaId == vendaId);

    public Task RemoverConsumosDePlanoDaVendaAsync(Guid vendaId) =>
        db.ConsumosPlano.Where(c => c.VendaId == vendaId).ExecuteDeleteAsync();

    public void Adicionar(Venda venda) => db.Vendas.Add(venda);
    public void Adicionar(ItemVenda item) => db.ItensVenda.Add(item);
    public void Adicionar(Bonificacao bonificacao) => db.Bonificacoes.Add(bonificacao);
    public Task<List<Bonificacao>> ListarBonificacoesDaVendaAsync(Guid vendaId) => db.Bonificacoes.Where(b => b.VendaId == vendaId).ToListAsync();
    public void Adicionar(ConsumoPlano consumo) => db.ConsumosPlano.Add(consumo);
    public void Adicionar(MovimentoEstoque movimento) => db.Movimentos.Add(movimento);
    public void Adicionar(ComissaoFuncionario comissao) => db.ComissoesFuncionario.Add(comissao);
    public void Remover(Bonificacao bonificacao) => db.Bonificacoes.Remove(bonificacao);
    public void Remover(Venda venda) => db.Vendas.Remove(venda);
    public void Remover(ComissaoFuncionario comissao) => db.ComissoesFuncionario.Remove(comissao);
    public void RemoverItens(IEnumerable<ItemVenda> itens) => db.ItensVenda.RemoveRange(itens);

    // ── Dados de outros módulos ──

    public Task<Produto?> ObterProdutoAsync(Guid id, Guid? lojaId) =>
        db.Produtos.FirstOrDefaultAsync(p => p.Id == id && (lojaId == null || p.LojaId == lojaId));

    public Task<List<KitItem>> ListarComponentesDoKitAsync(Guid kitId) =>
        db.KitItens.Include(k => k.Componente).ThenInclude(p => p.Variacoes).Where(k => k.KitId == kitId).OrderBy(k => k.Ordem).ToListAsync();

    public void Adicionar(ItemVendaKitComponente baixa) => db.ItensVendaKitComponentes.Add(baixa);

    public Task<List<ItemVendaKitComponente>> ListarBaixasDeKitDaVendaAsync(Guid vendaId) =>
        db.ItensVendaKitComponentes.IgnoreQueryFilters().Where(c => c.ItemVenda.VendaId == vendaId).ToListAsync();

    public Task<ProdutoVariacao?> ObterVariacaoAsync(Guid id, Guid? lojaId) =>
        db.ProdutoVariacoes.FirstOrDefaultAsync(v => v.Id == id && (lojaId == null || v.Produto.LojaId == lojaId));

    public Task<Servico?> ObterServicoAsync(Guid id, Guid? lojaId) =>
        db.Servicos.FirstOrDefaultAsync(s => s.Id == id && (lojaId == null || s.LojaId == lojaId));

    public Task<Cliente?> ObterClienteAsync(Guid id, Guid? lojaId) =>
        db.Clientes.FirstOrDefaultAsync(c => c.Id == id && (lojaId == null || c.LojaId == lojaId));

    // A assinatura sempre foi buscada pela loja (mesmo nula: nesse caso não acha nada)
    public Task<AssinaturaCliente?> ObterAssinaturaAsync(Guid id, Guid? lojaId) =>
        db.AssinaturasCliente.FirstOrDefaultAsync(a => a.Id == id && a.LojaId == lojaId);

    public Task<Plano?> ObterPlanoAsync(Guid id) => db.Planos.FirstOrDefaultAsync(p => p.Id == id);

    public Task<int> ContarConsumosDeAssinaturaAsync(Guid assinaturaId, DateTime inicioUtc, DateTime fimUtc) =>
        db.ConsumosPlano.CountAsync(c => c.AssinaturaId == assinaturaId && c.CriadoEm >= inicioUtc && c.CriadoEm < fimUtc);

    public Task<Agendamento?> ObterAgendamentoAsync(Guid id) => db.Agendamentos.FirstOrDefaultAsync(a => a.Id == id);

    // O funcionário sempre foi buscado pela loja (mesmo nula)
    public Task<Profissional?> ObterFuncionarioDaLojaAsync(Guid id, Guid? lojaId) =>
        db.Profissionais.FirstOrDefaultAsync(p => p.Id == id && p.LojaId == lojaId);

    // ── Trocas ──

    public Task<List<TrocaListaDto>> ListarTrocasAsync(Guid? lojaId)
    {
        var q = db.Trocas.AsQueryable();
        if (lojaId.HasValue) q = q.Where(t => t.LojaId == lojaId);

        return q.OrderByDescending(t => t.CriadaEm).Take(50)
            .Select(t => new TrocaListaDto(
                t.Id, t.ClienteId, t.Cliente.Nome, t.TotalDevolvido, t.TotalNovo, t.Diferenca,
                t.CreditoGerado, t.FormaPagamento, t.CriadaEm,
                t.Itens.Select(i => new TrocaItemDto(i.NomeProduto, i.Quantidade, i.PrecoUnitario, i.Tipo, i.VoltaEstoque)).ToList()))
            .ToListAsync();
    }

    public void Adicionar(Troca troca) => db.Trocas.Add(troca);
    public void Adicionar(ItemTroca item) => db.ItensTroca.Add(item);

    // ── Caixa ──

    public Task<List<MovimentoCaixaDto>> ListarMovimentosCaixaAsync(Guid lojaId, DateTime? deUtc, DateTime? ateUtc)
    {
        var q = db.MovimentosCaixa.Where(m => m.LojaId == lojaId);
        if (deUtc.HasValue) q = q.Where(m => m.Data >= deUtc.Value);
        if (ateUtc.HasValue) q = q.Where(m => m.Data <= ateUtc.Value);

        return q.OrderByDescending(m => m.Data).ThenByDescending(m => m.CriadoEm)
            .Select(m => new MovimentoCaixaDto(
                m.Id, m.Tipo, m.Valor, m.Data, m.OrigemVendaId, m.OrigemNome, m.Observacao, m.ContaBancariaId, m.CriadoEm))
            .ToListAsync();
    }

    public Task<MovimentoCaixa?> ObterMovimentoCaixaAsync(Guid id, Guid? lojaId) =>
        db.MovimentosCaixa.FirstOrDefaultAsync(m => m.Id == id && m.LojaId == lojaId);

    public Task<ContaBancaria?> ObterContaBancariaAsync(Guid id, Guid? lojaId) =>
        db.ContasBancarias.FirstOrDefaultAsync(c => c.Id == id && c.LojaId == lojaId);

    public Task<AjusteContaBancaria?> ObterAjusteDaContaAsync(Guid id) =>
        db.AjustesContaBancaria.FirstOrDefaultAsync(a => a.Id == id);

    public void Adicionar(MovimentoCaixa movimento) => db.MovimentosCaixa.Add(movimento);
    public void Remover(MovimentoCaixa movimento) => db.MovimentosCaixa.Remove(movimento);
    public void Adicionar(AjusteContaBancaria ajuste) => db.AjustesContaBancaria.Add(ajuste);
    public void Remover(AjusteContaBancaria ajuste) => db.AjustesContaBancaria.Remove(ajuste);

    // ── Origens de venda ──

    public Task<List<OrigemVendaResumoDto>> ListarOrigensAtivasAsync(Guid lojaId) =>
        db.OrigensVenda
            .Where(o => o.LojaId == lojaId && o.Ativa)
            .OrderBy(o => o.Ordem).ThenBy(o => o.Nome)
            .Select(o => new OrigemVendaResumoDto(o.Id, o.Nome, o.Ordem))
            .ToListAsync();

    public Task<List<OrigemVenda>> ListarOrigensAsync(Guid lojaId) =>
        db.OrigensVenda
            .Where(o => o.LojaId == lojaId)
            .OrderBy(o => o.Ordem).ThenBy(o => o.Nome)
            .ToListAsync();

    public Task<OrigemVenda?> ObterOrigemAsync(Guid id, Guid? lojaId) =>
        db.OrigensVenda.FirstOrDefaultAsync(o => o.Id == id && o.LojaId == lojaId);

    public Task<bool> OrigemComNomeExisteAsync(Guid? lojaId, string nome) =>
        db.OrigensVenda.AnyAsync(o => o.LojaId == lojaId && o.Nome == nome);

    public Task<bool> OrigemEmUsoAsync(Guid id) => db.Vendas.AnyAsync(v => v.OrigemVendaId == id);

    public Task<bool> LojaTemOrigensAsync(Guid? lojaId) => db.OrigensVenda.AnyAsync(o => o.LojaId == lojaId);

    public void Adicionar(OrigemVenda origem) => db.OrigensVenda.Add(origem);
    public void Remover(OrigemVenda origem) => db.OrigensVenda.Remove(origem);

    // ── Relatórios ──

    public async Task<List<Venda>> ListarVendasComItensDoPeriodoAsync(Guid? lojaId, DateTime? de, DateTime? ate)
    {
        var q = db.Vendas.AsQueryable();
        if (lojaId.HasValue) q = q.Where(v => v.LojaId == lojaId);
        if (de.HasValue) q = q.Where(v => v.CriadaEm >= de.Value);
        if (ate.HasValue) q = q.Where(v => v.CriadaEm <= ate.Value.AddDays(1));

        return await q.Include(v => v.Itens).ToListAsync();
    }

    public async Task<List<ItemVenda>> ListarItensVendidosAsync(Guid? lojaId, DateTime? de, DateTime? ate)
    {
        var q = db.Vendas.AsQueryable();
        if (lojaId.HasValue) q = q.Where(v => v.LojaId == lojaId);
        if (de.HasValue) q = q.Where(v => v.CriadaEm >= de.Value);
        if (ate.HasValue) q = q.Where(v => v.CriadaEm <= ate.Value.AddDays(1));

        return await q
            .Include(v => v.Itens).ThenInclude(i => i.Produto)
            .SelectMany(v => v.Itens)
            .Where(i => !i.Cancelado)
            .ToListAsync();
    }

    public async Task<List<Venda>> ListarVendasEntreAsync(Guid? lojaId, DateTime deInclusivo, DateTime ateExclusivo)
    {
        var q = db.Vendas.Where(v => v.CriadaEm >= deInclusivo && v.CriadaEm < ateExclusivo);
        if (lojaId.HasValue) q = q.Where(v => v.LojaId == lojaId);
        return await q.ToListAsync();
    }

    public Task SalvarAsync() => db.SaveChangesAsync();
}
