using LojaApi.Infrastructure.Produtos;

namespace LojaApi.Tests.Api.ProdutosTeste;

// Configuração do armazenamento de fotos (Cloudflare R2) pelas variáveis de ambiente — unitário, sem banco nem internet.
public class ArmazenamentoDeFotosConfigTests
{
    private static Func<string, string?> Variaveis(params (string Nome, string? Valor)[] itens) =>
        nome => itens.FirstOrDefault(i => i.Nome == nome).Valor;

    private static readonly (string, string?)[] Completas =
    [
        ("R2_ACCOUNT_ID", "conta123"), ("R2_ACCESS_KEY_ID", "chave"), ("R2_SECRET_ACCESS_KEY", "segredo"),
        ("R2_BUCKET", "lojas"), ("R2_PUBLIC_BASE_URL", "https://fotos.exemplo.com/"),
    ];

    [Fact]
    public void Com_as_cinco_variaveis_fica_disponivel_e_tira_a_barra_final_da_url_publica()
    {
        var config = ArmazenamentoDeFotosConfig.Ler(Variaveis(Completas));

        Assert.NotNull(config);
        Assert.Equal("https://conta123.r2.cloudflarestorage.com", config!.ServiceUrl);
        Assert.Equal("https://fotos.exemplo.com", config.UrlPublicaBase);
        Assert.Equal("lojas", config.Bucket);
    }

    [Theory]
    [InlineData("R2_ACCOUNT_ID")]
    [InlineData("R2_ACCESS_KEY_ID")]
    [InlineData("R2_SECRET_ACCESS_KEY")]
    [InlineData("R2_BUCKET")]
    [InlineData("R2_PUBLIC_BASE_URL")]
    public void Faltando_qualquer_variavel_fica_indisponivel(string faltando)
    {
        var sem = Completas.Select(v => v.Item1 == faltando ? (v.Item1, (string?)"  ") : v).ToArray();

        Assert.Null(ArmazenamentoDeFotosConfig.Ler(Variaveis(sem)));
    }

    [Fact]
    public async Task Desligado_nao_esta_disponivel_e_nao_deixa_gravar()
    {
        var desligado = new ArmazenamentoDeFotosDesligado();

        Assert.False(desligado.Disponivel);
        Assert.Null(desligado.UrlPublica("lojas/x/a.webp"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => desligado.SalvarAsync("k", new MemoryStream([1]), "image/webp"));
        await desligado.ExcluirAsync("k");   // apagar o que não existe não é erro
    }

    [Fact]
    public void Url_publica_junta_a_base_e_a_chave()
    {
        var r2 = new ArmazenamentoDeFotosR2(ArmazenamentoDeFotosConfig.Ler(Variaveis(Completas))!);

        Assert.True(r2.Disponivel);
        Assert.Equal("https://fotos.exemplo.com/lojas/l/produtos/p/a-media.webp", r2.UrlPublica("lojas/l/produtos/p/a-media.webp"));
        Assert.Null(r2.UrlPublica(null));
        Assert.Null(r2.UrlPublica(""));
    }
}
