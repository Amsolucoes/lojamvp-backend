using System.Text;
using LojaApi.Domain.Produtos;

namespace LojaApi.Tests.Domain.AggregatesModel.ProdutosTeste;

// Regras puras da foto do produto (sem banco, sem HTTP): chave no armazenamento, tipo pelos bytes e limite de tamanho.
public class FotoProdutoRegrasTests
{
    private static readonly Guid Loja = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Produto = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Token = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static byte[] Preencher(byte[] cabecalho, int tamanho)
    {
        var bytes = new byte[tamanho];
        cabecalho.CopyTo(bytes, 0);
        return bytes;
    }

    private static byte[] Jpeg(int tamanho = 100) => Preencher([0xFF, 0xD8, 0xFF, 0xE0], tamanho);
    private static byte[] Png(int tamanho = 100) => Preencher([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], tamanho);
    private static byte[] Webp(int tamanho = 100)
    {
        var bytes = new byte[tamanho];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(bytes, 0);
        Encoding.ASCII.GetBytes("WEBP").CopyTo(bytes, 8);
        return bytes;
    }

    // ── Chaves ──

    [Fact]
    public void Chaves_ficam_na_pasta_da_loja_e_do_produto_com_o_token_do_envio()
    {
        Assert.Equal($"lojas/{Loja}/produtos/{Produto}/{Token}-media.webp", FotoProdutoRegras.ChaveMedia(Loja, Produto, Token));
        Assert.Equal($"lojas/{Loja}/produtos/{Produto}/{Token}-mini.webp", FotoProdutoRegras.ChaveMiniatura(Loja, Produto, Token));
    }

    [Fact]
    public void Tokens_diferentes_geram_chaves_diferentes_para_nao_ter_cache_velho()
    {
        Assert.NotEqual(FotoProdutoRegras.ChaveMedia(Loja, Produto, Guid.NewGuid()), FotoProdutoRegras.ChaveMedia(Loja, Produto, Guid.NewGuid()));
    }

    [Fact]
    public void Chave_de_outra_loja_nao_pertence_a_esta_loja()
    {
        var chave = FotoProdutoRegras.ChaveMedia(Loja, Produto, Token);
        Assert.True(FotoProdutoRegras.PertenceALoja(chave, Loja));
        Assert.False(FotoProdutoRegras.PertenceALoja(chave, Guid.NewGuid()));
        Assert.False(FotoProdutoRegras.PertenceALoja("", Loja));
        Assert.False(FotoProdutoRegras.PertenceALoja(null, Loja));
    }

    // ── Tipo pelos bytes ──

    [Fact]
    public void Reconhece_jpeg_png_e_webp_pelos_primeiros_bytes()
    {
        Assert.Equal("image/jpeg", FotoProdutoRegras.TipoPelosBytes(Jpeg()));
        Assert.Equal("image/png", FotoProdutoRegras.TipoPelosBytes(Png()));
        Assert.Equal("image/webp", FotoProdutoRegras.TipoPelosBytes(Webp()));
    }

    [Fact]
    public void Recusa_gif_pdf_executavel_e_arquivo_vazio_ou_curto()
    {
        Assert.Null(FotoProdutoRegras.TipoPelosBytes(Encoding.ASCII.GetBytes("GIF89a" + new string('x', 50))));
        Assert.Null(FotoProdutoRegras.TipoPelosBytes(Encoding.ASCII.GetBytes("%PDF-1.7" + new string('x', 50))));
        Assert.Null(FotoProdutoRegras.TipoPelosBytes(Preencher([0x4D, 0x5A, 0x90, 0x00], 100)));   // executável do Windows (MZ)
        Assert.Null(FotoProdutoRegras.TipoPelosBytes([]));
        Assert.Null(FotoProdutoRegras.TipoPelosBytes([0xFF, 0xD8]));
    }

    [Fact]
    public void Riff_que_nao_e_webp_e_recusado()
    {
        var wav = new byte[100];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(wav, 0);
        Encoding.ASCII.GetBytes("WAVE").CopyTo(wav, 8);
        Assert.Null(FotoProdutoRegras.TipoPelosBytes(wav));
    }

    // ── Validação do arquivo ──

    [Fact]
    public void Arquivos_validos_passam()
    {
        Assert.Null(FotoProdutoRegras.Validar("A foto", Jpeg()));
        Assert.Null(FotoProdutoRegras.Validar("A foto", Png()));
        Assert.Null(FotoProdutoRegras.Validar("A foto", Webp()));
    }

    [Fact]
    public void Limite_e_de_2_MB_por_arquivo_inclusive()
    {
        Assert.Equal(2 * 1024 * 1024, FotoProdutoRegras.TamanhoMaximoBytes);
        Assert.Null(FotoProdutoRegras.Validar("A foto", Jpeg(FotoProdutoRegras.TamanhoMaximoBytes)));
        Assert.Equal("A foto passa de 2 MB. Envie uma imagem menor.", FotoProdutoRegras.Validar("A foto", Jpeg(FotoProdutoRegras.TamanhoMaximoBytes + 1)));
    }

    [Fact]
    public void Sem_arquivo_ou_vazio_pede_o_envio()
    {
        Assert.Equal("Envie a foto.", FotoProdutoRegras.Validar("A foto", null));
        Assert.Equal("Envie a foto.", FotoProdutoRegras.Validar("A foto", []));
    }

    [Fact]
    public void Tipo_recusado_mesmo_com_nome_de_jpg()
    {
        // o que vale são os bytes: um executável renomeado para .jpg continua sendo recusado
        var exe = Preencher([0x4D, 0x5A, 0x90, 0x00], 100);
        Assert.Equal("A miniatura não é uma imagem aceita. Use JPEG, PNG ou WebP.", FotoProdutoRegras.Validar("A miniatura", exe));
        Assert.NotNull(FotoProdutoRegras.Validar("A foto", Encoding.ASCII.GetBytes("GIF89a" + new string('x', 50))));
        Assert.NotNull(FotoProdutoRegras.Validar("A foto", Encoding.ASCII.GetBytes("%PDF-1.7" + new string('x', 50))));
    }
}
