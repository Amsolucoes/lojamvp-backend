using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LojaApi.Domain.Financeiro;

// Uma transação do extrato (<STMTTRN>). Data é só o DIA, guardada ao meio-dia (UTC) como o resto do sistema.
// Valor tem sinal: negativo = saiu da conta, positivo = entrou.
public sealed record OfxTransacao(string Tipo, DateTime Data, decimal Valor, string? FitId, string? NumeroCheque, string Nome, string Memo)
{
    // Texto que o usuário vê: NAME e MEMO juntos (sem repetir quando são iguais)
    public string Descricao
    {
        get
        {
            var n = Nome.Trim();
            var m = Memo.Trim();
            if (n.Length == 0) return m;
            if (m.Length == 0 || string.Equals(n, m, StringComparison.OrdinalIgnoreCase)) return n;
            return $"{n} - {m}";
        }
    }
}

public sealed record OfxExtrato(string? BancoId, string? ContaId, string? Moeda, DateTime? Inicio, DateTime? Fim, decimal? SaldoFinal, DateTime? DataSaldoFinal, IReadOnlyList<OfxTransacao> Transacoes);

// Leitor de OFX escrito por nós (sem biblioteca): aceita OFX 1.x (SGML, tags sem fechamento) e 2.x (XML),
// em UTF-8 ou Windows-1252/Latin-1. Puro (sem I/O): recebe os bytes ou o texto e devolve o extrato ou uma mensagem em português.
public static partial class OfxParser
{
    public const int TamanhoMaximoBytes = 2 * 1024 * 1024;
    public const int MaximoDeTransacoes = 5000;
    private static readonly TimeSpan LimiteDaRegex = TimeSpan.FromSeconds(2);   // arquivo malicioso não pode travar o servidor

    public static bool TentarLer(byte[] bytes, out OfxExtrato? extrato, out string? erro)
    {
        extrato = null;
        if (bytes.Length == 0) { erro = "O arquivo está vazio."; return false; }
        if (bytes.Length > TamanhoMaximoBytes) { erro = "O arquivo é grande demais (máximo de 2 MB). Baixe um período menor do extrato."; return false; }
        try { return TentarLerTexto(Decodificar(bytes), out extrato, out erro); }
        catch (RegexMatchTimeoutException)
        {
            erro = "Não foi possível ler este arquivo (ele demorou demais para ser processado). Baixe o extrato de novo no formato OFX.";
            return false;
        }
    }

    // Lê o texto já decodificado
    public static bool TentarLerTexto(string texto, out OfxExtrato? extrato, out string? erro)
    {
        extrato = null;
        if (string.IsNullOrWhiteSpace(texto) || !texto.Contains("<OFX", StringComparison.OrdinalIgnoreCase) || !texto.Contains("<STMTTRN", StringComparison.OrdinalIgnoreCase) && !texto.Contains("<BANKTRANLIST", StringComparison.OrdinalIgnoreCase))
        {
            erro = "Este arquivo não parece ser um extrato OFX. Baixe o extrato no internet banking escolhendo o formato OFX (às vezes chamado de \"Money\" ou \"Quicken\").";
            return false;
        }

        string? banco = null, conta = null, moeda = null; DateTime? inicio = null, fim = null, dataSaldo = null; decimal? saldo = null;
        var transacoes = new List<OfxTransacao>();
        Dictionary<string, string>? atual = null;
        var dentroDoSaldo = false;

        foreach (Match m in TagRegex().Matches(texto))
        {
            var fecha = m.Groups[1].Value == "/";
            var tag = m.Groups[2].Value.ToUpperInvariant();
            var valor = Desescapar(m.Groups[3].Value.Trim());

            if (tag == "STMTTRN")
            {
                if (atual is not null) { if (!Adicionar(transacoes, atual, out erro)) return false; atual = null; }
                if (!fecha) atual = [];
                continue;
            }
            if (tag is "BANKTRANLIST" or "STMTRS" or "CCSTMTRS" or "STMTTRNRS")
            {
                if (atual is not null) { if (!Adicionar(transacoes, atual, out erro)) return false; atual = null; }
                continue;
            }
            if (tag == "LEDGERBAL") { dentroDoSaldo = !fecha; continue; }
            if (fecha || valor.Length == 0) continue;

            if (atual is not null) { atual[tag] = valor; continue; }

            switch (tag)
            {
                case "BANKID": banco ??= valor; break;
                case "ACCTID": conta ??= valor; break;
                case "CURDEF": moeda ??= valor; break;
                case "DTSTART": inicio ??= TentarLerData(valor, out var di) ? di : null; break;
                case "DTEND": fim ??= TentarLerData(valor, out var df) ? df : null; break;
                case "BALAMT" when dentroDoSaldo && saldo is null: saldo = TentarLerValor(valor, out var s) ? s : null; break;
                case "DTASOF" when dentroDoSaldo && dataSaldo is null: dataSaldo = TentarLerData(valor, out var ds) ? ds : null; break;
            }
        }
        if (atual is not null && !Adicionar(transacoes, atual, out erro)) return false;

        if (transacoes.Count == 0) { erro = "Nenhuma movimentação foi encontrada neste arquivo."; return false; }
        if (transacoes.Count > MaximoDeTransacoes)
        {
            erro = $"O arquivo tem movimentações demais (máximo de {MaximoDeTransacoes}). Baixe um período menor do extrato.";
            return false;
        }

        erro = null;
        extrato = new OfxExtrato(banco, conta, moeda, inicio, fim, saldo, dataSaldo, transacoes);
        return true;
    }

    private static bool Adicionar(List<OfxTransacao> lista, Dictionary<string, string> campos, out string? erro)
    {
        var numero = lista.Count + 1;
        if (!campos.TryGetValue("DTPOSTED", out var data) || !TentarLerData(data, out var d))
        {
            erro = $"A movimentação {numero} do arquivo está com a data inválida.";
            return false;
        }
        if (!campos.TryGetValue("TRNAMT", out var amt) || !TentarLerValor(amt, out var valor))
        {
            erro = $"A movimentação {numero} do arquivo está com o valor inválido.";
            return false;
        }
        campos.TryGetValue("TRNTYPE", out var tipo);
        campos.TryGetValue("FITID", out var fit);
        campos.TryGetValue("CHECKNUM", out var cheque);
        campos.TryGetValue("NAME", out var nome);
        campos.TryGetValue("MEMO", out var memo);
        lista.Add(new OfxTransacao(tipo ?? "", d, valor, string.IsNullOrWhiteSpace(fit) ? null : fit, string.IsNullOrWhiteSpace(cheque) ? null : cheque, nome ?? "", memo ?? ""));
        erro = null;
        return true;
    }

    // AAAAMMDD, AAAAMMDDHHMMSS, AAAAMMDDHHMMSS.XXX e com fuso [-3:BRT]. Só o DIA importa: não convertemos fuso (evita "virar o dia").
    public static bool TentarLerData(string? texto, out DateTime data)
    {
        data = default;
        var t = (texto ?? "").Trim();
        if (t.Length < 8) return false;
        for (var i = 0; i < 8; i++) if (!char.IsAsciiDigit(t[i])) return false;
        if (t.Length > 8 && !char.IsAsciiDigit(t[8]) && t[8] is not ('.' or '[')) return false;
        var ano = int.Parse(t.AsSpan(0, 4), CultureInfo.InvariantCulture);
        var mes = int.Parse(t.AsSpan(4, 2), CultureInfo.InvariantCulture);
        var dia = int.Parse(t.AsSpan(6, 2), CultureInfo.InvariantCulture);
        if (ano < 1900 || mes is < 1 or > 12 || dia < 1 || dia > DateTime.DaysInMonth(ano, mes)) return false;
        data = new DateTime(ano, mes, dia, 12, 0, 0, DateTimeKind.Utc);
        return true;
    }

    // "-1234.56", "-1234,56", "1.234,56", "1,234.56", "+10". Negativo = saída. Arredonda para centavos.
    public static bool TentarLerValor(string? texto, out decimal valor)
    {
        valor = 0;
        var t = (texto ?? "").Trim().Replace(" ", "");
        if (t.Length == 0) return false;
        var negativo = false;
        if (t[0] is '-' or '+') { negativo = t[0] == '-'; t = t[1..]; }
        else if (t[^1] == '-') { negativo = true; t = t[..^1]; }
        if (t.Length == 0 || !t.All(c => char.IsAsciiDigit(c) || c is '.' or ',') || !t.Any(char.IsAsciiDigit)) return false;

        var ultimoPonto = t.LastIndexOf('.');
        var ultimaVirgula = t.LastIndexOf(',');
        char? decimalSep = null;
        if (ultimoPonto >= 0 && ultimaVirgula >= 0) decimalSep = ultimoPonto > ultimaVirgula ? '.' : ',';
        else if (ultimoPonto >= 0 && t.Count(c => c == '.') == 1) decimalSep = '.';
        else if (ultimaVirgula >= 0 && t.Count(c => c == ',') == 1) decimalSep = ',';
        else if (ultimoPonto >= 0 || ultimaVirgula >= 0) decimalSep = null; // vários iguais: são separadores de milhar

        string limpo;
        if (decimalSep is { } sep)
        {
            var pos = t.LastIndexOf(sep);
            var inteiro = new string(t[..pos].Where(char.IsAsciiDigit).ToArray());
            var fracao = t[(pos + 1)..];
            if (!fracao.All(char.IsAsciiDigit)) return false;
            limpo = (inteiro.Length == 0 ? "0" : inteiro) + "." + (fracao.Length == 0 ? "0" : fracao);
        }
        else limpo = new string(t.Where(char.IsAsciiDigit).ToArray());

        if (!decimal.TryParse(limpo, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v)) return false;
        v = Math.Round(v, 2, MidpointRounding.AwayFromZero);
        valor = negativo ? -v : v;
        return true;
    }

    // UTF-8 se for válido (ou se o cabeçalho disser); senão Windows-1252 (o "Latin-1" dos bancos brasileiros)
    public static string Decodificar(byte[] bytes)
    {
        var inicio = Encoding.Latin1.GetString(bytes, 0, Math.Min(bytes.Length, 2000));
        var cabecalho = inicio.Contains("<OFX", StringComparison.OrdinalIgnoreCase) ? inicio[..inicio.IndexOf("<OFX", StringComparison.OrdinalIgnoreCase)] : inicio;
        var declaraUtf8 = Regex.IsMatch(cabecalho, @"(CHARSET\s*:\s*UTF-?8|ENCODING\s*[:=]\s*[""']?UTF-?8)", RegexOptions.IgnoreCase, LimiteDaRegex);
        var declaraLatin = Regex.IsMatch(cabecalho, @"(CHARSET\s*:\s*(1252|8859-?1|ISO-?8859-?1|LATIN-?1)|ENCODING\s*[:=]\s*[""']?(ISO-?8859-?1|WINDOWS-?1252|LATIN-?1))", RegexOptions.IgnoreCase, LimiteDaRegex);

        var texto = declaraLatin && !declaraUtf8 ? Windows1252().GetString(bytes) : null;
        if (texto is null)
        {
            try { texto = new UTF8Encoding(false, true).GetString(bytes); }
            catch (DecoderFallbackException) { texto = Windows1252().GetString(bytes); }
        }
        return texto.TrimStart('﻿');
    }

    private static Encoding Windows1252()
    {
        try { return CodePagesEncodingProvider.Instance.GetEncoding(1252) ?? Encoding.Latin1; }
        catch (ArgumentException) { return Encoding.Latin1; }
    }

    private static string Desescapar(string s) =>
        s.Contains('&') ? s.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&apos;", "'").Replace("&amp;", "&") : s;

    // <TAG>valor  |  </TAG>  — tanto no SGML (sem fechar) quanto no XML
    [GeneratedRegex(@"<(/?)([A-Za-z][A-Za-z0-9_.]*)\s*/?>([^<]*)", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex TagRegex();
}
