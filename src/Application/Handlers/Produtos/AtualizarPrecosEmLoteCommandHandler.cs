using LojaApi.Domain.Produtos;
using LojaApi.Shared.Application;
using static LojaApi.Application.Produtos.ProdutosApoio;

namespace LojaApi.Application.Produtos;

// Atualiza custo e venda de vários produtos de uma vez (tela de Precificação); só os da loja.
// O custo do kit vem da soma dos itens: o custo enviado para um kit é ignorado e os kits dos itens alterados são recalculados.
public class AtualizarPrecosEmLoteCommandHandler(IProdutosRepository repositorio) : ICommandHandler<AtualizarPrecosEmLoteCommand>
{
    public async Task<Resultado<object>> HandleAsync(AtualizarPrecosEmLoteCommand command)
    {
        var (lojaId, req) = command;
        if (req.Produtos.Count == 0) return Resultado.Ok(new { atualizados = 0 });

        var ids = req.Produtos.Select(p => p.Id).ToList();
        var produtos = await repositorio.ListarProdutosDaLojaPorIdsAsync(ids, lojaId);

        var porId = req.Produtos.ToDictionary(p => p.Id);
        foreach (var produto in produtos)
        {
            var item = porId[produto.Id];
            if (!KitsRegras.EhKit(produto.TipoVenda)) produto.PrecoCusto = item.PrecoCusto;
            produto.PrecoVenda = item.PrecoVenda;
            produto.AtualizadoEm = DateTime.UtcNow;
        }

        await RecalcularCustoDosKitsAsync(repositorio, produtos.Where(p => !KitsRegras.EhKit(p.TipoVenda)).Select(p => p.Id));

        await repositorio.SalvarAsync();
        return Resultado.Ok(new { atualizados = produtos.Count });
    }
}
