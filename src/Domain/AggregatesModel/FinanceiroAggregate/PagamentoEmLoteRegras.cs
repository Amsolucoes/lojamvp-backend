using System.Globalization;

namespace LojaApi.Domain.Financeiro;

// Regras puras de "pagar contas em lote" (sem banco): desconto, juros, multa e taxa (e o acréscimo antigo "juros/multa"), datas, divisão do pagamento em mais de uma conta
// e parcelas no cartão. O handler (Application) busca os dados, chama estas regras e grava.
public static class PagamentoEmLoteRegras
{
    public const string FormaConta = "conta";
    public const string FormaCartao = "cartao";
    public const string ModoAvulsa = "avulsa";
    public const string NomeCategoriaJuros = "Juros";
    public const string NomeCategoriaMultas = "Multas";
    public const string NomeCategoriaTaxas = "Taxas";
    public const string NomeCategoriaDescontos = "Descontos obtidos";
    public const int TamanhoMaximoDaDescricao = 150;

    // ── Valores ──────────────────────────────────────────────────────────────

    // Valor informado (acréscimo ou parte de divisão) em duas casas
    public static decimal ArredondarValor(decimal valor) => Math.Round(valor, 2);

    public static string? ValidarAcrescimo(decimal acrescimo) =>
        acrescimo < 0 ? "O juros/multa não pode ser negativo." : null;

    // Primeiro erro entre os valores opcionais do pagamento (acréscimo antigo, juros, multa, taxa e desconto); null quando todos são zero ou positivos
    public static string? ValidarValoresAdicionais(decimal acrescimo, decimal juros, decimal multa, decimal taxa, decimal desconto) =>
        ValidarAcrescimo(acrescimo)
        ?? (juros < 0 ? "O juros não pode ser negativo." : null)
        ?? (multa < 0 ? "A multa não pode ser negativa." : null)
        ?? (taxa < 0 ? "A taxa não pode ser negativa." : null)
        ?? (desconto < 0 ? "O desconto não pode ser negativo." : null);

    // O desconto reduz o que se paga: não pode passar do valor total das contas (valores já em duas casas)
    public static string? ValidarDesconto(decimal desconto, decimal totalDasContas) =>
        desconto > totalDasContas
            ? $"O desconto não pode ser maior que o valor das contas ({totalDasContas.ToString("0.00", CultureInfo.InvariantCulture)})."
            : null;

    // No cartão não há como "devolver" dinheiro numa compra parcelada: o desconto só vale pagando pela conta
    public static string? ValidarDescontoNaForma(string forma, decimal desconto) =>
        forma == FormaCartao && desconto > 0
            ? "O desconto só vale para pagar pela conta. No cartão, ajuste o valor da conta antes de pagar."
            : null;

    // Um valor a mais pago junto com as contas (juros, multa, taxa ou o acréscimo antigo) e a categoria em que ele é lançado
    public record ItemAdicional(string Rotulo, string Categoria, decimal Valor);

    // Só os que ficam maiores que zero (depois de arredondar), sempre na ordem: acréscimo antigo, juros, multa, taxa
    public static IReadOnlyList<ItemAdicional> ItensAdicionais(decimal acrescimo, decimal juros, decimal multa, decimal taxa) =>
        new ItemAdicional[]
        {
            new("Juros/multa", NomeCategoriaJuros, ArredondarValor(acrescimo)),
            new("Juros", NomeCategoriaJuros, ArredondarValor(juros)),
            new("Multa", NomeCategoriaMultas, ArredondarValor(multa)),
            new("Taxa", NomeCategoriaTaxas, ArredondarValor(taxa)),
        }.Where(i => i.Valor > 0).ToList();

    // O que sai da conta bancária: valor das contas − desconto + acréscimos (juros, multa, taxa e o acréscimo antigo)
    public static decimal ValorFinal(decimal totalDasContas, decimal desconto, IEnumerable<ItemAdicional> itens) =>
        totalDasContas - desconto + itens.Sum(i => i.Valor);

    // A forma de pagamento (pix, boleto...) só vale quando se paga pela conta; no cartão a forma já é o crédito
    public static string? FormaDePagamentoGravada(string forma, string? formaNormalizada) =>
        forma == FormaConta ? formaNormalizada : null;

    // ── Datas ────────────────────────────────────────────────────────────────

    // Data usada em vencimentos e compras criados pelo lote: o dia escolhido (ou hoje) ao meio-dia
    public static DateTime DataBase(DateTime? data, DateTime agora) => LancamentosRegras.AoMeioDia(data ?? agora);

    // Quando o pagamento aconteceu: no dia escolhido, ao meio-dia; sem data escolhida, o instante exato
    public static DateTime PagoEm(DateTime? data, DateTime agora) => data.HasValue ? LancamentosRegras.AoMeioDia(data.Value) : agora;

    // ── Descrições ───────────────────────────────────────────────────────────

    public static string DescricaoDoAcrescimo(IReadOnlyList<string> descricoesDasContas) => DescricaoDoItem("Juros/multa", descricoesDasContas);

    // "Juros - Energia" (uma conta) ou "Juros - 3 contas"; vale para Juros, Multa, Taxa e Desconto
    public static string DescricaoDoItem(string rotulo, IReadOnlyList<string> descricoesDasContas) =>
        Cortar(descricoesDasContas.Count == 1
            ? $"{rotulo} - {descricoesDasContas[0]}"
            : $"{rotulo} - {descricoesDasContas.Count} contas");

    public static string DescricaoDaParte(string descricaoBase, int numero, int total) =>
        Cortar($"{descricaoBase} (parte {numero}/{total})");

    private static string Cortar(string texto) =>
        texto.Length <= TamanhoMaximoDaDescricao ? texto : texto[..TamanhoMaximoDaDescricao];

    // ── Divisão do pagamento em mais de uma conta bancária ───────────────────

    // Devolve a mensagem do primeiro erro; null quando não há divisão (qtdPartes = 0) ou quando ela é permitida
    public static string? ValidarDivisao(string forma, int qtdPartes, int qtdLancamentos, string? modoDoLancamento)
    {
        if (qtdPartes == 0) return null;
        if (forma != FormaConta) return "A divisão do pagamento só vale para pagar pela conta.";
        if (qtdPartes < 2) return "Para dividir, informe ao menos duas contas.";
        if (qtdLancamentos != 1 || modoDoLancamento != ModoAvulsa) return "Só é possível dividir o pagamento de uma conta avulsa por vez.";
        return null;
    }

    public static string? ValidarValorDaParte(decimal valor) =>
        valor <= 0 ? "O valor de cada parte deve ser maior que zero." : null;

    public static string? ValidarSomaDasPartes(IEnumerable<decimal> partes, decimal valorDaConta) =>
        partes.Sum() != valorDaConta
            ? $"A soma das partes deve ser igual ao valor da conta ({valorDaConta.ToString("0.00", CultureInfo.InvariantCulture)})."
            : null;

    // ── Pagamento no cartão de crédito ───────────────────────────────────────

    public static string? ValidarParcelasNoCartao(int parcelas) =>
        parcelas < 1 || parcelas > LancamentosRegras.MaxParcelasNoCartao
            ? $"Escolha entre 1 e {LancamentosRegras.MaxParcelasNoCartao} parcelas."
            : null;

    // Uma compra do cartão gerada a partir de uma conta paga no cartão
    public record ParcelaDoCartao(string Descricao, decimal Valor, DateTime DataCompra, bool Parcelada, int? NumeroParcela, int? TotalParcelas);

    // À vista: uma compra avulsa com a descrição original. Parcelado: "descrição (i/n)", uma por mês, e a última absorve os centavos
    public static IReadOnlyList<ParcelaDoCartao> ParcelasDoCartao(string descricao, decimal valor, int parcelas, DateTime dataBase)
    {
        if (parcelas == 1) return [new(descricao, valor, dataBase, false, null, null)];

        var valores = LancamentosRegras.ValoresDasParcelasDoCartao(valor, parcelas);
        var lista = new List<ParcelaDoCartao>(parcelas);
        for (int i = 0; i < parcelas; i++)
            lista.Add(new($"{descricao} ({i + 1}/{parcelas})", valores[i], dataBase.AddMonths(i), true, i + 1, parcelas));
        return lista;
    }
}
