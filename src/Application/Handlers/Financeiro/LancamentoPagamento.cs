using LojaApi.Models;

namespace LojaApi.Application.Financeiro;

// A regra de "pagar/receber" um lançamento, num lugar só: o botão Pagar/Receber (MarcarPagamentoCommandHandler) e a conciliação do extrato usam a mesma.
// O saldo da conta vem dos lançamentos com status "pago" (que não sejam NaoAfetaSaldo); por isso marcar como pago é o que "mexe" no saldo.
public static class LancamentoPagamento
{
    public static void MarcarComoPago(LancamentoFinanceiro lancamento, DateTime pagoEm)
    {
        lancamento.Status = "pago";
        lancamento.PagoEm = pagoEm;
    }

    public static void MarcarComoPendente(LancamentoFinanceiro lancamento)
    {
        lancamento.Status = "pendente";
        lancamento.PagoEm = null;
    }
}
