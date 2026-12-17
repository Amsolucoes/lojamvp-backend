using LojaApi.Domain.Produtos;
using LojaApi.Shared.Application;
using Microsoft.Extensions.Logging;
using static LojaApi.Application.Produtos.FotoProdutoApoio;

namespace LojaApi.Application.Produtos;

// Envia ou troca a foto do produto (uma por produto): confere os dois arquivos (tipo pelos bytes, até 2 MB), grava no armazenamento
// com chaves novas na pasta da loja, atualiza o produto e só então apaga os arquivos antigos.
// Se algo falhar depois de gravar e antes de salvar no banco, apaga o que subiu e devolve o erro (a foto anterior continua valendo).
public class AtualizarFotoProdutoCommandHandler(IProdutosRepository repositorio, IArmazenamentoDeFotos fotos, ILogger<AtualizarFotoProdutoCommandHandler> log)
    : ICommandHandler<AtualizarFotoProdutoCommand>
{
    public async Task<Resultado<object>> HandleAsync(AtualizarFotoProdutoCommand command)
    {
        var (lojaId, produtoId, media, miniatura) = command;
        if (lojaId is not { } loja) return Resultado.NaoEncontrado();

        var produto = await repositorio.ObterProdutoAsync(produtoId);
        if (produto is null || produto.LojaId != loja) return Resultado.NaoEncontrado();

        if (!fotos.Disponivel) return Resultado.Indisponivel(MensagemIndisponivel);

        var erro = FotoProdutoRegras.Validar("A foto", media) ?? FotoProdutoRegras.Validar("A miniatura", miniatura);
        if (erro != null) return Resultado.Invalido(erro);

        var token = Guid.NewGuid();   // chaves novas a cada envio: a URL muda e não sobra cache da foto velha
        var chaveMedia = FotoProdutoRegras.ChaveMedia(loja, produtoId, token);
        var chaveMiniatura = FotoProdutoRegras.ChaveMiniatura(loja, produtoId, token);
        var (antigaMedia, antigaMiniatura) = (produto.FotoChave, produto.FotoMiniaturaChave);

        try
        {
            await EnviarAsync(chaveMedia, media!);
            await EnviarAsync(chaveMiniatura, miniatura!);

            produto.FotoChave = chaveMedia;
            produto.FotoMiniaturaChave = chaveMiniatura;
            produto.AtualizadoEm = DateTime.UtcNow;
            await repositorio.SalvarAsync();
        }
        catch
        {
            await ApagarSemFalharAsync(fotos, log, loja, chaveMedia, chaveMiniatura);   // não deixa órfão; quem chamou recebe o erro
            throw;
        }

        await ApagarSemFalharAsync(fotos, log, loja, antigaMedia, antigaMiniatura);
        return Resultado.Ok(new FotoProdutoDto(fotos.UrlPublica(chaveMedia), fotos.UrlPublica(chaveMiniatura)));
    }

    private async Task EnviarAsync(string chave, byte[] conteudo)
    {
        using var stream = new MemoryStream(conteudo, writable: false);
        await fotos.SalvarAsync(chave, stream, FotoProdutoRegras.TipoPelosBytes(conteudo)!);   // o tipo gravado vem dos bytes, não do que o cliente disse
    }
}
