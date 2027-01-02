using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Adiantar o pagamento de uma fatura: o limite é o MESMO total que a tela da fatura mostra (compras do ciclo + parcelas de financiamento antigo que vencem no mês),
// não só as compras. Cartão: fecha dia 9 e vence dia 14; a fatura de dez/2026 cobre as compras de 10/11 a 09/12.
[Collection(ColecaoApi.Nome)]
public class FinanceiroAntecipadoComParcelasApiTests(ApiFixture api)
{
    private const string AcimaDoTotal = "O valor adiantado não pode ultrapassar o total da fatura.";

    private static async Task<(int, string)> Erro(Task<Resposta> r) { var x = await r; return (x.Codigo, x.Erro); }
    private static DateTime Utc(int a, int m, int d) => new(a, m, d, 12, 0, 0, DateTimeKind.Utc);

    private async Task<(LojaTeste Loja, Guid Conta, Guid Cartao)> CenarioAsync(decimal compras = 300m)
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Principal", 5000m);
        var r = await loja.Painel.Post($"{Rota}/cartoes", new { nome = "Mercado Pago", limite = 9000m, diaFechamento = 9, diaVencimento = 14, contaBancariaId = conta, taxaJurosMensal = 0m });
        var cartao = r.Json.GetProperty("id").GetGuid();
        await loja.CompraNoCartaoAsync(cartao, compras, "2026-11-20", "Compra de novembro");
        return (loja, conta, cartao);
    }

    private static Task<Resposta> Adiantar(LojaTeste loja, Guid cartao, Guid conta, decimal valor) =>
        loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/antecipado?ano=2026&mes=12", new { valor, data = "2025-01-08", contaBancariaId = conta });

    private static async Task<(decimal Total, decimal Antecipado, decimal Restante)> TelaAsync(LojaTeste loja, Guid cartao)
    {
        var f = (await loja.Painel.Get($"{Rota}/cartoes/{cartao}/fatura?ano=2026&mes=12")).Json;
        return (f.GetProperty("total").GetDecimal(), f.GetProperty("totalAntecipado").GetDecimal(), f.GetProperty("restante").GetDecimal());
    }

    [FatoIntegracao]
    public async Task Adiantar_o_restante_inteiro_de_uma_fatura_com_parcela_de_financiamento_e_aceito()
    {
        // O caso do app: total R$ 459,04 (compras 300 + parcela 159,04), já adiantado 156,04, falta 303,00
        var (loja, conta, cartao) = await CenarioAsync(300m);
        await api.ParcelaDeFinanciamentoNoBancoAsync(loja.Id, conta, cartao, Utc(2026, 12, 14), 159.04m);
        Assert.Equal(200, (await Adiantar(loja, cartao, conta, 156.04m)).Codigo);
        Assert.Equal((459.04m, 156.04m, 303.00m), await TelaAsync(loja, cartao));

        var r = await Adiantar(loja, cartao, conta, 303.00m);

        Assert.Equal(200, r.Codigo);
        Assert.Equal((459.04m, 459.04m, 0m), await TelaAsync(loja, cartao));
        var fatura = Assert.Single(await api.FaturasDoCartaoNoBancoAsync(cartao));
        Assert.Equal([156.04m, 303.00m], (await api.AntecipadosDaFaturaNoBancoAsync(fatura.Id)).OrderBy(a => a.CriadoEm).Select(a => a.Valor));
    }

    [FatoIntegracao]
    public async Task O_limite_e_exatamente_o_total_que_a_tela_mostra_e_um_centavo_a_mais_e_recusado()
    {
        var (loja, conta, cartao) = await CenarioAsync(300m);
        await api.ParcelaDeFinanciamentoNoBancoAsync(loja.Id, conta, cartao, Utc(2026, 12, 14), 100m);
        var (total, _, _) = await TelaAsync(loja, cartao);
        Assert.Equal(400m, total);

        Assert.Equal((400, AcimaDoTotal), await Erro(Adiantar(loja, cartao, conta, total + 0.01m)));
        Assert.Equal(200, (await Adiantar(loja, cartao, conta, total)).Codigo);
        Assert.Equal((400, AcimaDoTotal), await Erro(Adiantar(loja, cartao, conta, 0.01m)));   // já adiantou tudo
    }

    [FatoIntegracao]
    public async Task Sem_parcela_de_financiamento_o_limite_continua_sendo_o_total_das_compras()
    {
        var (loja, conta, cartao) = await CenarioAsync(300m);

        Assert.Equal((400, AcimaDoTotal), await Erro(Adiantar(loja, cartao, conta, 300.01m)));
        Assert.Equal(200, (await Adiantar(loja, cartao, conta, 300m)).Codigo);
    }

    [FatoIntegracao]
    public async Task Parcela_de_outro_mes_ou_de_outro_cartao_nao_aumenta_o_limite()
    {
        var (loja, conta, cartao) = await CenarioAsync(300m);
        var outro = (await loja.Painel.Post($"{Rota}/cartoes", new { nome = "Outro", limite = 1000m, diaFechamento = 9, diaVencimento = 14, contaBancariaId = conta, taxaJurosMensal = 0m })).Json.GetProperty("id").GetGuid();
        await api.ParcelaDeFinanciamentoNoBancoAsync(loja.Id, conta, cartao, Utc(2027, 1, 14), 500m);   // vence em janeiro
        await api.ParcelaDeFinanciamentoNoBancoAsync(loja.Id, conta, outro, Utc(2026, 12, 14), 500m);   // é de outro cartão

        Assert.Equal((400, AcimaDoTotal), await Erro(Adiantar(loja, cartao, conta, 300.01m)));
    }

    [FatoIntegracao]
    public async Task Parcela_ja_paga_do_mes_tambem_conta_porque_a_tela_a_soma_no_total()
    {
        var (loja, conta, cartao) = await CenarioAsync(300m);
        await api.ParcelaDeFinanciamentoNoBancoAsync(loja.Id, conta, cartao, Utc(2026, 12, 14), 100m, status: "pago");
        Assert.Equal(400m, (await TelaAsync(loja, cartao)).Total);

        Assert.Equal(200, (await Adiantar(loja, cartao, conta, 400m)).Codigo);
    }
}
