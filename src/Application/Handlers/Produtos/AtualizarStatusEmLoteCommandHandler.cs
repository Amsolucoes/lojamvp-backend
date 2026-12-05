using LojaApi.Shared.Application;

namespace LojaApi.Application.Produtos;

// Ativa ou inativa vários produtos de uma vez (seleção múltipla na lista); só os da loja.
// Ao inativar, os que são item de um kit ativo (fora da seleção) ficam de fora e voltam em "ignorados".
public class AtualizarStatusEmLoteCommandHandler(IProdutosRepository repositorio) : ICommandHandler<AtualizarStatusEmLoteCommand>
{
    public async Task<Resultado<object>> HandleAsync(AtualizarStatusEmLoteCommand command)
    {
        var (lojaId, req) = command;
        if (req.Ids.Count == 0) return Resultado.Ok(new { atualizados = 0 });

        var ids = req.Ids.Distinct().ToList();
        var protegidos = req.Ativo ? [] : await repositorio.IdsDeItensDeKitsAtivosAsync(ids, ignorandoKits: ids);

        var atualizados = await repositorio.AtualizarStatusEmLoteAsync(ids.Where(i => !protegidos.Contains(i)).ToList(), req.Ativo, lojaId);
        return Resultado.Ok(new { atualizados, ignorados = protegidos.Count });
    }
}
