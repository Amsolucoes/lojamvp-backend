using System.Text.Json;
using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// pagar-unificado com incluirFaturasPagas=true: a fatura PAGA do mês vira uma linha "pago" (valor pago, dia do pagamento). Sem o parâmetro tudo continua como era.
// Cartão: fecha dia 10 e vence dia 15 (a fatura de jan/2032 cobre as compras de 11/12/2031 a 10/01/2032).
[Collection(ColecaoApi.Nome)]
public class FinanceiroPagarUnificadoFaturasPagasApiTests(ApiFixture api)
{
    private async Task<(LojaTeste Loja, Guid Conta, Guid Cartao)> CenarioAsync(string nome = "Cartão Pago")
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var r = await loja.Painel.Post($"{Rota}/cartoes", new { nome, limite = 5000m, diaFechamento = 10, diaVencimento = 15, contaBancariaId = conta, taxaJurosMensal = 0m });
        var cartao = r.Json.GetProperty("id").GetGuid();
        await loja.CompraNoCartaoAsync(cartao, 200m, "2032-01-05", "Mercado");
        return (loja, conta, cartao);
    }

    private static string Pagamento(Guid cartao, int ano = 2032, int mes = 1) => $"{Rota}/cartoes/{cartao}/fatura/pagamento?ano={ano}&mes={mes}";

    private static async Task<List<JsonElement>> LinhasDeCartaoAsync(LojaTeste loja, string consulta) =>
        (await loja.Painel.Get($"{Rota}/pagar-unificado?{consulta}")).Json.EnumerateArray().Where(x => x.GetProperty("origem").GetString() == "cartao_fatura").ToList();

    private static readonly string Janeiro = "ano=2032&mes=1";

    [FatoIntegracao]
    public async Task Com_o_parametro_a_fatura_paga_aparece_como_linha_paga_no_dia_do_pagamento_com_o_valor_pago()
    {
        var (loja, conta, cartao) = await CenarioAsync("Stilo A");
        (await loja.Painel.Post(Pagamento(cartao), new { modo = "total", contaBancariaId = conta, dataPagamento = "2032-01-12" })).DeveSerSucesso();
        var fatura = Assert.Single(await api.FaturasDoCartaoNoBancoAsync(cartao));

        var linha = Assert.Single(await LinhasDeCartaoAsync(loja, $"{Janeiro}&incluirFaturasPagas=true"));

        Assert.Equal((fatura.Id, "Fatura Stilo A", "pago", 200m), (linha.GetProperty("id").GetGuid(), linha.GetProperty("descricao").GetString(), linha.GetProperty("status").GetString(), linha.GetProperty("valor").GetDecimal()));
        Assert.Equal((cartao, "Stilo A"), (linha.GetProperty("cartaoId").GetGuid(), linha.GetProperty("cartaoNome").GetString()));
        Assert.Equal(new DateTime(2032, 1, 12, 12, 0, 0, DateTimeKind.Utc), linha.GetProperty("pagoEm").GetDateTime().ToUniversalTime());
        Assert.Equal(new DateTime(2032, 1, 15), linha.GetProperty("vencimento").GetDateTime().Date);
        Assert.Equal(JsonValueKind.Null, linha.GetProperty("categoriaNome").ValueKind);
        Assert.Empty(linha.GetProperty("tags").EnumerateArray());
    }

    [FatoIntegracao]
    public async Task Sem_o_parametro_ou_com_false_a_fatura_paga_continua_fora_da_lista()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        (await loja.Painel.Post(Pagamento(cartao), new { modo = "total", contaBancariaId = conta })).DeveSerSucesso();

        Assert.Empty(await LinhasDeCartaoAsync(loja, Janeiro));
        Assert.Empty(await LinhasDeCartaoAsync(loja, $"{Janeiro}&incluirFaturasPagas=false"));
    }

    [FatoIntegracao]
    public async Task Fatura_pendente_continua_a_mesma_linha_pendente_com_ou_sem_o_parametro()
    {
        var (loja, _, cartao) = await CenarioAsync();

        var sem = Assert.Single(await LinhasDeCartaoAsync(loja, Janeiro));
        var com = Assert.Single(await LinhasDeCartaoAsync(loja, $"{Janeiro}&incluirFaturasPagas=true"));

        Assert.Equal(sem.GetRawText(), com.GetRawText());
        Assert.Equal(("pendente", cartao, 200m), (com.GetProperty("status").GetString(), com.GetProperty("id").GetGuid(), com.GetProperty("valor").GetDecimal()));
    }

    [FatoIntegracao]
    public async Task Fatura_parcial_nao_gera_linha_paga()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        (await loja.Painel.Post(Pagamento(cartao), new { modo = "parcial", valorPago = 50m, contaBancariaId = conta })).DeveSerSucesso();

        var sem = await LinhasDeCartaoAsync(loja, Janeiro);
        var com = await LinhasDeCartaoAsync(loja, $"{Janeiro}&incluirFaturasPagas=true");

        Assert.Equal(sem.Select(x => x.GetRawText()), com.Select(x => x.GetRawText()));
        Assert.DoesNotContain(com, x => x.GetProperty("status").GetString() == "pago");
    }

    [FatoIntegracao]
    public async Task Fatura_financiada_nao_gera_linha_paga()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        (await loja.Painel.Post(Pagamento(cartao), new { modo = "parcelado", totalParcelas = 3, contaBancariaId = conta })).DeveSerSucesso();

        var com = await LinhasDeCartaoAsync(loja, $"{Janeiro}&incluirFaturasPagas=true");

        Assert.DoesNotContain(com, x => x.GetProperty("status").GetString() == "pago");
    }

    [FatoIntegracao]
    public async Task Paga_sem_afetar_saldo_ou_sem_conta_tambem_aparece()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        (await loja.Painel.Post(Pagamento(cartao), new { modo = "total", contaBancariaId = conta, naoAfetaSaldo = true })).DeveSerSucesso();

        var linha = Assert.Single(await LinhasDeCartaoAsync(loja, $"{Janeiro}&incluirFaturasPagas=true"));

        Assert.Equal("pago", linha.GetProperty("status").GetString());
    }

    [FatoIntegracao]
    public async Task Modo_detalhado_nao_ganha_a_linha_da_fatura_paga()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        (await loja.Painel.Post(Pagamento(cartao), new { modo = "total", contaBancariaId = conta })).DeveSerSucesso();

        var r = await loja.Painel.Get($"{Rota}/pagar-unificado?{Janeiro}&modo=detalhado&incluirFaturasPagas=true");

        Assert.DoesNotContain(r.Json.EnumerateArray(), x => x.GetProperty("origem").GetString() is "cartao_fatura" or "cartao_item");
    }

    [FatoIntegracao]
    public async Task Cada_mes_pago_tem_o_id_da_sua_fatura_e_so_entra_o_mes_do_periodo()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        await loja.CompraNoCartaoAsync(cartao, 80m, "2032-02-05", "Fevereiro");
        (await loja.Painel.Post(Pagamento(cartao, mes: 1), new { modo = "total", contaBancariaId = conta })).DeveSerSucesso();
        (await loja.Painel.Post(Pagamento(cartao, mes: 2), new { modo = "total", contaBancariaId = conta })).DeveSerSucesso();
        var faturas = (await api.FaturasDoCartaoNoBancoAsync(cartao)).OrderBy(f => f.MesReferencia).ToList();

        var soJaneiro = Assert.Single(await LinhasDeCartaoAsync(loja, $"{Janeiro}&incluirFaturasPagas=true"));
        var janela = await LinhasDeCartaoAsync(loja, "de=2032-01-01&ate=2032-02-28&incluirFaturasPagas=true");

        Assert.Equal(faturas[0].Id, soJaneiro.GetProperty("id").GetGuid());
        Assert.Equal(faturas.Select(f => f.Id).Order(), janela.Select(x => x.GetProperty("id").GetGuid()).Order());
        Assert.Equal([200m, 80m], janela.OrderBy(x => x.GetProperty("vencimento").GetDateTime()).Select(x => x.GetProperty("valor").GetDecimal()));
    }

    [FatoIntegracao]
    public async Task Fatura_paga_com_adiantamento_mostra_o_valor_pago_e_nao_o_total_das_compras()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/antecipado?ano=2032&mes=1", new { valor = 50m, data = "2025-01-08", contaBancariaId = conta })).DeveSerSucesso();
        (await loja.Painel.Post(Pagamento(cartao), new { modo = "total", contaBancariaId = conta })).DeveSerSucesso();

        var linha = Assert.Single(await LinhasDeCartaoAsync(loja, $"{Janeiro}&incluirFaturasPagas=true"));

        Assert.Equal(150m, linha.GetProperty("valor").GetDecimal());   // 200 de compras − 50 já adiantados
    }

    [FatoIntegracao]
    public async Task Fatura_paga_de_outra_loja_nao_aparece()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        (await loja.Painel.Post(Pagamento(cartao), new { modo = "total", contaBancariaId = conta })).DeveSerSucesso();
        var outra = await api.NovaLojaAsync();

        Assert.Empty(await LinhasDeCartaoAsync(outra, $"{Janeiro}&incluirFaturasPagas=true"));
    }
}
