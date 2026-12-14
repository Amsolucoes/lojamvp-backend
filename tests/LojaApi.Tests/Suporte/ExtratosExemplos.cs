using System.IO.Compression;
using System.Text;

namespace LojaApi.Tests.Suporte;

// Extratos de exemplo (fictícios) em CSV e XLSX, na estrutura que o Santander baixa, e um montador de XLSX para variações.
public static class ExtratosExemplos
{
    public const string SantanderCsv = "extrato-santander.csv";
    public const string SantanderXlsx = "extrato-santander.xlsx";

    public static byte[] Bytes(string nome) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Extratos", nome));

    public static byte[] Csv(string texto, bool comBom = true) => [.. (comBom ? new byte[] { 0xEF, 0xBB, 0xBF } : []), .. Encoding.UTF8.GetBytes(texto)];

    // Monta um .xlsx mínimo: cada linha é uma lista de células já em XML (use Txt, Num e Inline).
    public static byte[] Xlsx(IEnumerable<string[]> linhas, string[]? compartilhadas = null, bool alvoAbsoluto = false, bool segundaPlanilhaPrimeiro = false)
    {
        var sb = new StringBuilder();
        var r = 0;
        foreach (var l in linhas)
        {
            r++;
            sb.Append($"<row r=\"{r}\">");
            for (var c = 0; c < l.Length; c++) sb.Append(l[c].Replace("{ref}", $"{(char)('A' + c)}{r}"));
            sb.Append("</row>");
        }
        var sheet = $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>{sb}</sheetData></worksheet>";
        var sst = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">"
            + string.Concat((compartilhadas ?? []).Select(t => $"<si><t xml:space=\"preserve\">{System.Security.SecurityElement.Escape(t)}</t></si>")) + "</sst>";
        var alvo = alvoAbsoluto ? "/xl/worksheets/dados.xml" : "worksheets/dados.xml";
        var wb = "<?xml version=\"1.0\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>"
            + (segundaPlanilhaPrimeiro ? "<sheet name=\"Capa\" sheetId=\"2\" r:id=\"rId2\"/>" : "") + "<sheet name=\"Extrato\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>";
        var rels = $"<?xml version=\"1.0\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"x\" Target=\"{alvo}\"/><Relationship Id=\"rId2\" Type=\"x\" Target=\"worksheets/capa.xml\"/></Relationships>";
        var capa = "<?xml version=\"1.0\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>Capa sem movimentações</t></is></c></row></sheetData></worksheet>";

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            void Add(string nome, string conteudo) { using var w = new StreamWriter(zip.CreateEntry(nome).Open(), new UTF8Encoding(false)); w.Write(conteudo); }
            Add("xl/workbook.xml", wb);
            Add("xl/_rels/workbook.xml.rels", rels);
            Add("xl/worksheets/dados.xml", sheet);
            Add("xl/worksheets/capa.xml", capa);
            Add("xl/sharedStrings.xml", sst);
        }
        return ms.ToArray();
    }

    public static string Txt(int indice) => $"<c r=\"{{ref}}\" t=\"s\"><v>{indice}</v></c>";
    public static string Inline(string texto) => $"<c r=\"{{ref}}\" t=\"inlineStr\"><is><t>{System.Security.SecurityElement.Escape(texto)}</t></is></c>";
    public static string Num(string valor) => $"<c r=\"{{ref}}\"><v>{valor}</v></c>";
    public static string Vazia() => "<c r=\"{ref}\"/>";
}
