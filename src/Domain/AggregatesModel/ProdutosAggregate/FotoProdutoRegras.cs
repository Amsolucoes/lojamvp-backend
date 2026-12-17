namespace LojaApi.Domain.Produtos;

// Regras puras da foto do produto: onde ela é guardada e que arquivo é aceito.
// O servidor não processa imagem (o navegador já manda a versão média e a miniatura); aqui só se confere o que chegou.
public static class FotoProdutoRegras
{
    public const int TamanhoMaximoBytes = 2 * 1024 * 1024;   // por arquivo

    // O token é novo a cada envio: a URL muda e nenhum cache guarda a foto velha.
    public static string ChaveMedia(Guid lojaId, Guid produtoId, Guid token) => $"{PastaDoProduto(lojaId, produtoId)}{token}-media.webp";

    public static string ChaveMiniatura(Guid lojaId, Guid produtoId, Guid token) => $"{PastaDoProduto(lojaId, produtoId)}{token}-mini.webp";

    private static string PastaDoProduto(Guid lojaId, Guid produtoId) => $"lojas/{lojaId}/produtos/{produtoId}/";

    // Só mexemos em chaves da própria loja (defesa extra: nunca apagar objeto de outra loja)
    public static bool PertenceALoja(string? chave, Guid lojaId) =>
        !string.IsNullOrEmpty(chave) && chave.StartsWith($"lojas/{lojaId}/", StringComparison.Ordinal);

    // O tipo vem dos primeiros bytes (assinatura do arquivo), nunca do Content-Type nem do nome informados pelo cliente.
    public static string? TipoPelosBytes(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "image/jpeg";
        if (b.Length >= 4 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return "image/png";
        if (b.Length >= 12 && b[..4].SequenceEqual("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        return null;
    }

    // Devolve a mensagem de erro (ou null se o arquivo serve). "rotulo" é como o arquivo aparece na frase: "A foto", "A miniatura".
    public static string? Validar(string rotulo, byte[]? conteudo)
    {
        if (conteudo is null || conteudo.Length == 0) return $"Envie {char.ToLowerInvariant(rotulo[0])}{rotulo[1..]}.";
        if (conteudo.Length > TamanhoMaximoBytes) return $"{rotulo} passa de 2 MB. Envie uma imagem menor.";
        if (TipoPelosBytes(conteudo) is null) return $"{rotulo} não é uma imagem aceita. Use JPEG, PNG ou WebP.";
        return null;
    }
}
