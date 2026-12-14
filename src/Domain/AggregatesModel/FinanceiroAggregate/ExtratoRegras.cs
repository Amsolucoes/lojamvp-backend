using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace LojaApi.Domain.Financeiro;

// Regras puras da conciliação bancária (extrato OFX): situação das linhas, chave para não duplicar, texto normalizado e reversão.
public static class ExtratoRegras
{
    public const string Pendente = "pendente";
    public const string Conciliada = "conciliada";
    public const string Criada = "criada";
    public const string Ignorada = "ignorada";
    public static readonly string[] Situacoes = [Pendente, Conciliada, Criada, Ignorada];

    // Como a linha foi decidida (só informativo): pagou um pendente, ligou a um já pago, criou um lançamento ou ignorou
    public const string DecisaoPagou = "pagou";
    public const string DecisaoJaLancado = "ja_lancado";
    public const string DecisaoCriou = "criou";
    public const string DecisaoIgnorou = "ignorou";
    public const string DecisaoFatura = "fatura";
    public const string DecisaoTransferiu = "transferiu";
    public const string DecisaoTransferenciaJaRegistrada = "ja_registrada";

    public const int MaxDescricao = 200;
    public const int MaxChave = 160;

    // ── Chave para não duplicar ──────────────────────────────────────────────

    // Uma chave por transação, na mesma ordem. Com FITID "confiável" (todos presentes, diferentes entre si e com tamanho de identificador de
    // verdade) a chave é o FITID. Senão (banco que não manda, repete ou numera 1,2,3 a cada arquivo) é derivada, e estável entre arquivos:
    // dia + valor + descrição normalizada + "ordem" (quantas iguais já apareceram no arquivo).
    public static IReadOnlyList<string> ChavesDasTransacoes(IReadOnlyList<OfxTransacao> transacoes)
    {
        var confiavel = transacoes.All(t => t.FitId is { Length: >= 6 })
            && transacoes.Select(t => t.FitId).Distinct(StringComparer.Ordinal).Count() == transacoes.Count
            && transacoes.Select(t => t.FitId).Distinct(StringComparer.Ordinal).Count() > 0;

        var chaves = new List<string>(transacoes.Count);
        var vistas = new Dictionary<string, int>();
        foreach (var t in transacoes)
        {
            if (confiavel) { chaves.Add(ChaveDoFitId(t.FitId!)); continue; }
            var baseChave = $"{t.Data:yyyyMMdd}|{t.Valor.ToString("F2", CultureInfo.InvariantCulture)}|{Truncar(NormalizarTexto(t.Descricao), 60)}";
            vistas[baseChave] = vistas.TryGetValue(baseChave, out var n) ? n + 1 : 1;
            chaves.Add("D:" + baseChave + "|" + vistas[baseChave]);
        }
        return chaves;
    }

    private static string ChaveDoFitId(string fitId)
    {
        var chave = "F:" + fitId.Trim();
        if (chave.Length <= MaxChave) return chave;
        return "F:#" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fitId.Trim())));
    }

    public static string HashDoArquivo(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    public static string Truncar(string texto, int max) => texto.Length <= max ? texto : texto[..max];

    // ── Texto ────────────────────────────────────────────────────────────────

    // minúsculas, sem acento, só letras e números separados por um espaço
    public static string NormalizarTexto(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "";
        var sb = new StringBuilder(texto.Length);
        var ultimoEspaco = true;
        foreach (var c in texto.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) { sb.Append(char.ToLowerInvariant(c)); ultimoEspaco = false; }
            else if (!ultimoEspaco) { sb.Append(' '); ultimoEspaco = true; }
        }
        return sb.ToString().Trim();
    }

    // ── Decisões ─────────────────────────────────────────────────────────────

    // Só linha pendente pode ser decidida (conciliar, criar, ligar, ignorar)
    public static string? ValidarPodeDecidir(string situacao) =>
        situacao == Pendente ? null : "Esta linha do extrato já foi tratada. Atualize a tela.";

    public static string? ValidarPodeDesfazer(string situacao) =>
        situacao == Pendente ? "Esta linha do extrato ainda não foi tratada." : null;

    // O que a decisão deixou no lançamento (para saber, ao desfazer, se alguém mexeu depois)
    public sealed record EstadoDoLancamento(string Status, DateTime? PagoEm, Guid ContaBancariaId, decimal Valor, string Descricao, Guid? CategoriaId);

    // Só dá para desfazer se o lançamento continua como a decisão o deixou (senão perderíamos uma alteração do usuário)
    public static bool LancamentoContinuaIgual(EstadoDoLancamento atual, EstadoDoLancamento aoDecidir) => atual == aoDecidir;

    public const string MsgFaturaAlterada = "Esta fatura foi alterada depois da conciliação (por exemplo, paga ou parcelada de outro jeito). Para não perder a alteração, ajuste a fatura direto em Cartões e depois use \"Ignorar\" nesta linha.";
    public const string MsgTransferenciaAlterada = "Esta transferência foi alterada depois da conciliação. Para não perder a alteração, ajuste direto em Contas e depois use \"Ignorar\" nesta linha.";

    public const string MsgLancamentoAlterado = "Este lançamento foi alterado depois da conciliação. Para não perder a alteração, ajuste ou exclua o lançamento direto no Financeiro e depois use \"Ignorar\" nesta linha.";

    // Pode pagar/receber o lançamento com esta linha? (tipo combina com o sinal, está pendente e o valor é o mesmo ou aceito como parecido)
    public static string? ValidarLancamentoParaConciliar(string tipoLancamento, string statusLancamento, bool veioDeCartao, decimal valorLinha)
    {
        if (statusLancamento != "pendente") return "Este lançamento não está mais pendente. Atualize a tela.";
        if (veioDeCartao) return "Este lançamento é de cartão de crédito e não pode ser conciliado por aqui.";
        var esperado = TipoDoLancamento(valorLinha);
        return tipoLancamento == esperado ? null : esperado == "pagar"
            ? "Uma saída do extrato só pode pagar uma conta a pagar."
            : "Uma entrada do extrato só pode receber uma conta a receber.";
    }

    public static string TipoDoLancamento(decimal valorComSinal) => valorComSinal < 0 ? "pagar" : "receber";

    public static string? ValidarValorDaLinha(decimal valor) =>
        valor == 0 ? "Esta linha tem valor zero e não pode virar lançamento." : null;
}
