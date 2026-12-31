using LojaApi.Domain.Financeiro;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// Contas a Receber: lançamentos a receber e mensalidades dos planos de clientes, juntos e ordenados pelo vencimento.
// Com PelaDataDoPagamento, a conta paga entra no período pelo dia do pagamento (e a pendente pelo vencimento); a lista é ordenada pelo dia exibido.
public class ReceberUnificadoQueryHandler(ILancamentosRepository repositorio) : IQueryHandler<ReceberUnificadoQuery>
{
    public async Task<Resultado<object>> HandleAsync(ReceberUnificadoQuery query)
    {
        var (lojaIdOuNulo, de, ate, pela) = query;
        if (lojaIdOuNulo is not { } lojaId) return Resultado.Ok(Array.Empty<object>());

        var lancamentos = await repositorio.ListarAReceberAsync(lojaId, de, ate, pela);
        var mensalidades = await repositorio.ListarMensalidadesDePlanosAsync(lojaId, de, ate, pela);

        if (pela)
        {
            var inicio = de.HasValue ? DateTime.SpecifyKind(de.Value.Date, DateTimeKind.Utc) : DateTime.MinValue;
            var fim = ate.HasValue ? DateTime.SpecifyKind(ate.Value.Date, DateTimeKind.Utc).AddDays(1) : DateTime.MaxValue;
            lancamentos = lancamentos.Where(l => ContasAPagarRegras.EntraNoPeriodo(true, l.Status, l.Vencimento, l.PagoEm, inicio, fim)).ToList();
            mensalidades = mensalidades.Where(m => ContasAPagarRegras.EntraNoPeriodo(true, m.Status, m.Vencimento, m.PagoEm, inicio, fim)).ToList();
        }

        var unificado = lancamentos.Cast<object>().Concat(mensalidades)
            .OrderBy(x => x is LancamentoAReceberDto l
                ? ContasAPagarRegras.DataNoPeriodo(pela, l.Status, l.Vencimento, l.PagoEm)
                : ContasAPagarRegras.DataNoPeriodo(pela, ((MensalidadeDePlanoDto)x).Status, ((MensalidadeDePlanoDto)x).Vencimento, ((MensalidadeDePlanoDto)x).PagoEm))
            .ToList();
        return Resultado.Ok(unificado);
    }
}
