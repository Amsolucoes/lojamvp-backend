namespace LojaApi.Application.Produtos;

// As chaves da foto de um produto no armazenamento (nulas = sem aquele arquivo)
public record FotoDoProduto(Guid ProdutoId, string? Chave, string? MiniaturaChave);

// Quantos produtos tiveram a foto apagada e em quantos o armazenamento falhou (os demais foram ignorados)
public record ResultadoRemocaoDeFotos(int Removidas, int Falhas);

// Apaga as fotos de produtos que saem do cadastro (ou só as fotos). Usado por todo fluxo que remove produto.
// Nunca lança: falha no armazenamento vai para o log (lojaId/produtoId) e entra na contagem de falhas.
public interface IFotosDeProdutos
{
    // Lê as chaves SÓ de produtos da loja que têm foto (produtoIds nulo = todos os produtos da loja).
    // Nos fluxos que apagam o produto, chame ANTES de apagar as linhas: depois não dá mais para ler.
    Task<IReadOnlyList<FotoDoProduto>> LerAsync(Guid lojaId, IReadOnlyCollection<Guid>? produtoIds);

    // Apaga os dois arquivos de cada foto (só chaves da própria loja). Com limparColunas, zera as colunas do produto que
    // ainda existe; quem falhou mantém as colunas, para tentar de novo depois.
    Task<ResultadoRemocaoDeFotos> ApagarArquivosAsync(Guid lojaId, IReadOnlyCollection<FotoDoProduto> fotos, bool limparColunas);

    // Lê + apaga arquivos + limpa colunas. Idempotente; produto sem foto, inexistente ou de outra loja é ignorado.
    Task<ResultadoRemocaoDeFotos> RemoverFotosDeProdutosAsync(Guid lojaId, IReadOnlyCollection<Guid> produtoIds);
}
