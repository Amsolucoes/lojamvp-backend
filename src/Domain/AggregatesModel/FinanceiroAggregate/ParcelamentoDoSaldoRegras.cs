using System.Globalization;

namespace LojaApi.Domain.Financeiro;

// Regras puras do parcelamento do saldo rotativo da fatura (o valor de cada parcela é o que o banco informou; o sistema NÃO calcula juros aqui):
// validação do valor, total e diferença para o saldo original, primeiro mês, data de cada parcela e textos.
public static class ParcelamentoDoSaldoRegras
{
    private const int LimiteDaDescricao = 150;
    private const decimal MaiorTotalDaColuna = 9_999_999_999.99m;   // decimal(12,2)

    private static readonly NumberFormatInfo Numero = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = ".", NumberNegativePattern = 1 };

    // Positivo, em centavos, e com o total (valor x parcelas) dentro do que a coluna do banco comporta
    public static bool ValorDaParcelaValido(decimal valorParcela, int parcelas) =>
        valorParcela > 0 && decimal.Round(valorParcela, 2) == valorParcela && valorParcela * parcelas <= MaiorTotalDaColuna;

    public static decimal TotalDoParcelamento(decimal valorParcela, int parcelas) => valorParcela * parcelas;

    // Total das parcelas menos o saldo original: são os juros do banco (informativo; pode ser negativo se o banco deu desconto)
    public static decimal JurosDoParcelamento(decimal saldoOriginal, decimal total) => total - saldoOriginal;

    // O saldo só pode ser parcelado enquanto a fatura onde ele está não foi paga, paga em parte nem financiada
    public static bool FaturaPermiteParcelar(string? statusDaFatura) => statusDaFatura is null or "pendente";

    // A 1ª parcela precisa cair num ciclo que ainda não fechou (o ciclo vale até o fim do dia de fechamento)
    // (anos fora de 2000 a 2100 são rejeitados: uma data não informada chega como 0001-01-01)
    public static bool PrimeiroMesValido(int diaFechamento, int diaVencimento, DateTime mesDaPrimeira, DateTime hoje)
    {
        if (mesDaPrimeira.Year is < 2000 or > 2100) return false;
        var vencimento = CartaoRegras.VencimentoDaFatura(diaVencimento, mesDaPrimeira.Year, mesDaPrimeira.Month);
        var (_, fim) = CartaoRegras.CicloDaFatura(diaFechamento, vencimento);
        return hoje.Date <= fim.Date;
    }

    // A parcela entra como compra no 1º dia do ciclo da fatura do mês (igual ao saldo rotativo), uma por mês a partir da primeira.
    // Com fechamento nos dias 29 a 31 o 1º dia do ciclo pode coincidir com o último do ciclo vizinho (meses mais curtos);
    // nesse caso usa o dia de fechamento, que sempre pertence só ao ciclo do mês.
    public static DateTime DataDaParcela(int diaFechamento, int diaVencimento, DateTime mesDaPrimeira, int indice)
    {
        var mes = new DateTime(mesDaPrimeira.Year, mesDaPrimeira.Month, 1).AddMonths(indice);
        var vencimento = CartaoRegras.VencimentoDaFatura(diaVencimento, mes.Year, mes.Month);
        var (inicio, fim) = CartaoRegras.CicloDaFatura(diaFechamento, vencimento);
        var cai = CartaoRegras.VencimentoDaFaturaDaCompra(diaFechamento, diaVencimento, inicio);
        return cai.Year == mes.Year && cai.Month == mes.Month ? inicio : fim;
    }

    // "Parcelamento da fatura Itaú (3/12)": o nome do cartão é cortado se precisar, para a descrição caber em 150 caracteres
    public static string DescricaoDaParcela(string nomeCartao, int numero, int total)
    {
        var sufixo = $" ({numero}/{total})";
        var prefixo = "Parcelamento da fatura ";
        var espaco = Math.Max(0, LimiteDaDescricao - prefixo.Length - sufixo.Length);
        var nome = nomeCartao.Length > espaco ? nomeCartao[..espaco] : nomeCartao;
        return $"{prefixo}{nome}{sufixo}";
    }

    public static string ObservacaoDoParcelamento(decimal saldoOriginal, int parcelas, decimal valorParcela)
    {
        var total = TotalDoParcelamento(valorParcela, parcelas);
        var diferenca = JurosDoParcelamento(saldoOriginal, total);
        var rotulo = diferenca < 0 ? "diferença" : "juros";
        return $"Parcelamento do saldo rotativo de {Moeda(saldoOriginal)} em {parcelas}x de {Moeda(valorParcela)} (total {Moeda(total)}; {rotulo} {Moeda(diferenca)}).";
    }

    // "R$ 1.359,06" / "-R$ 20,00", sem depender da cultura do servidor
    private static string Moeda(decimal valor) =>
        valor < 0 ? $"-R$ {(-valor).ToString("N2", Numero)}" : $"R$ {valor.ToString("N2", Numero)}";
}
