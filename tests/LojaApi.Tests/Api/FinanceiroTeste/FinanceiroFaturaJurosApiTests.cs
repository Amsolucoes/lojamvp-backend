using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Pagar o TOTAL da fatura informando juros/multa: vira um lançamento de saída à parte, já pago, na categoria "Juros", na mesma conta e data do pagamento.
// Só vale no modo "total" (nos outros é recusado); desfazer o pagamento apaga o lançamento de juros. Cartão: fecha dia 10, vence dia 15 (fatura de jan/2032).
[Collection(ColecaoApi.Nome)]
public class FinanceiroFaturaJurosApiTests(ApiFixture api)
{
    private const string SoNoTotal = "O juros só pode ser informado ao pagar o total da fatura.";

    private async Task<(LojaTeste Loja, Guid Conta, Guid Cartao)> CenarioAsync()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Principal", 1000m);
        var r = await loja.Painel.Post($"{Rota}/cartoes", new { nome = "Cartão Juros", limite = 5000m, diaFechamento = 10, diaVencimento = 15, contaBancariaId = conta, taxaJurosMensal = 0m });
        var cartao = r.Json.GetProperty("id").GetGuid();
        await loja.CompraNoCartaoAsync(cartao, 200m, "2032-01-05", "Mercado");
        return (loja, conta, cartao);
    }

    private static string Pagamento(Guid cartao) => $"{Rota}/cartoes/{cartao}/fatura/pagamento?ano=2032&mes=1";

    private static DateTime Meio(int a, int m, int d) => new(a, m, d, 12, 0, 0, DateTimeKind.Utc);

    private async Task<List<LojaApi.Models.LancamentoFinanceiro>> JurosAsync(LojaTeste loja) =>
        (await api.LancamentosDaLojaNoBancoAsync(loja.Id)).Where(l => l.Descricao.StartsWith("Juros")).ToList();

    private static async Task<decimal> SaldoAsync(LojaTeste loja, Guid conta) =>
        (await loja.Painel.Get($"{Rota}/contas")).Json.EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == conta).GetProperty("saldoAtual").GetDecimal();

    [FatoIntegracao]
    public async Task Total_com_juros_cria_a_saida_paga_na_categoria_Juros_na_mesma_conta_e_data()
    {
        var (loja, conta, cartao) = await CenarioAsync();

        (await loja.Painel.Post(Pagamento(cartao), new { modo = "total", contaBancariaId = conta, dataPagamento = "2032-01-12", juros = 12.34m })).DeveSerSucesso();

        var j = Assert.Single(await JurosAsync(loja));
        var categoria = (await api.CategoriasFinanceirasNoBancoAsync(loja.Id)).Single(c => c.Id == j.CategoriaId);
        Assert.Equal(("Juros - Fatura Cartão Juros", "pagar", "pago", 12.34m, conta, false), (j.Descricao, j.Tipo, j.Status, j.Valor, j.ContaBancariaId, j.NaoAfetaSaldo));
        Assert.Equal(("Juros", "pagar"), (categoria.Nome, categoria.Tipo));
        Assert.Equal((Meio(2032, 1, 12), Meio(2032, 1, 12)), (j.PagoEm, j.Vencimento));
        Assert.Equal(1000m - 200m - 12.34m, await SaldoAsync(loja, conta));   // a fatura (200) e o juros (12,34) saem da conta
        var fatura = Assert.Single(await api.FaturasDoCartaoNoBancoAsync(cartao));
        Assert.Equal(("pago", 200m), (fatura.Status, fatura.ValorPago));      // o valor da fatura não inclui o juros
    }

    [FatoIntegracao]
    public async Task Reaproveita_a_categoria_Juros_que_a_loja_ja_tem()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        var existente = (await loja.Painel.Post($"{Rota}/categorias", new { nome = "Juros", tipo = "pagar", icone = "💸" })).Json.GetProperty("id").GetGuid();

        (await loja.Painel.Post(Pagamento(cartao), new { modo = "total", contaBancariaId = conta, juros = 5m })).DeveSerSucesso();

        Assert.Equal(existente, Assert.Single(await JurosAsync(loja)).CategoriaId);
        Assert.Single((await api.CategoriasFinanceirasNoBancoAsync(loja.Id)).Where(c => c.Nome == "Juros"));
    }

    [FatoIntegracao]
    public async Task Sem_juros_ou_com_zero_nao_cria_lancamento()
    {
        var (loja, conta, cartao) = await CenarioAsync();

        (await loja.Painel.Post(Pagamento(cartao), new { modo = "total", contaBancariaId = conta, juros = 0m })).DeveSerSucesso();

        Assert.Empty(await JurosAsync(loja));
    }

    [FatoIntegracao]
    public async Task Pago_sem_afetar_saldo_o_juros_tambem_nao_afeta()
    {
        var (loja, conta, cartao) = await CenarioAsync();

        (await loja.Painel.Post(Pagamento(cartao), new { modo = "total", contaBancariaId = conta, naoAfetaSaldo = true, juros = 7m })).DeveSerSucesso();

        Assert.True(Assert.Single(await JurosAsync(loja)).NaoAfetaSaldo);
        Assert.Equal(1000m, await SaldoAsync(loja, conta));
    }

    [FatoIntegracao]
    public async Task Sem_conta_no_pedido_usa_a_conta_do_cartao()
    {
        var (loja, conta, cartao) = await CenarioAsync();

        (await loja.Painel.Post(Pagamento(cartao), new { modo = "total", juros = 9m })).DeveSerSucesso();

        Assert.Equal(conta, Assert.Single(await JurosAsync(loja)).ContaBancariaId);
    }

    [TeoriaIntegracao]
    [InlineData("parcial")]
    [InlineData("parcelado")]
    [InlineData("desfazer")]
    public async Task Fora_do_modo_total_o_juros_maior_que_zero_e_recusado_sem_gravar_nada(string modo)
    {
        var (loja, conta, cartao) = await CenarioAsync();

        var r = await loja.Painel.Post(Pagamento(cartao), new { modo, valorPago = 50m, totalParcelas = 3, contaBancariaId = conta, juros = 10m });

        Assert.Equal((400, SoNoTotal), (r.Codigo, r.Erro));
        Assert.Empty(await JurosAsync(loja));
        Assert.All(await api.FaturasDoCartaoNoBancoAsync(cartao), f => Assert.Equal("pendente", f.Status));
    }

    [TeoriaIntegracao]
    [InlineData(-1)]
    [InlineData(100000000)]
    public async Task Juros_negativo_ou_absurdo_e_recusado_sem_gravar_nada(int juros)
    {
        var (loja, conta, cartao) = await CenarioAsync();

        var r = await loja.Painel.Post(Pagamento(cartao), new { modo = "total", contaBancariaId = conta, juros });

        Assert.Equal(400, r.Codigo);
        Assert.Empty(await JurosAsync(loja));
        Assert.All(await api.FaturasDoCartaoNoBancoAsync(cartao), f => Assert.Equal("pendente", f.Status));
    }

    [FatoIntegracao]
    public async Task Juros_com_conta_de_outra_loja_falha_e_nada_fica_gravado()
    {
        var (loja, _, cartao) = await CenarioAsync();
        var outra = await api.NovaLojaAsync();
        var contaAlheia = await outra.ContaPelaApiAsync();

        var r = await loja.Painel.Post(Pagamento(cartao), new { modo = "total", contaBancariaId = contaAlheia, juros = 10m });

        Assert.Equal(400, r.Codigo);
        Assert.Empty(await JurosAsync(loja));
        Assert.All(await api.FaturasDoCartaoNoBancoAsync(cartao), f => Assert.Equal("pendente", f.Status));
    }

    [FatoIntegracao]
    public async Task Desfazer_o_pagamento_apaga_o_juros_e_pagar_de_novo_cria_so_um()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        (await loja.Painel.Post(Pagamento(cartao), new { modo = "total", contaBancariaId = conta, juros = 12m })).DeveSerSucesso();
        Assert.Single(await JurosAsync(loja));

        (await loja.Painel.Post(Pagamento(cartao), new { modo = "desfazer" })).DeveSerSucesso();

        Assert.Empty(await JurosAsync(loja));
        Assert.Equal(1000m, await SaldoAsync(loja, conta));

        (await loja.Painel.Post(Pagamento(cartao), new { modo = "total", contaBancariaId = conta, juros = 15m })).DeveSerSucesso();
        Assert.Equal(15m, Assert.Single(await JurosAsync(loja)).Valor);
    }

    [FatoIntegracao]
    public async Task Repetir_o_pagamento_total_nao_duplica_o_juros()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        (await loja.Painel.Post(Pagamento(cartao), new { modo = "total", contaBancariaId = conta, juros = 12m })).DeveSerSucesso();

        (await loja.Painel.Post(Pagamento(cartao), new { modo = "total", contaBancariaId = conta, juros = 20m })).DeveSerSucesso();

        Assert.Equal(20m, Assert.Single(await JurosAsync(loja)).Valor);
    }

    [FatoIntegracao]
    public async Task Desfazer_nao_apaga_um_lancamento_de_juros_comum_da_loja()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        var comum = await loja.AvulsoPelaApiAsync(conta, descricao: "Juros - empréstimo", valor: 30m, jaPago: true);
        (await loja.Painel.Post(Pagamento(cartao), new { modo = "total", contaBancariaId = conta, juros = 12m })).DeveSerSucesso();

        (await loja.Painel.Post(Pagamento(cartao), new { modo = "desfazer" })).DeveSerSucesso();

        Assert.Equal(comum, Assert.Single(await JurosAsync(loja)).Id);
    }
}
