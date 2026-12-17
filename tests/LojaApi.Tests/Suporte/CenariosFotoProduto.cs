using System.Text;

namespace LojaApi.Tests.Suporte;

// Preparos da foto do produto: arquivos de mentira com os primeiros bytes de cada formato.
public static class CenariosFotoProduto
{
    public static byte[] Jpeg(int tamanho = 500) => Com([0xFF, 0xD8, 0xFF, 0xE0], tamanho);
    public static byte[] Png(int tamanho = 500) => Com([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], tamanho);
    public static byte[] Webp(int tamanho = 500)
    {
        var b = new byte[tamanho];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(b, 0);
        Encoding.ASCII.GetBytes("WEBP").CopyTo(b, 8);
        return b;
    }
    public static byte[] Gif() => Encoding.ASCII.GetBytes("GIF89a" + new string('x', 100));
    public static byte[] Pdf() => Encoding.ASCII.GetBytes("%PDF-1.7" + new string('x', 100));
    public static byte[] ExecutavelRenomeado() => Com([0x4D, 0x5A, 0x90, 0x00], 500);

    private static byte[] Com(byte[] cabecalho, int tamanho)
    {
        var b = new byte[tamanho];
        cabecalho.CopyTo(b, 0);
        return b;
    }

    public static string PrefixoDaFoto(Guid loja, Guid produto) => $"lojas/{loja}/produtos/{produto}/";

    public static Task<Resposta> EnviarFotoAsync(this LojaTeste loja, ClienteApi quem, Guid produto, byte[]? media, byte[]? miniatura,
        string nomeMedia = "foto.webp", string tipoMedia = "image/webp")
    {
        var arquivos = new List<(string, string, byte[], string)>();
        if (media is not null) arquivos.Add(("media", nomeMedia, media, tipoMedia));
        if (miniatura is not null) arquivos.Add(("miniatura", "mini.webp", miniatura, "image/webp"));
        return quem.EnviarArquivos(HttpMethod.Put, $"{CenariosProdutos.Rota}/{produto}/foto", arquivos.ToArray());
    }

    public static Task<Resposta> EnviarFotoAsync(this LojaTeste loja, Guid produto, byte[]? media, byte[]? miniatura) =>
        loja.EnviarFotoAsync(loja.Painel, produto, media, miniatura);
}
