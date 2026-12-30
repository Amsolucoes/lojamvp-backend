using LojaApi.Domain.Financeiro;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// Tags já usadas nos lançamentos da loja (distintas, as mais usadas primeiro, até 30), para a lista "Já usadas" do formulário. Sem loja: lista vazia.
public class ListarTagsJaUsadasQueryHandler(ILancamentosRepository repositorio) : IQueryHandler<ListarTagsJaUsadasQuery>
{
    public async Task<Resultado<object>> HandleAsync(ListarTagsJaUsadasQuery query)
    {
        if (query.LojaId is not { } lojaId) return Resultado.Ok(Array.Empty<string>());
        return Resultado.Ok(await repositorio.ListarTagsMaisUsadasAsync(lojaId, TagsRegras.MaxTagsJaUsadas));
    }
}
