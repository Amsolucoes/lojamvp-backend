using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using LojaApi.Application.Produtos;

namespace LojaApi.Infrastructure.Produtos;

// Configuração do Cloudflare R2 pelas variáveis de ambiente (R2_ACCOUNT_ID, R2_ACCESS_KEY_ID, R2_SECRET_ACCESS_KEY, R2_BUCKET e
// R2_PUBLIC_BASE_URL, a URL pública do bucket). Faltando qualquer uma, o armazenamento fica "desligado".
internal sealed record ArmazenamentoDeFotosConfig(string AccountId, string AccessKeyId, string SecretAccessKey, string Bucket, string UrlPublicaBase)
{
    public string ServiceUrl => $"https://{AccountId}.r2.cloudflarestorage.com";

    public static ArmazenamentoDeFotosConfig? Ler(Func<string, string?> variavel)
    {
        string? Valor(string nome) => variavel(nome) is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;

        var (conta, chave, segredo, bucket, urlPublica) =
            (Valor("R2_ACCOUNT_ID"), Valor("R2_ACCESS_KEY_ID"), Valor("R2_SECRET_ACCESS_KEY"), Valor("R2_BUCKET"), Valor("R2_PUBLIC_BASE_URL"));
        if (conta is null || chave is null || segredo is null || bucket is null || urlPublica is null) return null;

        return new(conta, chave, segredo, bucket, urlPublica.TrimEnd('/'));
    }
}

// Cloudflare R2 pela API S3 (AWSSDK.S3, Apache-2.0). As fotos são lidas direto da URL pública do bucket (R2_PUBLIC_BASE_URL).
internal sealed class ArmazenamentoDeFotosR2 : IArmazenamentoDeFotos, IDisposable
{
    private readonly ArmazenamentoDeFotosConfig _config;
    private readonly Lazy<AmazonS3Client> _cliente;

    public ArmazenamentoDeFotosR2(ArmazenamentoDeFotosConfig config)
    {
        _config = config;
        _cliente = new(() => new AmazonS3Client(
            new BasicAWSCredentials(config.AccessKeyId, config.SecretAccessKey),
            new AmazonS3Config
            {
                ServiceURL = config.ServiceUrl,
                ForcePathStyle = true,
                AuthenticationRegion = "auto",
                // O R2 não aceita os checksums extras que o SDK novo manda por padrão
                RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
                ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
            }));
    }

    public bool Disponivel => true;

    public async Task SalvarAsync(string chave, Stream conteudo, string contentType)
    {
        await _cliente.Value.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _config.Bucket,
            Key = chave,
            InputStream = conteudo,
            ContentType = contentType,
            DisablePayloadSigning = true,   // HTTPS: o R2 não precisa do hash do corpo assinado
            Headers = { CacheControl = "public, max-age=31536000, immutable" },   // a chave muda a cada envio, então o cache pode ser longo
        });
    }

    public async Task ExcluirAsync(string chave) =>
        await _cliente.Value.DeleteObjectAsync(new DeleteObjectRequest { BucketName = _config.Bucket, Key = chave });   // apagar o que não existe também dá certo

    public string? UrlPublica(string? chave) => string.IsNullOrEmpty(chave) ? null : $"{_config.UrlPublicaBase}/{chave}";

    public void Dispose()
    {
        if (_cliente.IsValueCreated) _cliente.Value.Dispose();
    }
}

// Sem as variáveis do R2: o cadastro de produtos funciona normal, só o envio de foto devolve "não configurado".
internal sealed class ArmazenamentoDeFotosDesligado : IArmazenamentoDeFotos
{
    public bool Disponivel => false;
    public Task SalvarAsync(string chave, Stream conteudo, string contentType) => throw new InvalidOperationException("Armazenamento de fotos não configurado.");
    public Task ExcluirAsync(string chave) => Task.CompletedTask;
    public string? UrlPublica(string? chave) => null;
}
