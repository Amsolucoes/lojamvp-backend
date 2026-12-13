using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// Últimas importações de extrato da loja (até 30), da mais nova para a mais antiga; opcionalmente de uma conta só.
public class ListarImportacoesExtratoQueryHandler(IExtratoRepository extrato) : IQueryHandler<ListarImportacoesExtratoQuery>
{
    public const int Maximo = 30;

    public async Task<Resultado<object>> HandleAsync(ListarImportacoesExtratoQuery query)
    {
        if (query.LojaId is not { } lojaId) return Resultado.Invalido("Loja não encontrada.");
        var lista = await extrato.ListarImportacoesAsync(lojaId, query.ContaBancariaId, Maximo);
        return Resultado.Ok(lista.Select(i => new ImportacaoExtratoDto(i.Id, i.ContaBancariaId, i.NomeArquivo, i.PeriodoInicio, i.PeriodoFim,
            i.QtdLinhas, i.QtdNovas, i.QtdDuplicadas, i.CriadoEm, i.UsuarioNome)).ToList());
    }
}
