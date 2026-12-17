namespace LojaApi.Application.Produtos;

// Onde ficam as fotos dos produtos (Cloudflare R2, pela API S3). Porta do Application, implementada na API (Infrastructure/Produtos).
// Sem as variáveis de ambiente do R2, a implementação é a "desligada": Disponivel = false.
public interface IArmazenamentoDeFotos
{
    bool Disponivel { get; }
    Task SalvarAsync(string chave, Stream conteudo, string contentType);
    Task ExcluirAsync(string chave);                  // apagar o que não existe não é erro
    string? UrlPublica(string? chave);                // null quando não há chave (produto sem foto) ou a URL pública não está configurada
}
