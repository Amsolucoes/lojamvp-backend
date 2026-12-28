using System.Globalization;
using System.Text;

namespace LojaApi.Domain.Financeiro;

// Regras puras do Financeiro (sem banco): nome de categoria, categorias padrão, ajuste de saldo e texto das transferências.
public static class FinanceiroRegras
{
    public const string AjusteTipoAjuste = "ajuste";

    // Nome sem maiúscula, acento e espaços nas pontas — duas categorias com o mesmo nome assim são a mesma
    public static string NormalizarNomeCategoria(string? nome)
    {
        var decomposto = (nome ?? "").Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        return new string(decomposto.Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark).ToArray());
    }

    // Duas categorias são a mesma se têm o mesmo nome normalizado e tipos compatíveis ("ambos" casa com qualquer um)
    public static bool CategoriaEquivalente(string nomeExistente, string tipoExistente, string nomeNovoNormalizado, string tipoNovo) =>
        NormalizarNomeCategoria(nomeExistente) == nomeNovoNormalizado && (tipoExistente == tipoNovo || tipoExistente == "ambos" || tipoNovo == "ambos");

    // Categoria nunca fica sem ícone: sem informar, vale a etiqueta. A coluna é varchar(4) e o banco conta caracteres (não bytes), então o limite é 4.
    public const string IconePadraoDaCategoria = "\U0001F3F7\uFE0F";   // 🏷️
    public const int MaxIconeDaCategoria = 4;

    public static string IconeDaCategoria(string? icone) => string.IsNullOrWhiteSpace(icone) ? IconePadraoDaCategoria : icone.Trim();

    // Mensagem de erro se o ícone informado não cabe na coluna (vazio é válido: vira o padrão)
    public static string? ValidarIconeDaCategoria(string? icone) =>
        string.IsNullOrWhiteSpace(icone) || icone.Trim().EnumerateRunes().Count() <= MaxIconeDaCategoria
            ? null
            : $"O ícone da categoria é longo demais. Use um emoji ou até {MaxIconeDaCategoria} caracteres.";

    // ── Transferência entre contas e movimentações da conta ──

    // A data informada da transferência pode ser até amanhã em UTC (quem está em UTC-4 à noite já está "no dia seguinte" para o servidor)
    public static string? ValidarDataDaTransferencia(DateTime data, DateTime agoraUtc) =>
        data.Date > agoraUtc.Date.AddDays(1) ? "A data da transferência não pode ser no futuro." : null;

    // Quando a transferência aconteceu: com data, o dia ao meio-dia UTC (não vira outro dia no fuso -4); sem data, agora
    public static DateTime MomentoDaTransferencia(DateTime? data, DateTime agoraUtc) =>
        data.HasValue ? LancamentosRegras.AoMeioDia(data.Value) : agoraUtc;

    // Valor da movimentação com sinal: entrada soma, saída subtrai; no ajuste a diferença já vem calculada e com sinal
    public static decimal ValorComSinalDaMovimentacao(string tipo, decimal valor) => tipo == "saida" ? -valor : valor;

    // Filtro por mês das movimentações: ano e mês só valem juntos. Devolve o intervalo [dia 1 00:00 UTC, dia 1 do mês seguinte 00:00 UTC)
    // ou o erro; sem nenhum dos dois não há filtro (tudo nulo).
    public static (string? Erro, DateTime? Inicio, DateTime? Fim) PeriodoDasMovimentacoes(int? ano, int? mes)
    {
        if (ano is null && mes is null) return (null, null, null);
        if (ano is null || mes is null) return ("Informe ano e mês juntos.", null, null);
        if (mes < 1 || mes > 12) return ("Mês inválido.", null, null);
        if (ano < 2000 || ano > 2100) return ("Ano inválido.", null, null);

        var inicio = new DateTime(ano.Value, mes.Value, 1, 0, 0, 0, DateTimeKind.Utc);
        return (null, inicio, inicio.AddMonths(1));
    }

    public const int MovimentacoesPorPaginaPadrao = 30;
    public const int MovimentacoesPorPaginaMaximo = 100;

    public static (int Pagina, int PorPagina) PaginarMovimentacoes(int pagina, int porPagina) =>
        (pagina < 1 ? 1 : pagina, porPagina < 1 ? MovimentacoesPorPaginaPadrao : Math.Min(porPagina, MovimentacoesPorPaginaMaximo));

    public static readonly (string Nome, string Tipo, string Icone)[] CategoriasPadrao =
    [
        ("Aluguel", "pagar", "🏠"),
        ("Água", "pagar", "💧"),
        ("Luz", "pagar", "💡"),
        ("Internet", "pagar", "📶"),
        ("Fornecedor", "pagar", "📦"),
        ("Salário/Folha", "pagar", "👤"),
        ("Impostos", "pagar", "🧾"),
        ("Mensalidade/Assinatura", "receber", "💳"),
        ("Venda avulsa", "receber", "🛒"),
        ("Outros", "ambos", "📁"),
    ];

    // O que fica registrado no ajuste de saldo: no tipo "ajuste" é a diferença até o novo saldo; nos demais, o valor informado (ou zero)
    public static decimal ValorDoAjuste(string tipo, decimal novoSaldo, decimal? valor, decimal saldoAtual) =>
        tipo == AjusteTipoAjuste ? novoSaldo - saldoAtual : valor ?? 0;

    // Texto do histórico das transferências entre contas: "Transferência para X — obs"
    public static string ObservacaoDaTransferencia(string preposicao, string nomeDaOutraConta, string? observacao) =>
        $"Transferência {preposicao} {nomeDaOutraConta}" + (string.IsNullOrWhiteSpace(observacao) ? "" : $" — {observacao}");
}
