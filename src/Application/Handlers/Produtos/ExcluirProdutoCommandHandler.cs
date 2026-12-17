using LojaApi.Domain.Produtos;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Produtos;

// Exclui um produto (com variações e movimentos), a menos que já tenha sido vendido (aí só dá para inativar) ou que seja item de um kit.
// Excluir o kit leva só a composição dele; os itens continuam no cadastro.
public class ExcluirProdutoCommandHandler(IProdutosRepository repositorio, IFotosDeProdutos fotos) : ICommandHandler<ExcluirProdutoCommand>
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

        // As chaves são lidas ANTES de apagar a linha; o R2 é apagado depois, em melhor esforço (se falhar, a exclusão continua valendo)
        var fotosDoProduto = produto.LojaId is { } dono ? await fotos.LerAsync(dono, [id]) : [];
        await repositorio.ExcluirProdutoComDependenciasAsync(id);
        if (produto.LojaId is { } loja && fotosDoProduto.Count > 0)
            await fotos.ApagarArquivosAsync(loja, fotosDoProduto, limparColunas: false);
        return Resultado.Ok(new { mensagem = "Produto excluído com sucesso." });
    }
}
