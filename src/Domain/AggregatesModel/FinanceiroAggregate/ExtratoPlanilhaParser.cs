using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace LojaApi.Domain.Financeiro;

// Leitor (escrito por nós, sem biblioteca) dos extratos em planilha: CSV (separado por ; , ou tab) e XLSX (Excel).
// Acha sozinho a linha de títulos (Data, Descrição, Valor ou Crédito/Débito), ignora o cabeçalho do banco (nome, agência, conta...)
// e devolve o mesmo extrato do OFX. Planilha não traz um código único por movimentação: a chave para não duplicar é a derivada (ExtratoRegras).
public static partial class ExtratoPlanilhaParser
{
    public const int MaximoDeLinhasLidas = 50_000;
    public const long MaximoDescompactado = 20L * 1024 * 1024;   // proteção contra XLSX "bomba" (zip pequeno que explode)
    private const int LinhasProcurandoTitulos = 100;
    private static readonly TimeSpan LimiteDaRegex = TimeSpan.FromSeconds(2);

    public const string ErroSemColunas = "Não encontrei as colunas Data, Descrição e Valor neste arquivo. Baixe o extrato de novo pelo internet banking (OFX, CSV ou Excel).";

    // Uma célula: o texto e se veio como número (no XLSX) — número de data é "serial" do Excel
    public readonly record struct Celula(string Texto, bool Numero);

    // ── CSV ──────────────────────────────────────────────────────────────────

    public static bool TentarLerCsv(byte[] bytes, out OfxExtrato? extrato, out string? erro)
    {
        extrato = null;
        if (bytes.Length == 0) { erro = "O arquivo está vazio."; return false; }
        if (bytes.Length > OfxParser.TamanhoMaximoBytes) { erro = TextoGrande; return false; }
        try
        {
            var texto = OfxParser.Decodificar(bytes);
            if (texto.Contains('\0')) { erro = ErroFormatoDesconhecido; return false; }
            var linhas = LerCsv(texto);
            if (linhas is null) { erro = "Este arquivo tem linhas demais para ser um extrato. Baixe um período menor."; return false; }
            return Montar(linhas.Select(l => l.Select(c => new Celula(c, false)).ToArray()).ToList(), out extrato, out erro);
        }
        catch (RegexMatchTimeoutException)
        {
            erro = ErroDemorou;
            return false;
        }
    }

    public const string TextoGrande = "O arquivo é grande demais (máximo de 2 MB). Baixe um período menor do extrato.";
    public const string ErroFormatoDesconhecido = "Não reconheci este arquivo. Use o extrato em OFX, CSV ou Excel (.xlsx) baixado do internet banking.";
    public const string ErroDemorou = "Não foi possível ler este arquivo (ele demorou demais para ser processado). Baixe o extrato de novo.";

    // Separador mais usado nas primeiras linhas (fora de aspas): ; (padrão dos bancos brasileiros), vírgula ou tab
    public static char DetectarSeparador(string texto)
    {
        int ponto = 0, virgula = 0, tab = 0, linhas = 0;
        var aspas = false;
        foreach (var c in texto)
        {
            if (c == '"') aspas = !aspas;
            else if (aspas) continue;
            else if (c == ';') ponto++;
            else if (c == ',') virgula++;
            else if (c == '\t') tab++;
            else if (c == '\n' && ++linhas >= 15) break;
        }
        if (tab > ponto && tab > virgula) return '\t';
        return virgula > ponto ? ',' : ';';
    }

    // CSV com aspas ("" é aspas dentro do texto; quebra de linha dentro das aspas faz parte do campo). Null se passar do limite de linhas.
    public static List<string[]>? LerCsv(string texto)
    {
        var sep = DetectarSeparador(texto);
        var linhas = new List<string[]>();
        var campos = new List<string>();
        var campo = new StringBuilder();
        var aspas = false;
        var temConteudo = false;

        void FimDoCampo() { campos.Add(campo.ToString()); campo.Clear(); }
        // Fecha a linha e diz se já passou do limite de linhas lidas
        bool FimDaLinha()
        {
            FimDoCampo();
            if (temConteudo || campos.Count > 1 || campos[0].Length > 0) linhas.Add([.. campos]);
            campos.Clear();
            temConteudo = false;
            return linhas.Count > MaximoDeLinhasLidas;
        }

        for (var i = 0; i < texto.Length; i++)
        {
            var c = texto[i];
            if (aspas)
            {
                if (c == '"') { if (i + 1 < texto.Length && texto[i + 1] == '"') { campo.Append('"'); i++; } else aspas = false; }
                else campo.Append(c);
                continue;
            }
            if (c == '"') { aspas = true; temConteudo = true; }
            else if (c == sep) { FimDoCampo(); temConteudo = true; }
            else if (c == '\r') { if (i + 1 < texto.Length && texto[i + 1] == '\n') i++; if (FimDaLinha()) return null; }
            else if (c == '\n') { if (FimDaLinha()) return null; }
            else campo.Append(c);
        }
        if ((campo.Length > 0 || campos.Count > 0 || temConteudo) && FimDaLinha()) return null;
        return linhas;
    }

    // ── XLSX ─────────────────────────────────────────────────────────────────

    public static bool EhXlsx(byte[] bytes) => bytes.Length > 4 && bytes[0] == 0x50 && bytes[1] == 0x4B && bytes[2] is 0x03 or 0x05 or 0x07;

    public static bool TentarLerXlsx(byte[] bytes, out OfxExtrato? extrato, out string? erro)
    {
        extrato = null;
        if (bytes.Length == 0) { erro = "O arquivo está vazio."; return false; }
        if (bytes.Length > OfxParser.TamanhoMaximoBytes) { erro = TextoGrande; return false; }
        const string erroArquivo = "Não foi possível abrir este arquivo Excel (.xlsx). Baixe o extrato de novo ou use o formato OFX ou CSV.";
        try
        {
            var linhas = LerXlsx(bytes, out var excedeu);
            if (excedeu) { erro = "Este arquivo tem linhas demais para ser um extrato. Baixe um período menor."; return false; }
            if (linhas is null) { erro = erroArquivo; return false; }
            return Montar(linhas, out extrato, out erro);
        }
        catch (Exception e) when (e is InvalidDataException or XmlException or IOException or InvalidOperationException or FormatException or NotSupportedException)
        {
            erro = erroArquivo;
            return false;
        }
    }

    private static readonly XNamespace Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace NsRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace NsPacote = "http://schemas.openxmlformats.org/package/2006/relationships";

    private static List<Celula[]>? LerXlsx(byte[] bytes, out bool excedeuLinhas)
    {
        excedeuLinhas = false;
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        long total = 0;
        foreach (var e in zip.Entries) total += e.Length;
        if (total > MaximoDescompactado || zip.Entries.Count > 200) return null;

        XDocument? Doc(string nome)
        {
            var entrada = zip.Entries.FirstOrDefault(e => string.Equals(e.FullName.TrimStart('/'), nome, StringComparison.OrdinalIgnoreCase));
            if (entrada is null) return null;
            var cfg = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersFromEntities = 0 };
            using var leitor = XmlReader.Create(entrada.Open(), cfg);
            return XDocument.Load(leitor);
        }

        var caminhoDaPlanilha = "xl/worksheets/sheet1.xml";
        var workbook = Doc("xl/workbook.xml");
        var idDaPrimeira = workbook?.Descendants(Ns + "sheet").FirstOrDefault()?.Attribute(NsRel + "id")?.Value;
        if (idDaPrimeira is not null && Doc("xl/_rels/workbook.xml.rels") is { } rels)
        {
            var alvo = rels.Descendants(NsPacote + "Relationship").FirstOrDefault(r => r.Attribute("Id")?.Value == idDaPrimeira)?.Attribute("Target")?.Value;
            if (alvo is not null) caminhoDaPlanilha = alvo.StartsWith('/') ? alvo.TrimStart('/') : "xl/" + alvo;
        }
        var planilha = Doc(caminhoDaPlanilha) ?? Doc("xl/worksheets/sheet1.xml");
        if (planilha is null) return null;

        var compartilhadas = Doc("xl/sharedStrings.xml")?.Descendants(Ns + "si")
            .Select(si => string.Concat(si.Descendants(Ns + "t").Where(t => t.Parent?.Name != Ns + "rPh").Select(t => t.Value))).ToList() ?? [];

        var linhas = new List<Celula[]>();
        foreach (var linha in planilha.Descendants(Ns + "row"))
        {
            if (linhas.Count >= MaximoDeLinhasLidas) { excedeuLinhas = true; return null; }
            var celulas = new List<Celula>();
            foreach (var c in linha.Elements(Ns + "c"))
            {
                var coluna = ColunaDe(c.Attribute("r")?.Value, celulas.Count);
                while (celulas.Count < coluna) celulas.Add(default);
                if (coluna > 200) continue;
                var tipo = c.Attribute("t")?.Value;
                var bruto = c.Element(Ns + "v")?.Value ?? "";
                Celula valor = tipo switch
                {
                    "s" => new(int.TryParse(bruto, NumberStyles.None, CultureInfo.InvariantCulture, out var ix) && ix < compartilhadas.Count ? compartilhadas[ix] : "", false),
                    "inlineStr" => new(string.Concat(c.Descendants(Ns + "t").Select(t => t.Value)), false),
                    "str" or "d" => new(bruto, false),
                    "b" or "e" => new("", false),
                    _ => new(bruto, bruto.Length > 0),
                };
                if (coluna == celulas.Count) celulas.Add(valor); else celulas[coluna] = valor;
            }
            linhas.Add([.. celulas]);
        }
        return linhas;
    }

    // "C9" -> 2 (coluna começando em 0); sem referência, segue a ordem das células
    private static int ColunaDe(string? referencia, int seguinte)
    {
        if (string.IsNullOrEmpty(referencia)) return seguinte;
        var n = 0;
        foreach (var ch in referencia)
        {
            if (!char.IsAsciiLetter(ch)) break;
            n = n * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
        }
        return n == 0 ? seguinte : n - 1;
    }

    // ── Montagem do extrato (CSV e XLSX) ─────────────────────────────────────

    private sealed record Colunas(int Linha, int Data, int Descricao, int Valor, int Credito, int Debito);

    public static bool Montar(List<Celula[]> linhas, out OfxExtrato? extrato, out string? erro)
    {
        extrato = null;
        var colunas = AcharColunas(linhas);
        if (colunas is null) { erro = ErroSemColunas; return false; }

        var transacoes = new List<OfxTransacao>();
        for (var i = colunas.Linha + 1; i < linhas.Count; i++)
        {
            var l = linhas[i];
            if (!TentarLerData(Pegar(l, colunas.Data), out var data)) continue;   // linha sem data (em branco, total, rodapé): não é movimentação

            decimal valor;
            if (colunas.Valor >= 0)
            {
                if (!TentarLerValorDaCelula(Pegar(l, colunas.Valor), out valor))
                {
                    erro = $"A linha {i + 1} do arquivo está com o valor inválido.";
                    return false;
                }
            }
            else
            {
                var temC = TentarLerValorDaCelula(Pegar(l, colunas.Credito), out var cred);
                var temD = TentarLerValorDaCelula(Pegar(l, colunas.Debito), out var deb);
                if (!temC && !temD) { erro = $"A linha {i + 1} do arquivo está com o valor inválido."; return false; }
                valor = Math.Abs(cred) - Math.Abs(deb);
            }

            var descricao = LimparDescricao(Pegar(l, colunas.Descricao).Texto);
            transacoes.Add(new OfxTransacao(valor < 0 ? "DEBIT" : "CREDIT", data, valor, null, null, descricao, ""));
            if (transacoes.Count > OfxParser.MaximoDeTransacoes)
            {
                erro = $"O arquivo tem movimentações demais (máximo de {OfxParser.MaximoDeTransacoes}). Baixe um período menor do extrato.";
                return false;
            }
        }
        if (transacoes.Count == 0) { erro = "Nenhuma movimentação foi encontrada neste arquivo."; return false; }

        var (inicio, fim) = PeriodoDoCabecalho(linhas.Take(colunas.Linha));
        extrato = new OfxExtrato(null, null, "BRL", inicio ?? transacoes.Min(t => t.Data), fim ?? transacoes.Max(t => t.Data), null, null, transacoes);
        erro = null;
        return true;
    }

    private static Celula Pegar(Celula[] linha, int coluna) => coluna >= 0 && coluna < linha.Length ? linha[coluna] : default;

    // Várias linhas do campo (Santander põe "Pix enviado" e o nome em linhas separadas) viram uma só, separadas por " - "
    public static string LimparDescricao(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "";
        var partes = texto.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(p => Regex.Replace(p.Trim(), @"\s+", " ", RegexOptions.None, LimiteDaRegex)).Where(p => p.Length > 0);
        return string.Join(" - ", partes);
    }

    private static Colunas? AcharColunas(List<Celula[]> linhas)
    {
        for (var i = 0; i < Math.Min(linhas.Count, LinhasProcurandoTitulos); i++)
        {
            var titulos = linhas[i].Select(c => ExtratoRegras.NormalizarTexto(c.Texto)).ToList();
            var data = titulos.FindIndex(t => t == "data" || t.StartsWith("data ") || t == "dt");
            var valor = titulos.FindIndex(t => t == "valor" || t.StartsWith("valor "));
            var credito = titulos.FindIndex(t => t == "credito" || t.StartsWith("credito "));
            var debito = titulos.FindIndex(t => t == "debito" || t.StartsWith("debito "));
            if (data < 0 || (valor < 0 && (credito < 0 || debito < 0))) continue;

            var descricao = titulos.FindIndex(t => t.Length > 0 && (t.Contains("descricao") || t.Contains("historico") || t.Contains("detalhe") || t == "lancamento" || t == "memo" || t.Contains("estabelecimento")));
            if (descricao < 0) descricao = titulos.FindIndex((data + 1) < titulos.Count ? data + 1 : 0, t => t.Length > 0);
            if (descricao < 0) continue;
            return new Colunas(i, data, descricao, valor, credito, debito);
        }
        return null;
    }

    // "Período do extrato;08/12/2026 a 14/12/2026" (ou parecido) no cabeçalho do banco: as duas primeiras datas encontradas
    private static (DateTime? Inicio, DateTime? Fim) PeriodoDoCabecalho(IEnumerable<Celula[]> cabecalho)
    {
        foreach (var linha in cabecalho)
        {
            var texto = string.Join(" ", linha.Select(c => c.Texto));
            if (!ExtratoRegras.NormalizarTexto(texto).Contains("periodo")) continue;
            var datas = DataNoTexto().Matches(texto).Select(m => TentarLerData(new Celula(m.Value, false), out var d) ? (DateTime?)d : null).Where(d => d is not null).Take(2).ToList();
            if (datas.Count == 2) return (datas[0], datas[1]);
        }
        return (null, null);
    }

    // ── Data e valor ─────────────────────────────────────────────────────────

    private static readonly string[] FormatosDeData = ["dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy", "d/M/yy", "yyyy-MM-dd", "dd-MM-yyyy", "d-M-yyyy", "dd.MM.yyyy", "yyyy/MM/dd"];

    // Texto (dd/MM/aaaa, aaaa-MM-dd, com ou sem hora) ou número serial do Excel. Só o dia importa: guarda ao meio-dia (UTC).
    public static bool TentarLerData(Celula celula, out DateTime data)
    {
        data = default;
        var texto = celula.Texto.Trim();
        if (texto.Length == 0) return false;

        if (celula.Numero && double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial))
        {
            if (serial is < 20_000 or > 80_000) return false;   // ~1954 a ~2119: fora disso não é data
            var d = new DateTime(1899, 12, 30).AddDays(Math.Floor(serial));
            data = new DateTime(d.Year, d.Month, d.Day, 12, 0, 0, DateTimeKind.Utc);
            return true;
        }

        var soData = texto.Split(' ', 'T')[0];
        if (!DateTime.TryParseExact(soData, FormatosDeData, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) || dt.Year < 1900) return false;
        data = new DateTime(dt.Year, dt.Month, dt.Day, 12, 0, 0, DateTimeKind.Utc);
        return true;
    }

    // Valor de uma célula. Número do XLSX vem com ponto decimal; texto do CSV vem no padrão brasileiro (1.234,56 ou -187,47).
    // Texto com um ponto e 3 dígitos depois ("1.234") é milhar, não decimal. Aceita "R$" e sinal no fim.
    public static bool TentarLerValorDaCelula(Celula celula, out decimal valor)
    {
        valor = 0;
        var t = celula.Texto.Trim();
        if (t.Length == 0) return false;
        if (celula.Numero) return decimal.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out valor) && Arredondar(ref valor);

        t = t.Replace("R$", "", StringComparison.OrdinalIgnoreCase).Replace(" ", "").Replace(" ", "");
        if (t.Length == 0) return false;
        var soPonto = !t.Contains(',') && t.Count(c => c == '.') == 1;
        if (soPonto && Regex.IsMatch(t, @"^[-+]?\d{1,3}\.\d{3}-?$", RegexOptions.None, LimiteDaRegex)) t = t.Replace(".", "");
        return OfxParser.TentarLerValor(t, out valor);
    }

    private static bool Arredondar(ref decimal v) { v = Math.Round(v, 2, MidpointRounding.AwayFromZero); return true; }

    [GeneratedRegex(@"\d{1,2}/\d{1,2}/\d{2,4}", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex DataNoTexto();
}
