using LojaApi.Domain.Financeiro;

namespace LojaApi.Tests.Domain.AggregatesModel.FinanceiroTeste;

public class ParcelamentoDoSaldoRegrasTests
{
    private static DateTime Utc(int ano, int mes, int dia, int hora = 0) => new(ano, mes, dia, hora, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(1, true)]
    [InlineData(0.01, true)]
    [InlineData(150.55, true)]
    [InlineData(0, false)]
    [InlineData(-5, false)]
    [InlineData(10.123, false)]   // mais de 2 casas decimais
    public void Valor_da_parcela_precisa_ser_positivo_e_em_centavos(double valor, bool esperado) =>
        Assert.Equal(esperado, ParcelamentoDoSaldoRegras.ValorDaParcelaValido((decimal)valor, 12));

    [Fact]
    public void Valor_da_parcela_nao_pode_estourar_o_limite_da_coluna_no_total()
    {
        Assert.True(ParcelamentoDoSaldoRegras.ValorDaParcelaValido(416_666_666.66m, 24));   // 9.999.999.999,84
        Assert.False(ParcelamentoDoSaldoRegras.ValorDaParcelaValido(416_666_666.67m, 24));  // 10.000.000.000,08
        Assert.True(ParcelamentoDoSaldoRegras.ValorDaParcelaValido(4_999_999_999.99m, 2));  // 9.999.999.999,98
        Assert.False(ParcelamentoDoSaldoRegras.ValorDaParcelaValido(5_000_000_000m, 2));
        Assert.True(ParcelamentoDoSaldoRegras.ValorDaParcelaValido(3_333_333_333.33m, 3));   // total exatamente 9.999.999.999,99
        Assert.False(ParcelamentoDoSaldoRegras.ValorDaParcelaValido(3_333_333_333.34m, 3));
    }

    [Fact]
    public void Total_e_juros_do_parcelamento()
    {
        var total = ParcelamentoDoSaldoRegras.TotalDoParcelamento(158.33m, 12);

        Assert.Equal(1899.96m, total);
        Assert.Equal(540.90m, ParcelamentoDoSaldoRegras.JurosDoParcelamento(1359.06m, total));
        Assert.Equal(-9.06m, ParcelamentoDoSaldoRegras.JurosDoParcelamento(1359.06m, 1350m));   // parcelas menores que o saldo: diferença negativa (só informativa)
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("pendente", true)]
    [InlineData("parcial", false)]
    [InlineData("pago", false)]
    [InlineData("financiada", false)]
    public void Fatura_so_aceita_parcelar_o_saldo_se_ainda_nao_foi_paga_nem_parcelada(string? status, bool esperado) =>
        Assert.Equal(esperado, ParcelamentoDoSaldoRegras.FaturaPermiteParcelar(status));

    // Cartão fecha dia 10 e vence dia 15: a fatura de jan/2033 cobre 11/12/2032 a 10/01/2033
    [Theory]
    [InlineData(2033, 1, 2033, 1, 10, true)]     // hoje é o último dia do ciclo (fecha no fim do dia)
    [InlineData(2033, 1, 2033, 1, 11, false)]    // ciclo de janeiro já fechou
    [InlineData(2033, 2, 2033, 1, 11, true)]     // ciclo de fevereiro ainda aberto
    [InlineData(2032, 12, 2033, 1, 11, false)]
    [InlineData(2033, 6, 2032, 1, 1, true)]
    public void Primeiro_mes_precisa_cair_num_ciclo_que_ainda_nao_fechou(int anoMes, int mes, int anoHoje, int mesHoje, int diaHoje, bool esperado) =>
        Assert.Equal(esperado, ParcelamentoDoSaldoRegras.PrimeiroMesValido(10, 15, new DateTime(anoMes, mes, 1), new DateTime(anoHoje, mesHoje, diaHoje, 18, 30, 0)));

    [Theory]
    [InlineData(1, 1, false)]       // data não informada (0001-01-01)
    [InlineData(1999, 12, false)]
    [InlineData(2000, 1, true)]
    [InlineData(2100, 12, true)]
    [InlineData(2101, 1, false)]
    [InlineData(9999, 12, false)]
    public void Primeiro_mes_fica_numa_faixa_razoavel_de_anos(int ano, int mes, bool esperado) =>
        Assert.Equal(esperado, ParcelamentoDoSaldoRegras.PrimeiroMesValido(10, 15, new DateTime(ano, mes, 1), new DateTime(2000, 1, 1)));

    [Fact]
    public void Data_da_parcela_e_o_inicio_do_ciclo_de_cada_mes_a_partir_da_primeira()
    {
        var primeira = new DateTime(2033, 2, 20);   // só mês/ano contam

        Assert.Equal(Utc(2033, 1, 11), ParcelamentoDoSaldoRegras.DataDaParcela(10, 15, primeira, 0));
        Assert.Equal(Utc(2033, 2, 11), ParcelamentoDoSaldoRegras.DataDaParcela(10, 15, primeira, 1));
        Assert.Equal(Utc(2033, 12, 11), ParcelamentoDoSaldoRegras.DataDaParcela(10, 15, primeira, 11));   // fatura de jan/2034
    }

    [Theory]
    [InlineData(10, 15)]
    [InlineData(25, 5)]
    [InlineData(31, 7)]
    [InlineData(1, 28)]
    public void Cada_parcela_cai_na_fatura_do_mes_pedido_para_qualquer_cartao(int fechamento, int vencimento)
    {
        var primeira = new DateTime(2033, 11, 1);

        for (int i = 0; i < 24; i++)
        {
            var data = ParcelamentoDoSaldoRegras.DataDaParcela(fechamento, vencimento, primeira, i);
            var fatura = CartaoRegras.VencimentoDaFaturaDaCompra(fechamento, vencimento, data);
            var esperado = primeira.AddMonths(i);
            Assert.Equal((esperado.Year, esperado.Month), (fatura.Year, fatura.Month));
        }
    }

    [Fact]
    public void Descricao_da_parcela_leva_o_nome_do_cartao_e_o_numero()
    {
        Assert.Equal("Parcelamento da fatura Itaú (3/12)", ParcelamentoDoSaldoRegras.DescricaoDaParcela("Itaú", 3, 12));
    }

    [Fact]
    public void Descricao_da_parcela_respeita_o_limite_de_150_caracteres_mantendo_o_numero()
    {
        var descricao = ParcelamentoDoSaldoRegras.DescricaoDaParcela(new string('X', 300), 12, 24);

        Assert.Equal(150, descricao.Length);
        Assert.EndsWith(" (12/24)", descricao);
        Assert.StartsWith("Parcelamento da fatura XXX", descricao);
    }

    [Fact]
    public void Observacao_resume_o_saldo_original_o_total_e_os_juros()
    {
        var obs = ParcelamentoDoSaldoRegras.ObservacaoDoParcelamento(1359.06m, 12, 158.33m);

        Assert.Equal("Parcelamento do saldo rotativo de R$ 1.359,06 em 12x de R$ 158,33 (total R$ 1.899,96; juros R$ 540,90).", obs);
        Assert.True(obs.Length <= 300);
    }

    [Fact]
    public void Observacao_com_diferenca_negativa_mostra_o_desconto()
    {
        var obs = ParcelamentoDoSaldoRegras.ObservacaoDoParcelamento(100m, 2, 40m);

        Assert.Equal("Parcelamento do saldo rotativo de R$ 100,00 em 2x de R$ 40,00 (total R$ 80,00; diferença -R$ 20,00).", obs);
    }
}
