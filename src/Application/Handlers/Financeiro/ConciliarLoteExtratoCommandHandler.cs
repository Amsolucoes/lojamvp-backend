using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// Confirma várias linhas de uma vez (cada uma com o lançamento que o usuário escolheu). Cada linha é conferida à parte: as que falham voltam com o
// motivo e NÃO impedem as outras. As que passam são gravadas juntas, num SaveChanges só. Um lançamento só serve a uma linha da seleção.
public class ConciliarLoteExtratoCommandHandler(IExtratoRepository extrato) : ICommandHandler<ConciliarLoteExtratoCommand>
{
    public const int MaximoPorLote = 200;

    public async Task<Resultado<object>> HandleAsync(ConciliarLoteExtratoCommand command)
    {
        var (lojaIdOuNulo, req, usuarioId, usuarioNome) = command;
        if (lojaIdOuNulo is not { } lojaId) return Resultado.Invalido("Loja não encontrada.");
        var itens = req.Itens ?? [];
        if (itens.Count == 0) return Resultado.Invalido("Selecione ao menos uma linha.");
        if (itens.Count > MaximoPorLote) return Resultado.Invalido($"Confirme no máximo {MaximoPorLote} linhas por vez.");

        var linhas = (await extrato.ListarLinhasPorIdsAsync(itens.Select(i => i.LinhaId).Distinct().ToList(), lojaId)).ToDictionary(l => l.Id);
        var lancamentos = (await extrato.ListarLancamentosPorIdsAsync(itens.Select(i => i.LancamentoId).Distinct().ToList(), lojaId)).ToDictionary(l => l.Id);

        var resultados = new List<ResultadoLoteExtratoItemDto>();
        foreach (var item in itens)
        {
            var erro = ExtratoApoio.Conciliar(linhas.GetValueOrDefault(item.LinhaId), lancamentos.GetValueOrDefault(item.LancamentoId), usuarioId, usuarioNome);
            resultados.Add(new ResultadoLoteExtratoItemDto(item.LinhaId, erro is null, erro));
        }

        if (resultados.Any(r => r.Ok)) await extrato.SalvarAsync();
        return Resultado.Ok(new { resultados, conciliadas = resultados.Count(r => r.Ok), falhas = resultados.Count(r => !r.Ok) });
    }
}
