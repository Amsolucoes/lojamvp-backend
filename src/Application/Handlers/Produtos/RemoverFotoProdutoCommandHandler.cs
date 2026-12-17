using LojaApi.Shared.Application;
using Microsoft.Extensions.Logging;
using static LojaApi.Application.Produtos.FotoProdutoApoio;

namespace LojaApi.Application.Produtos;

// Remove a foto do produto: limpa as colunas e apaga os arquivos do armazenamento. Idempotente (sem foto, não faz nada).
public class RemoverFotoProdutoCommandHandler(IProdutosRepository repositorio, IArmazenamentoDeFotos fotos, ILogger<RemoverFotoProdutoCommandHandler> log)
    : ICommandHandler<RemoverFotoProdutoCommand>
{
    public async Task<Resultado<object>> HandleAsync(RemoverFotoProdutoCommand command)
    {
        var (lojaId, produtoId) = command;
        if (lojaId is not { } loja) return Resultado.NaoEncontrado();

        var produto = await repositorio.ObterProdutoAsync(produtoId);
        if (produto is null || produto.LojaId != loja) return Resultado.NaoEncontrado();

        var (media, miniatura) = (produto.FotoChave, produto.FotoMiniaturaChave);
        if (media is null && miniatura is null) return Resultado.Ok(new FotoProdutoDto(null, null));
        if (!fotos.Disponivel) return Resultado.Indisponivel(MensagemIndisponivel);   // sem como apagar os arquivos: não solta a foto do produto

        produto.FotoChave = null;
        produto.FotoMiniaturaChave = null;
        produto.AtualizadoEm = DateTime.UtcNow;
        await repositorio.SalvarAsync();

        await ApagarSemFalharAsync(fotos, log, loja, media, miniatura);
        return Resultado.Ok(new FotoProdutoDto(null, null));
    }
}
