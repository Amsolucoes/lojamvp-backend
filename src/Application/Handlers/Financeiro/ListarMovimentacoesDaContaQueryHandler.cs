using LojaApi.Domain.Financeiro;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// Movimentações da conta: o que compõe o saldo dela, da mais recente para a mais antiga: os ajustes (entradas e saídas manuais, ajustes de saldo e as pontas das transferências),
// os lançamentos pagos (despesa = saída, receita = entrada, juros da fatura inclusive), as faturas de cartão pagas por ela e os pagamentos antecipados.
// Filtro opcional por mês (ano + mês juntos, em UTC) e os totais de entradas e saídas do filtro inteiro. Não tem saldo corrente.
public class ListarMovimentacoesDaContaQueryHandler(IFinanceiroRepository repositorio) : IQueryHandler<ListarMovimentacoesDaContaQuery>
{
    public async Task<Resultado<object>> HandleAsync(ListarMovimentacoesDaContaQuery query)
    {
        var (lojaIdOuNulo, contaId, pagina, porPagina, ano, mes) = query;
        if (lojaIdOuNulo is not { } lojaId) return Resultado.NaoEncontrado();

        var (erroPeriodo, inicio, fim) = FinanceiroRegras.PeriodoDasMovimentacoes(ano, mes);
        if (erroPeriodo != null) return Resultado.Invalido(erroPeriodo);

        if (await repositorio.ObterContaAsync(contaId, lojaId) is null) return Resultado.NaoEncontrado();

        var (pag, tamanho) = FinanceiroRegras.PaginarMovimentacoes(pagina, porPagina);
        var resultado = await repositorio.ListarMovimentacoesDaContaAsync(lojaId, contaId, inicio, fim, pag, tamanho);

        return Resultado.Ok(new MovimentacoesDaContaDto(resultado.Total, resultado.Itens
            .Select(a => new MovimentacaoDaContaDto(a.Id, a.Data, a.Tipo, a.Valor, a.Descricao, a.Transferencia, a.Origem))
            .ToList(), resultado.TotalEntradas, resultado.TotalSaidas));
    }
}
