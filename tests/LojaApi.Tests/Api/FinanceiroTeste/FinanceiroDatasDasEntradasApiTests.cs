using System.Text.Json;
using LojaApi.Domain.Financeiro;
using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Verificação das DATAS nas entradas do Financeiro: passada, de hoje, futura e a virada de dia em UTC-4 (23h30 em Campo Grande já é o dia seguinte em UTC;
// o app manda o dia local, então "ontem em UTC" tem de valer como hoje). Cartão de teste: fecha dia 10 e vence dia 15.
[Collection(ColecaoApi.Nome)]
public class FinanceiroDatasDasEntradasApiTests(ApiFixture api)
{
    private static DateTime Meio(DateTime d) => new(d.Year, d.Month, d.Day, 12, 0, 0, DateTimeKind.Utc);
    private static string Dia(DateTime d) => d.ToString("yyyy-MM-dd");
    private static DateTime Hoje => DateTime.UtcNow.Date;
    private static DateTime OntemUtc => DateTime.UtcNow.Date.AddDays(-1);   // o "hoje" de quem cadastra às 23h30 em UTC-4

    private async Task<(LojaTeste Loja, Guid Conta, Guid Cartao)> CenarioAsync(decimal saldo = 1000m)
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Principal", saldo);
        var r = await loja.Painel.Post($"{Rota}/cartoes", new { nome = "Cartão Datas", limite = 50000m, diaFechamento = 10, diaVencimento = 15, contaBancariaId = conta, taxaJurosMensal = 0m });
        return (loja, conta, r.Json.GetProperty("id").GetGuid());
    }

    private static async Task<List<string?>> ItensDaFaturaAsync(LojaTeste loja, Guid cartao, int ano, int mes) =>
        (await loja.Painel.Get($"{Rota}/cartoes/{cartao}/fatura?ano={ano}&mes={mes}")).Json.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("descricao").GetString()).ToList();

    private static void PertoDeAgora(DateTime? quando) => Assert.InRange((DateTime.UtcNow - quando!.Value).TotalMinutes, -1, 5);

    // ── Compra avulsa no cartão: data gravada e fatura em que cai ────────────

    [TeoriaIntegracao]
    [InlineData("2032-01-09", 2032, 1)]    // antes do fechamento: fatura do próprio mês
    [InlineData("2032-01-10", 2032, 1)]    // no dia do fechamento ainda é desta fatura
    [InlineData("2032-01-11", 2032, 2)]    // 1 dia depois: fatura seguinte
    [InlineData("2031-12-11", 2032, 1)]    // primeiro dia do ciclo de janeiro
    [InlineData("2031-12-10", 2031, 12)]   // fechamento de dezembro
    [InlineData("2032-12-20", 2033, 1)]    // virada de ano
    public async Task Compra_avulsa_grava_o_dia_ao_meio_dia_e_cai_na_fatura_do_ciclo(string dataCompra, int ano, int mes)
    {
        var (loja, _, cartao) = await CenarioAsync();

        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos", new { descricao = "Compra X", valor = 10m, dataCompra })).DeveSerSucesso();

        var gravada = Assert.Single(await api.ComprasDoCartaoNoBancoAsync(cartao));
        Assert.Equal(Meio(DateTime.Parse(dataCompra)), gravada.DataCompra);
        Assert.Contains("Compra X", await ItensDaFaturaAsync(loja, cartao, ano, mes));
        Assert.DoesNotContain("Compra X", await ItensDaFaturaAsync(loja, cartao, mes == 1 ? ano - 1 : ano, mes == 1 ? 12 : mes - 1));   // e só nela
    }

    [TeoriaIntegracao]
    [InlineData(-40)]   // passada
    [InlineData(0)]     // hoje
    [InlineData(-1)]    // "hoje" de quem cadastra às 23h30 em UTC-4
    [InlineData(40)]    // futura (compra programada): aceita
    public async Task Compra_avulsa_passada_de_hoje_ou_futura_grava_o_dia_informado_e_cai_na_fatura_certa(int dias)
    {
        var (loja, _, cartao) = await CenarioAsync();
        var dia = Hoje.AddDays(dias);

        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos", new { descricao = "Compra Y", valor = 10m, dataCompra = Dia(dia) })).DeveSerSucesso();

        Assert.Equal(Meio(dia), Assert.Single(await api.ComprasDoCartaoNoBancoAsync(cartao)).DataCompra);
        var vencimento = CartaoRegras.VencimentoDaFaturaDaCompra(10, 15, Meio(dia));
        Assert.Contains("Compra Y", await ItensDaFaturaAsync(loja, cartao, vencimento.Year, vencimento.Month));
    }

    [FatoIntegracao]
    public async Task Compra_com_data_e_hora_sem_fuso_vale_o_dia_escrito_e_com_Z_vale_o_dia_em_UTC()
    {
        var (loja, _, cartao) = await CenarioAsync();

        // 23h30 do dia 10 (local, sem fuso): continua dia 10 → fatura de janeiro
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos", new { descricao = "Local", valor = 10m, dataCompra = "2032-01-10T23:30:00" })).DeveSerSucesso();
        // o mesmo instante em UTC (03h30Z do dia 11): o servidor não converte fuso, vale o dia UTC → fatura de fevereiro. O app deve mandar só o dia (yyyy-MM-dd).
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos", new { descricao = "UTC", valor = 10m, dataCompra = "2032-01-11T03:30:00Z" })).DeveSerSucesso();

        var compras = await api.ComprasDoCartaoNoBancoAsync(cartao);
        Assert.Equal(Meio(new DateTime(2032, 1, 10)), compras.Single(c => c.Descricao == "Local").DataCompra);
        Assert.Equal(Meio(new DateTime(2032, 1, 11)), compras.Single(c => c.Descricao == "UTC").DataCompra);
        Assert.Contains("Local", await ItensDaFaturaAsync(loja, cartao, 2032, 1));
        Assert.Contains("UTC", await ItensDaFaturaAsync(loja, cartao, 2032, 2));
    }

    // ── Compra parcelada: uma parcela por mês, cada uma na fatura do seu ciclo ─

    [FatoIntegracao]
    public async Task Parcelada_a_partir_do_dia_30_acompanha_o_fim_de_mes_e_cada_parcela_cai_na_fatura_certa()
    {
        var (loja, _, cartao) = await CenarioAsync();

        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos/parcelado", new { descricao = "TV", valorParcela = 100m, totalParcelas = 3, dataCompra = "2032-01-30" })).DeveSerSucesso();

        var parcelas = (await api.ComprasDoCartaoNoBancoAsync(cartao)).OrderBy(c => c.NumeroParcela).ToList();
        Assert.Equal([Meio(new DateTime(2032, 1, 30)), Meio(new DateTime(2032, 2, 29)), Meio(new DateTime(2032, 3, 30))], parcelas.Select(p => p.DataCompra));   // 2032 é bissexto
        Assert.Contains("TV (1/3)", await ItensDaFaturaAsync(loja, cartao, 2032, 2));
        Assert.Contains("TV (2/3)", await ItensDaFaturaAsync(loja, cartao, 2032, 3));
        Assert.Contains("TV (3/3)", await ItensDaFaturaAsync(loja, cartao, 2032, 4));
    }

    [FatoIntegracao]
    public async Task Parcelada_no_dia_do_fechamento_tem_a_primeira_parcela_na_fatura_do_mes_e_as_outras_uma_por_mes()
    {
        var (loja, _, cartao) = await CenarioAsync();

        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos/parcelado", new { descricao = "Geladeira", valorParcela = 100m, totalParcelas = 3, dataCompra = "2032-01-10" })).DeveSerSucesso();

        Assert.Contains("Geladeira (1/3)", await ItensDaFaturaAsync(loja, cartao, 2032, 1));
        Assert.Contains("Geladeira (2/3)", await ItensDaFaturaAsync(loja, cartao, 2032, 2));
        Assert.Contains("Geladeira (3/3)", await ItensDaFaturaAsync(loja, cartao, 2032, 3));
    }

    [FatoIntegracao]
    public async Task Parcelada_atravessa_a_virada_do_ano()
    {
        var (loja, _, cartao) = await CenarioAsync();

        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos/parcelado", new { descricao = "Notebook", valorParcela = 100m, totalParcelas = 3, dataCompra = "2031-11-20" })).DeveSerSucesso();

        Assert.Contains("Notebook (1/3)", await ItensDaFaturaAsync(loja, cartao, 2031, 12));
        Assert.Contains("Notebook (2/3)", await ItensDaFaturaAsync(loja, cartao, 2032, 1));
        Assert.Contains("Notebook (3/3)", await ItensDaFaturaAsync(loja, cartao, 2032, 2));
    }

    [TeoriaIntegracao]
    [InlineData(-40)]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(40)]
    public async Task Parcelada_passada_de_hoje_ou_futura_grava_a_primeira_no_dia_informado_e_as_outras_um_mes_depois_cada(int dias)
    {
        var (loja, _, cartao) = await CenarioAsync();
        var dia = Hoje.AddDays(dias);

        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos/parcelado", new { descricao = "Moto", valorParcela = 100m, totalParcelas = 3, dataCompra = Dia(dia) })).DeveSerSucesso();

        var parcelas = (await api.ComprasDoCartaoNoBancoAsync(cartao)).OrderBy(c => c.NumeroParcela).ToList();
        Assert.Equal([Meio(dia), Meio(dia).AddMonths(1), Meio(dia).AddMonths(2)], parcelas.Select(p => p.DataCompra));
    }

    // ── Compra fixa (assinatura) do cartão ───────────────────────────────────

    [TeoriaIntegracao]
    [InlineData(10)]   // no fechamento: fatura do próprio mês
    [InlineData(11)]   // 1 dia depois do fechamento: fatura do mês seguinte
    [InlineData(28)]
    public async Task Compra_fixa_gera_uma_por_mes_no_dia_ao_meio_dia_e_cada_uma_cai_na_fatura_do_seu_ciclo(int diaCompra)
    {
        var (loja, _, cartao) = await CenarioAsync();

        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fixos", new { descricao = "Netflix", valor = 40m, diaCompra })).DeveSerSucesso();

        var compras = (await api.ComprasDoCartaoNoBancoAsync(cartao)).OrderBy(c => c.DataCompra).ToList();
        Assert.True(compras.Count >= 12);
        Assert.All(compras, c => Assert.Equal((diaCompra, 12, 0), (c.DataCompra.Day, c.DataCompra.Hour, c.DataCompra.Minute)));
        Assert.Equal(compras.Count, compras.Select(c => (c.DataCompra.Year, c.DataCompra.Month)).Distinct().Count());   // uma por mês
        foreach (var compra in compras.Take(3))
        {
            var vencimento = CartaoRegras.VencimentoDaFaturaDaCompra(10, 15, compra.DataCompra);
            Assert.Contains("Netflix", await ItensDaFaturaAsync(loja, cartao, vencimento.Year, vencimento.Month));
        }
    }

    [FatoIntegracao]
    public async Task Compra_fixa_no_dia_31_vira_dia_1_pela_regra_do_app_e_nao_cai_fora_do_mes()
    {
        var (loja, _, cartao) = await CenarioAsync();

        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fixos", new { descricao = "Plano", valor = 40m, diaCompra = 31 })).DeveSerSucesso();

        Assert.All(await api.ComprasDoCartaoNoBancoAsync(cartao), c => Assert.Equal(1, c.DataCompra.Day));
    }

    // ── Pagamento antecipado da fatura ───────────────────────────────────────

    [TeoriaIntegracao]
    [InlineData(-40, 200)]   // passada
    [InlineData(-1, 200)]    // "hoje" em UTC-4 às 23h30 (ontem em UTC)
    [InlineData(0, 200)]     // hoje
    [InlineData(1, 400)]     // amanhã e depois: futuro, recusado
    [InlineData(40, 400)]
    public async Task Antecipado_aceita_passada_e_hoje_e_recusa_futura(int dias, int esperado)
    {
        var (loja, conta, cartao) = await CenarioAsync();
        await loja.CompraNoCartaoAsync(cartao, 200m, "2032-01-05");
        var dia = Hoje.AddDays(dias);

        var r = await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/antecipado?ano=2032&mes=1", new { valor = 50m, data = Dia(dia), contaBancariaId = conta });

        Assert.Equal(esperado, r.Codigo);
        var fatura = (await api.FaturasDoCartaoNoBancoAsync(cartao)).SingleOrDefault();
        if (esperado == 200) Assert.Equal(Meio(dia), Assert.Single(await api.AntecipadosDaFaturaNoBancoAsync(fatura!.Id)).Data);
        else Assert.Equal("A data não pode ser no futuro.", r.Erro);
    }

    // ── Pagar a fatura: dataPagamento e o juros com a mesma data ─────────────

    [TeoriaIntegracao]
    [InlineData(-40)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(40)]   // futura: hoje aceita (não é validada); ver o resumo do PR
    public async Task Pagar_fatura_na_data_informada_grava_o_pagamento_e_o_juros_no_mesmo_dia_ao_meio_dia(int dias)
    {
        var (loja, conta, cartao) = await CenarioAsync();
        await loja.CompraNoCartaoAsync(cartao, 200m, "2032-01-05");
        var dia = Hoje.AddDays(dias);

        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/pagamento?ano=2032&mes=1", new { modo = "total", contaBancariaId = conta, dataPagamento = Dia(dia), juros = 7m })).DeveSerSucesso();

        var fatura = Assert.Single(await api.FaturasDoCartaoNoBancoAsync(cartao));
        var juros = Assert.Single((await api.LancamentosDaLojaNoBancoAsync(loja.Id)).Where(l => l.Descricao.StartsWith("Juros")));
        Assert.Equal((Meio(dia), Meio(dia), Meio(dia)), (fatura.PagoEm, juros.PagoEm, juros.Vencimento));
    }

    [FatoIntegracao]
    public async Task Pagar_fatura_sem_data_usa_o_agora_e_o_juros_tambem()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        await loja.CompraNoCartaoAsync(cartao, 200m, "2032-01-05");

        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/pagamento?ano=2032&mes=1", new { modo = "total", contaBancariaId = conta, juros = 7m })).DeveSerSucesso();

        var juros = Assert.Single((await api.LancamentosDaLojaNoBancoAsync(loja.Id)).Where(l => l.Descricao.StartsWith("Juros")));
        PertoDeAgora((await api.FaturasDoCartaoNoBancoAsync(cartao)).Single().PagoEm);
        PertoDeAgora(juros.PagoEm);
        Assert.Equal(Meio(Hoje), juros.Vencimento);
    }

    // ── Pagar em lote ────────────────────────────────────────────────────────

    [TeoriaIntegracao]
    [InlineData(-40)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(40)]
    public async Task Pagar_lote_na_data_informada_grava_o_PagoEm_e_o_juros_ao_meio_dia(int dias)
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var conta2 = await loja.ContaPelaApiAsync("Destino");
        var id = await loja.AvulsoPelaApiAsync(conta, "pagar", "Luz", 100m, vencimento: "2032-03-10");
        var dia = Hoje.AddDays(dias);

        (await loja.Painel.Post($"{Rota}/lancamentos/pagar-lote", new { ids = new[] { id }, forma = "conta", contaBancariaId = conta2, data = Dia(dia), juros = 5m })).DeveSerSucesso();

        var todos = await api.LancamentosDaLojaNoBancoAsync(loja.Id);
        Assert.All(todos, l => Assert.Equal(("pago", Meio(dia)), (l.Status, l.PagoEm)));
        Assert.Equal(2, todos.Count);   // a conta e o juros à parte
    }

    [FatoIntegracao]
    public async Task Pagar_lote_sem_data_usa_o_agora()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var id = await loja.AvulsoPelaApiAsync(conta, "pagar", "Luz", 100m, vencimento: "2032-03-10");

        (await loja.Painel.Post($"{Rota}/lancamentos/pagar-lote", new { ids = new[] { id }, forma = "conta", contaBancariaId = conta })).DeveSerSucesso();

        PertoDeAgora((await api.LancamentoNoBancoPorIdAsync(id)).PagoEm);
    }

    // ── Marcar como pago (um e parcelas): sempre o instante atual ────────────

    [FatoIntegracao]
    public async Task Marcar_um_lancamento_como_pago_usa_o_agora_mesmo_com_vencimento_no_passado_ou_futuro()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var passado = await loja.AvulsoPelaApiAsync(conta, vencimento: Dia(Hoje.AddDays(-30)));
        var futuro = await loja.AvulsoPelaApiAsync(conta, vencimento: Dia(Hoje.AddDays(30)));

        (await loja.Painel.Post($"{Rota}/lancamentos/{passado}/pagamento", new { pago = true })).DeveSerSucesso();
        (await loja.Painel.Post($"{Rota}/lancamentos/{futuro}/pagamento", new { pago = true })).DeveSerSucesso();

        PertoDeAgora((await api.LancamentoNoBancoPorIdAsync(passado)).PagoEm);
        PertoDeAgora((await api.LancamentoNoBancoPorIdAsync(futuro)).PagoEm);
    }

    [FatoIntegracao]
    public async Task Marcar_parcelas_como_pagas_usa_o_agora_e_desmarcar_limpa()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var grupo = await loja.ParceladoPelaApiAsync(conta, parcelas: 3, primeiroVencimento: Dia(Hoje.AddDays(-30)));
        var parcelas = (await api.GrupoNoBancoAsync(grupo)).OrderBy(p => p.NumeroParcela).ToList();

        (await loja.Painel.Post($"{Rota}/lancamentos/{parcelas[0].Id}/parcelas/pagamento", new { ids = new[] { parcelas[0].Id, parcelas[1].Id }, pago = true })).DeveSerSucesso();

        var pagas = (await api.GrupoNoBancoAsync(grupo)).Where(p => p.Status == "pago").ToList();
        Assert.Equal(2, pagas.Count);
        Assert.All(pagas, p => PertoDeAgora(p.PagoEm));

        (await loja.Painel.Post($"{Rota}/lancamentos/{parcelas[0].Id}/parcelas/pagamento", new { ids = new[] { parcelas[0].Id }, pago = false })).DeveSerSucesso();
        Assert.Null((await api.LancamentoNoBancoPorIdAsync(parcelas[0].Id)).PagoEm);
    }

    // ── Transferência entre contas ───────────────────────────────────────────

    [TeoriaIntegracao]
    [InlineData(-40, 200)]
    [InlineData(-1, 200)]   // "hoje" em UTC-4 às 23h30
    [InlineData(0, 200)]
    [InlineData(1, 200)]    // amanhã em UTC ainda passa (tolerância para quem cadastra no fim do dia)
    [InlineData(2, 400)]
    [InlineData(40, 400)]
    public async Task Transferencia_com_data_aceita_passada_hoje_e_amanha_utc_e_recusa_alem(int dias, int esperado)
    {
        var loja = await api.NovaLojaAsync();
        var origem = await loja.ContaPelaApiAsync("Origem", 100m);
        var destino = await loja.ContaPelaApiAsync("Destino", 0m);
        var dia = Hoje.AddDays(dias);

        var r = await loja.Painel.Post($"{Rota}/contas/transferencia", new { contaOrigemId = origem, contaDestinoId = destino, valor = 30m, registrar = true, data = Dia(dia) });

        Assert.Equal(esperado, r.Codigo);
        if (esperado == 200) Assert.Equal(Meio(dia), Assert.Single(await api.AjustesDaContaNoBancoAsync(origem)).CriadoEm);
        else Assert.Empty(await api.AjustesDaContaNoBancoAsync(origem));
    }
}
