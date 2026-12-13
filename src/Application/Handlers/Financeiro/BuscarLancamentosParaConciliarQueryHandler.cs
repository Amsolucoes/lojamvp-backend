using LojaApi.Domain.Financeiro;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// "Outra conta…": lista contas pendentes (a pagar para uma saída, a receber para uma entrada), de qualquer conta bancária, para o usuário escolher
// a que casa com a linha do extrato. Com Pagos, lista os já pagos da conta do extrato (para o "Já lançado"). Sem texto, mostra as de vencimento perto da data da linha (±60 dias); com texto, busca na descrição.
public class BuscarLancamentosParaConciliarQueryHandler(IExtratoRepository extrato) : IQueryHandler<BuscarLancamentosParaConciliarQuery>
{
    public const int Maximo = 30;
    public const int JanelaDeDias = 60;

    public async Task<Resultado<object>> HandleAsync(BuscarLancamentosParaConciliarQuery query)
    {
        if (query.LojaId is not { } lojaId) return Resultado.Invalido("Loja não encontrada.");
        var linha = await extrato.ObterLinhaAsync(query.LinhaId, lojaId);
        if (linha is null) return Resultado.NaoEncontrado(ExtratoApoio.LinhaNaoEncontrada);

        var busca = string.IsNullOrWhiteSpace(query.Busca) ? null : query.Busca.Trim();
        var tipo = ExtratoRegras.TipoDoLancamento(linha.Valor);
        var de = busca is null ? linha.Data.Date.AddDays(-JanelaDeDias) : (DateTime?)null;
        var ate = busca is null ? linha.Data.Date.AddDays(JanelaDeDias) : (DateTime?)null;

        var achados = query.Pagos
            ? await extrato.BuscarPagosAsync(lojaId, linha.ContaBancariaId, tipo, busca, de, ate, 300)
            : await extrato.BuscarPendentesAsync(lojaId, tipo, busca, de, ate, 300);
        var ordenados = achados
            .OrderBy(l => Math.Abs(ExtratoSugestaoRegras.DiasEntre(l.PagoEm ?? l.Vencimento, linha.Data)))
            .ThenBy(l => l.Vencimento).ThenBy(l => l.Id)
            .Take(Maximo)
            .Select(ListarLinhasExtratoQueryHandler.ResumoDoLancamento)
            .ToList();
        return Resultado.Ok(ordenados);
    }
}
