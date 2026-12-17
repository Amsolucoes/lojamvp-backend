using LojaApi.Shared.Application;
using static LojaApi.Application.Produtos.FotoProdutoApoio;

namespace LojaApi.Application.Produtos;

// Apaga a foto de um ou vários produtos da loja (do R2 e das colunas). Produto de outra loja, inexistente ou sem foto é ignorado.
public class RemoverFotosDeProdutosCommandHandler(IFotosDeProdutos servico, IArmazenamentoDeFotos fotos) : ICommandHandler<RemoverFotosDeProdutosCommand>
{
    public const int LimiteDeIds = 500;

    public async Task<Resultado<object>> HandleAsync(RemoverFotosDeProdutosCommand command)
    {
        var (lojaId, req) = command;
        if (lojaId is not { } loja) return Resultado.NaoEncontrado();

        var ids = (req?.ProdutoIds ?? []).Concat(req?.ProdutoId is { } um ? [um] : [])
            .Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0) return Resultado.Invalido("Informe o produto (produtoId) ou a lista de produtos (produtoIds).");
        if (ids.Count > LimiteDeIds) return Resultado.Invalido($"Informe no máximo {LimiteDeIds} produtos por vez.");

        if (!fotos.Disponivel) return Resultado.Indisponivel(MensagemIndisponivel);

        var r = await servico.RemoverFotosDeProdutosAsync(loja, ids);
        return Resultado.Ok(new RemocaoDeFotosDto(r.Removidas, r.Falhas, ids.Count - r.Removidas - r.Falhas));
    }
}
