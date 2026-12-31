namespace LojaApi.Domain.Financeiro;

// Regras puras dos lançamentos financeiros (sem banco): vencimento, dia dos fixos, parcelamento e divisão em parcelas de cartão.
public static class LancamentosRegras
{
    public static readonly string[] FormasDePagamento = ["pix", "boleto", "debito", "credito", "dinheiro", "transferencia", "outro"];   // lista fechada (sem texto livre)

    public const string MensagemFormaPagamentoInvalida = "Forma de pagamento inválida. Use pix, boleto, débito, crédito, dinheiro, transferência ou outro.";

    // Texto livre -> forma conhecida (sem maiúscula/acento); vazio vira null; desconhecida devolve false
    public static bool TentarNormalizarFormaPagamento(string? texto, out string? forma)
    {
        forma = null;
        if (string.IsNullOrWhiteSpace(texto)) return true;
        var n = FinanceiroRegras.NormalizarNomeCategoria(texto);
        if (!FormasDePagamento.Contains(n)) return false;
        forma = n;
        return true;
    }

    // Forma gravada ao criar um lançamento: só vale se ele já nasce pago; pendente não guarda forma
    public static string? FormaGravadaAoCriar(bool jaPago, string? formaNormalizada) => jaPago ? formaNormalizada : null;

    // Forma ao EDITAR um lançamento. informada: null = campo ausente (mantém); vazio = limpa; valor = grava normalizado.
    // Só vale para lançamento pago: pendente ignora o que veio (e mantém o que tem). Forma desconhecida devolve false (vale até para pendente).
    public static bool TentarDecidirFormaAoEditar(string? informada, string statusAtual, string? formaAtual, out string? formaFinal)
    {
        formaFinal = formaAtual;
        if (informada is null) return true;
        if (!TentarNormalizarFormaPagamento(informada, out var normalizada)) return false;
        if (statusAtual == "pago") formaFinal = normalizada;
        return true;
    }

    public const int MinParcelasParcelamento = 2;
    public const int MaxParcelasParcelamento = 120;
    public const int MinTotalAlterado = 1;
    public const int MaxTotalAlterado = 360;
    public const int MaxParcelasNoCartao = 24;
    public const int DiaPadraoDoFixo = 10;

    // Vencimentos e datas de pagamento escolhidas pelo usuário ficam ao meio-dia (UTC), para não "virar o dia" por fuso
    public static DateTime AoMeioDia(DateTime data) => DateTime.SpecifyKind(data.Date, DateTimeKind.Utc).AddHours(12);

    // PagoEm de um lançamento criado já pago: o dia informado ao meio-dia (ex.: despesa paga ontem, cadastrada hoje). Não existe pagamento no futuro:
    // se a data informada é depois de hoje (em UTC; "hoje" ou "ontem" valem, por causa do fuso de quem cadastra), usa o instante atual. Pendente: null.
    public static DateTime? PagoEmAoCriar(bool jaPago, DateTime dataInformada, DateTime agoraUtc) =>
        !jaPago ? null : dataInformada.Date <= agoraUtc.Date ? AoMeioDia(dataInformada) : agoraUtc;

    // Dia de vencimento do fixo: de 1 a 28 (para existir em todo mês); fora disso vale 10
    public static int DiaDoFixo(int dia) => dia is >= 1 and <= 28 ? dia : DiaPadraoDoFixo;

    // Total de parcelas do parcelamento: se há data fim, são os meses entre o primeiro vencimento e ela (inclusive); senão, o informado
    public static int TotalDeParcelas(DateTime primeiroVencimento, DateTime? dataFim, int? totalInformado) =>
        dataFim.HasValue
            ? ((dataFim.Value.Year - primeiroVencimento.Year) * 12) + (dataFim.Value.Month - primeiroVencimento.Month) + 1
            : totalInformado ?? 0;

    public static bool TotalDeParcelasValido(int total) => total is >= MinParcelasParcelamento and <= MaxParcelasParcelamento;

    public static bool TotalAlteradoValido(int total) => total is >= MinTotalAlterado and <= MaxTotalAlterado;

    // Mantém o mês e troca o dia do vencimento (limitado ao último dia do mês), ao meio-dia
    public static DateTime ReajustarDia(DateTime vencimento, int novoDia)
    {
        var diasNoMes = DateTime.DaysInMonth(vencimento.Year, vencimento.Month);
        return new DateTime(vencimento.Year, vencimento.Month, Math.Min(novoDia, diasNoMes), 12, 0, 0, DateTimeKind.Utc);
    }

    public static DateTime PrimeiroDiaDoMes(DateTime data) => new(data.Year, data.Month, 1, 0, 0, 0, DateTimeKind.Utc);

    // Divide o valor em N parcelas de cartão: a última absorve os centavos da divisão
    public static decimal[] ValoresDasParcelasDoCartao(decimal valor, int parcelas)
    {
        var valorParcela = Math.Round(valor / parcelas, 2);
        var valores = new decimal[parcelas];
        for (int i = 0; i < parcelas; i++)
            valores[i] = i == parcelas - 1 ? valor - valorParcela * (parcelas - 1) : valorParcela;
        return valores;
    }
}
