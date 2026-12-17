using LojaApi.Domain.Produtos;
using Microsoft.Extensions.Logging;

namespace LojaApi.Application.Produtos;

// Apaga as fotos de produtos (arquivos no armazenamento e colunas). Falha no armazenamento nunca derruba quem chama:
// vai para o log com lojaId/produtoId e entra na contagem de falhas.
public class FotosDeProdutosService(IProdutosRepository repositorio, IArmazenamentoDeFotos fotos, ILogger<FotosDeProdutosService> log) : IFotosDeProdutos
{
    public async Task<IReadOnlyList<FotoDoProduto>> LerAsync(Guid lojaId, IReadOnlyCollection<Guid>? produtoIds)
    {
        if (produtoIds is { Count: 0 }) return [];
        return await repositorio.ListarFotosDeProdutosAsync(lojaId, produtoIds);
    }

    public async Task<ResultadoRemocaoDeFotos> ApagarArquivosAsync(Guid lojaId, IReadOnlyCollection<FotoDoProduto> fotosDosProdutos, bool limparColunas)
    {
        int removidas = 0, falhas = 0;
        var apagados = new List<Guid>();

        foreach (var foto in fotosDosProdutos)
        {
            if (await ApagarDoProdutoAsync(lojaId, foto))
            {
                removidas++;
                apagados.Add(foto.ProdutoId);
            }
            else falhas++;
        }

        if (limparColunas && apagados.Count > 0)
        {
            try { await repositorio.LimparFotosDeProdutosAsync(lojaId, apagados); }
            catch (Exception ex) { log.LogError(ex, "Fotos apagadas do armazenamento, mas não foi possível limpar as colunas. LojaId={LojaId} Produtos={Quantidade}", lojaId, apagados.Count); }
        }

        return new(removidas, falhas);
    }

    public async Task<ResultadoRemocaoDeFotos> RemoverFotosDeProdutosAsync(Guid lojaId, IReadOnlyCollection<Guid> produtoIds)
    {
        try
        {
            var lidas = await LerAsync(lojaId, produtoIds);
            return await ApagarArquivosAsync(lojaId, lidas, limparColunas: true);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Não foi possível apagar as fotos dos produtos. LojaId={LojaId} Produtos={Quantidade}", lojaId, produtoIds.Count);
            return new(0, produtoIds.Count);
        }
    }

    private async Task<bool> ApagarDoProdutoAsync(Guid lojaId, FotoDoProduto foto)
    {
        if (!fotos.Disponivel)
        {
            log.LogWarning("Armazenamento de fotos não configurado: foto do produto não apagada. LojaId={LojaId} ProdutoId={ProdutoId}", lojaId, foto.ProdutoId);
            return false;
        }

        var ok = true;
        foreach (var chave in new[] { foto.Chave, foto.MiniaturaChave })
        {
            if (!FotoProdutoRegras.PertenceALoja(chave, lojaId)) continue;   // nunca mexe em objeto de outra loja
            try { await fotos.ExcluirAsync(chave!); }
            catch (Exception ex)
            {
                ok = false;
                log.LogWarning(ex, "Não foi possível apagar a foto {Chave} do armazenamento. LojaId={LojaId} ProdutoId={ProdutoId}", chave, lojaId, foto.ProdutoId);
            }
        }
        return ok;
    }
}
