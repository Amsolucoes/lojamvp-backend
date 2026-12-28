using LojaApi.Domain.Chacara;

namespace LojaApi.Tests.Domain.AggregatesModel.ChacaraTeste;

// Quanto de uma reserva cai em cada mês, por dia (as reservas ficam ao meio-dia UTC e o mês começa à meia-noite).
public class OcupacaoDoMesRegrasTests
{
    private static DateTime Meio(int ano, int mes, int dia) => new(ano, mes, dia, 12, 0, 0, DateTimeKind.Utc);
    private static DateTime Mes(int ano, int mes) => new(ano, mes, 1, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(2032, 12, 31, 2032, 12, 31, 2032, 12, true)]    // um dia, no último dia do mês
    [InlineData(2032, 2, 29, 2032, 2, 29, 2032, 2, true)]       // fevereiro bissexto
    [InlineData(2033, 2, 28, 2033, 2, 28, 2033, 2, true)]       // fevereiro comum
    [InlineData(2032, 4, 30, 2032, 4, 30, 2032, 4, true)]       // mês de 30 dias
    [InlineData(2032, 12, 31, 2033, 1, 2, 2033, 1, true)]       // começa em 31/12, ainda toca janeiro
    [InlineData(2032, 12, 31, 2032, 12, 31, 2033, 1, false)]    // um dia em 31/12 não toca janeiro
    [InlineData(2032, 7, 30, 2032, 8, 1, 2032, 8, true)]        // termina no dia 1
    [InlineData(2032, 7, 30, 2032, 8, 1, 2032, 9, false)]
    [InlineData(2032, 9, 1, 2032, 9, 1, 2032, 8, false)]        // um dia no dia 1 não toca o mês anterior
    [InlineData(2032, 9, 1, 2032, 9, 1, 2032, 9, true)]
    public void Toca_o_mes_por_dia(int ai, int mi, int di, int af, int mf, int df, int ano, int mes, bool esperado) =>
        Assert.Equal(esperado, OcupacaoDoMesRegras.TocaOMes(Meio(ai, mi, di), Meio(af, mf, df), Mes(ano, mes)));

    [Theory]
    [InlineData(2032, 12, 31, 2033, 1, 2, 2032, 12, 1)]         // 31/12 de uma reserva de 3 dias
    [InlineData(2032, 12, 31, 2033, 1, 2, 2033, 1, 2)]          // 01/01 e 02/01
    [InlineData(2032, 7, 30, 2032, 8, 1, 2032, 7, 2)]           // 30 e 31/07
    [InlineData(2032, 7, 30, 2032, 8, 1, 2032, 8, 1)]           // 01/08
    [InlineData(2032, 3, 30, 2032, 4, 2, 2032, 3, 2)]
    [InlineData(2032, 3, 30, 2032, 4, 2, 2032, 4, 2)]
    [InlineData(2032, 10, 1, 2032, 10, 3, 2032, 10, 3)]
    [InlineData(2032, 10, 1, 2032, 10, 3, 2032, 9, 0)]          // não toca: zero dias
    [InlineData(2032, 2, 29, 2032, 2, 29, 2032, 2, 1)]
    public void Dias_no_mes_contam_os_dias_inteiros_sem_olhar_a_hora(int ai, int mi, int di, int af, int mf, int df, int ano, int mes, int esperado) =>
        Assert.Equal(esperado, OcupacaoDoMesRegras.DiasNoMes(Meio(ai, mi, di), Meio(af, mf, df), Mes(ano, mes)));

    [Fact]
    public void Os_dias_de_todos_os_meses_somam_os_dias_da_reserva_e_as_partes_do_valor_somam_o_valor()
    {
        var inicio = Meio(2032, 12, 28);
        var fim = Meio(2033, 2, 3);          // atravessa três meses e a virada do ano (38 dias)

        var meses = new[] { Mes(2032, 12), Mes(2033, 1), Mes(2033, 2) };

        Assert.Equal(OcupacaoDoMesRegras.DiasDaReserva(inicio, fim), meses.Sum(m => OcupacaoDoMesRegras.DiasNoMes(inicio, fim, m)));
        Assert.Equal(3800m, meses.Sum(m => OcupacaoDoMesRegras.ParteDoValor(3800m, inicio, fim, m)));
    }

    [Fact]
    public void Parte_do_valor_multiplica_antes_de_dividir_e_nao_perde_centavos_em_tercos()
    {
        Assert.Equal(1000m, OcupacaoDoMesRegras.ParteDoValor(3000m, Meio(2032, 12, 31), Meio(2033, 1, 2), Mes(2032, 12)));
        Assert.Equal(2000m, OcupacaoDoMesRegras.ParteDoValor(3000m, Meio(2032, 12, 31), Meio(2033, 1, 2), Mes(2033, 1)));
        Assert.Equal(0m, OcupacaoDoMesRegras.ParteDoValor(3000m, Meio(2032, 12, 31), Meio(2033, 1, 2), Mes(2033, 3)));
    }
}
