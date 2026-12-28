using LojaApi.Domain.Financeiro;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// Movimentações da conta: os ajustes gravados nela (entradas e saídas manuais, ajustes de saldo e as pontas das transferências),
// da mais recente para a mais antiga. Não inclui pagamentos/recebimentos de lançamentos nem saldo corrente.
public class ListarMovimentacoesDaContaQueryHandler(IFinanceiroRepository repositorio) : IQueryHandler<ListarMovimentacoesDaContaQuery>
{
    public async Task<Resultado<object>> HandleAsync(ListarMovimentacoesDaContaQuery query)
    {
        var (lojaIdOuNulo, contaId, pagina, porPagina) = query;
        if (lojaIdOuNulo is not { } lojaId) return Resultado.NaoEncontrado();
        if (await repositorio.ObterContaAsync(contaId, lojaId) is null) return Resultado.NaoEncontrado();

        var (pag, tamanho) = FinanceiroRegras.PaginarMovimentacoes(pagina, porPagina);
        var (total, ajustes) = await repositorio.ListarAjustesDaContaAsync(lojaId, contaId, pag, tamanho);

        return Resultado.Ok(new MovimentacoesDaContaDto(total, ajustes
            .Select(a => new MovimentacaoDaContaDto(a.Id, a.CriadoEm, a.Tipo, FinanceiroRegras.ValorComSinalDaMovimentacao(a.Tipo, a.Valor), a.Observacao, a.TransferenciaGrupoId != null))
            .ToList()));
    }
}
