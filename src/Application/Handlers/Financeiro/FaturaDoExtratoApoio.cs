using LojaApi.Domain.Financeiro;
using LojaApi.Models;

namespace LojaApi.Application.Financeiro;

// Situação de uma fatura de cartão num mês, do jeito que o pagamento a enxerga: compras do ciclo, o que já foi adiantado e as parcelas de
// financiamento antigo que vencem no mês. "Devido" é o que falta pagar (mesma conta do PagarFaturaCommandHandler).
// TotalDaFatura é o total que a tela mostra (compras + todas as parcelas que vencem no mês): o limite do adiantamento.
public sealed record SituacaoDaFatura(FaturaCartao? Fatura, DateTime Vencimento, decimal TotalCompras, decimal Antecipado, decimal ParcelasDoMes, decimal Devido, decimal TotalDaFatura);

internal static class FaturaDoExtratoApoio
{
    public static async Task<SituacaoDaFatura> CalcularAsync(IFaturasRepository faturas, CartaoCredito cartao, int ano, int mes)
    {
        var vencimento = CartaoRegras.VencimentoDaFatura(cartao.DiaVencimento, ano, mes);
        var (inicio, fim) = CartaoRegras.CicloDaFatura(cartao.DiaFechamento, vencimento);
        var totalCompras = await faturas.SomarComprasDoCicloAsync(cartao.Id, inicio, fim);
        var fatura = await faturas.ObterFaturaPorReferenciaAsync(cartao.Id, new DateTime(ano, mes, 1, 0, 0, 0, DateTimeKind.Utc));
        var antecipado = fatura is null ? 0m : await faturas.SomarAntecipadosAsync(fatura.Id);
        var parcelas = (await faturas.ListarParcelasPendentesDoMesAsync(cartao.Id, ano, mes)).Sum(p => p.Valor);
        var todasAsParcelas = (await faturas.ListarParcelasDoMesAsync(cartao.Id, ano, mes)).Sum(p => p.Valor);
        return new SituacaoDaFatura(fatura, vencimento, totalCompras, antecipado, parcelas, totalCompras - antecipado + parcelas, FaturaRegras.TotalDaFatura(totalCompras, todasAsParcelas));
    }

    public static string TextoDoStatus(string status) => status switch
    {
        "pago" => "paga",
        "parcial" => "paga em parte",
        "financiada" => "parcelada",
        _ => status,
    };
}
