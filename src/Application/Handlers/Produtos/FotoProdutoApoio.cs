using LojaApi.Domain.Produtos;
using Microsoft.Extensions.Logging;

namespace LojaApi.Application.Produtos;

// O que os handlers da foto do produto compartilham.
public static class FotoProdutoApoio
{
    public const string MensagemIndisponivel = "Armazenamento de fotos não configurado.";

    // Apaga objetos do armazenamento sem derrubar o caso de uso (o banco já está certo): se falhar, vai para o log com a chave
    // para dar para limpar depois — nunca fica órfão em silêncio. Só toca em chave da própria loja.
    public static async Task ApagarSemFalharAsync(IArmazenamentoDeFotos fotos, ILogger logger, Guid lojaId, params string?[] chaves)
    {
        foreach (var chave in chaves)
        {
            if (!FotoProdutoRegras.PertenceALoja(chave, lojaId)) continue;
            try { await fotos.ExcluirAsync(chave!); }
            catch (Exception ex) { logger.LogWarning(ex, "Não foi possível apagar a foto {Chave} do armazenamento (objeto órfão a limpar).", chave); }
        }
    }
}
