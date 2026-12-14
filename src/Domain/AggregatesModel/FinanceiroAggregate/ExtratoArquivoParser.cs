namespace LojaApi.Domain.Financeiro;

// Porta de entrada da importação: descobre pelo CONTEÚDO se o arquivo é XLSX, OFX ou CSV (o nome do arquivo não manda) e chama o leitor certo.
public static class ExtratoArquivoParser
{
    public static bool TentarLer(byte[] bytes, out OfxExtrato? extrato, out string? erro)
    {
        extrato = null;
        if (bytes.Length == 0) { erro = "O arquivo está vazio."; return false; }
        if (bytes.Length > OfxParser.TamanhoMaximoBytes) { erro = ExtratoPlanilhaParser.TextoGrande; return false; }

        if (ExtratoPlanilhaParser.EhXlsx(bytes)) return ExtratoPlanilhaParser.TentarLerXlsx(bytes, out extrato, out erro);

        if (ParecePdfOuBinario(bytes)) { erro = ExtratoPlanilhaParser.ErroFormatoDesconhecido; return false; }

        if (Contem(bytes, "<OFX")) return OfxParser.TentarLer(bytes, out extrato, out erro);

        return ExtratoPlanilhaParser.TentarLerCsv(bytes, out extrato, out erro);
    }

    private static bool ParecePdfOuBinario(byte[] b) =>
        (b.Length > 4 && b[0] == 0x25 && b[1] == 0x50 && b[2] == 0x44 && b[3] == 0x46)   // %PDF
        || b.Take(512).Any(x => x == 0);

    private static bool Contem(byte[] bytes, string trecho)
    {
        var limite = Math.Min(bytes.Length, 4096);
        var inicio = System.Text.Encoding.Latin1.GetString(bytes, 0, limite);
        return inicio.Contains(trecho, StringComparison.OrdinalIgnoreCase);
    }
}
