namespace LojaApi.Domain.Chacara;

// Quanto de uma reserva cai em cada mês, contado por DIA (sem hora). As reservas ficam ao meio-dia (UTC) e os limites do mês à meia-noite:
// comparar com a hora faria uma reserva que começa no último dia do mês cair fora dele e os dias de quem atravessa o mês saírem errados.
public static class OcupacaoDoMesRegras
{
    // A reserva ocupa algum dia do mês (começa até o último dia e termina a partir do dia 1)
    public static bool TocaOMes(DateTime inicio, DateTime fim, DateTime primeiroDiaDoMes) =>
        inicio.Date < primeiroDiaDoMes.Date.AddMonths(1) && fim.Date >= primeiroDiaDoMes.Date;

    // Dias da reserva dentro do mês (início e fim inclusive); 0 se não toca o mês
    public static int DiasNoMes(DateTime inicio, DateTime fim, DateTime primeiroDiaDoMes)
    {
        var primeiro = primeiroDiaDoMes.Date;
        var ultimo = primeiro.AddMonths(1).AddDays(-1);
        var de = inicio.Date > primeiro ? inicio.Date : primeiro;
        var ate = fim.Date < ultimo ? fim.Date : ultimo;
        return Math.Max(0, (ate - de).Days + 1);
    }

    // Todos os dias da reserva (início e fim inclusive)
    public static int DiasDaReserva(DateTime inicio, DateTime fim) => (fim.Date - inicio.Date).Days + 1;

    // A parte de um valor (total, pago, pendente) que é daquele mês: valor × dias do mês ÷ dias da reserva (multiplica antes de dividir,
    // para não perder centavos com frações como 1/3).
    public static decimal ParteDoValor(decimal valor, DateTime inicio, DateTime fim, DateTime primeiroDiaDoMes)
    {
        var total = DiasDaReserva(inicio, fim);
        return total > 0 ? valor * DiasNoMes(inicio, fim, primeiroDiaDoMes) / total : 0;
    }
}
