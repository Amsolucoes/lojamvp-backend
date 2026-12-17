using LojaApi.Domain.Produtos;
using LojaApi.Shared.Application;
using Microsoft.Extensions.Logging;

namespace LojaApi.Application.Produtos;

// Exclui um produto (com variações e movimentos), a menos que já tenha sido vendido (aí só dá para inativar) ou que seja item de um kit.
// Excluir o kit leva só a composição dele; os itens continuam no cadastro.
public class ExcluirProdutoCommandHandler(IProdutosRepository repositorio, IArmazenamentoDeFotos fotos, ILogger<ExcluirProdutoCommandHandler> log) : ICommandHandler<ExcluirProdutoCommand>
{
    public async Task<Resultado<object>> HandleAsync(ExcluirProdutoCommand command)
    {
        var (lojaId, id) = command;
        var produto = await repositorio.ObterProdutoAsync(id);
        if (produto is null || (lojaId.HasValue && produto.LojaId != lojaId)) return Resultado.NaoEncontrado();

        var kitsDoItem = await repositorio.NomesDosKitsDoComponenteAsync(id, soAtivos: false);
        if (kitsDoItem.Count > 0)
            return Resultado.Invalido($"Não é possível excluir: {KitsRegras.MensagemItemDeKit(produto.Nome, kitsDoItem, soAtivos: false)} Remova-o do kit (ou exclua o kit) antes.");

        if (await repositorio.ProdutoTemVendasAsync(id))
            return Resultado.Invalido("Não é possível excluir: este produto já tem vendas registradas. Você pode apenas inativá-lo.");

        var (fotoMedia, fotoMiniatura) = (produto.FotoChave, produto.FotoMiniaturaChave);
        await repositorio.ExcluirProdutoComDependenciasAsync(id);
        if (lojaId is { } loja && fotos.Disponivel)
            await FotoProdutoApoio.ApagarSemFalharAsync(fotos, log, loja, fotoMedia, fotoMiniatura);   // a exclusão física leva a foto junto
        return Resultado.Ok(new { mensagem = "Produto excluído com sucesso." });
    }
}
