using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Editar a data de um lançamento já PAGO move também o PagoEm (a data que os movimentos e o extrato mostram). Pendente não ganha PagoEm.
[Collection(ColecaoApi.Nome)]
public class FinanceiroEditarDataPagoApiTests(ApiFixture api)
{
    private static DateTime Meio(int a, int m, int d) => new(a, m, d, 12, 0, 0, DateTimeKind.Utc);

    private static object Corpo(Guid conta, string vencimento, decimal valor = 100m) =>
        new { descricao = "Luz", categoriaId = (Guid?)null, contaBancariaId = conta, valor, vencimento, observacao = (string?)null };

    private static async Task<decimal> SaldoAsync(LojaTeste loja, Guid conta) =>
        (await loja.Painel.Get($"{Rota}/contas")).Json.EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == conta).GetProperty("saldoAtual").GetDecimal();

    private static IEnumerable<string?> Descricoes(Resposta r) => r.Json.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("descricao").GetString());

    [FatoIntegracao]
    public async Task Editar_a_data_de_um_pago_grava_o_PagoEm_e_o_vencimento_ao_meio_dia()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var id = await loja.AvulsoPelaApiAsync(conta, jaPago: true, vencimento: "2032-03-28");

        (await loja.Painel.Put($"{Rota}/lancamentos/{id}?modo=unica", Corpo(conta, "2032-03-22"))).DeveSerSucesso();

        var l = await api.LancamentoNoBancoPorIdAsync(id);
        Assert.Equal(("pago", Meio(2032, 3, 22), Meio(2032, 3, 22)), (l.Status, l.PagoEm, l.Vencimento));
    }

    [FatoIntegracao]
    public async Task Editar_outros_campos_mantendo_o_mesmo_dia_do_pagamento_nao_mexe_na_hora_do_PagoEm()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var hoje = DateTime.UtcNow.Date;
        var id = await loja.AvulsoPelaApiAsync(conta, jaPago: true, vencimento: hoje.ToString("yyyy-MM-dd"));
        var pagoEm = (await api.LancamentoNoBancoPorIdAsync(id)).PagoEm;

        (await loja.Painel.Put($"{Rota}/lancamentos/{id}?modo=unica", Corpo(conta, hoje.ToString("yyyy-MM-dd"), valor: 120m))).DeveSerSucesso();

        var l = await api.LancamentoNoBancoPorIdAsync(id);
        Assert.Equal((120m, pagoEm), (l.Valor, l.PagoEm));
    }

    [FatoIntegracao]
    public async Task Editar_a_data_de_um_pendente_nao_cria_PagoEm()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var id = await loja.AvulsoPelaApiAsync(conta, jaPago: false, vencimento: "2032-03-28");

        (await loja.Painel.Put($"{Rota}/lancamentos/{id}?modo=unica", Corpo(conta, "2032-03-22"))).DeveSerSucesso();

        var l = await api.LancamentoNoBancoPorIdAsync(id);
        Assert.Equal(("pendente", null, Meio(2032, 3, 22)), (l.Status, l.PagoEm, l.Vencimento));
    }

    [FatoIntegracao]
    public async Task A_listagem_do_mes_devolve_o_PagoEm_novo_e_o_saldo_da_conta_continua_o_mesmo()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Principal", 1000m);
        var id = await loja.AvulsoPelaApiAsync(conta, jaPago: true, vencimento: "2032-03-28", valor: 100m);
        Assert.Equal(900m, await SaldoAsync(loja, conta));

        (await loja.Painel.Put($"{Rota}/lancamentos/{id}?modo=unica", Corpo(conta, "2032-03-22"))).DeveSerSucesso();

        var linha = (await loja.Painel.Get($"{Rota}/pagar-unificado?ano=2032&mes=3")).Json.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id);
        Assert.Equal(Meio(2032, 3, 22), linha.GetProperty("pagoEm").GetDateTime().ToUniversalTime());
        Assert.Equal(900m, await SaldoAsync(loja, conta));
    }

    [FatoIntegracao]
    public async Task Modo_futuras_e_todas_so_mexem_no_PagoEm_de_quem_recebe_a_data_e_pagas_da_serie_ficam_como_estao()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var grupo = await loja.ParceladoPelaApiAsync(conta, parcelas: 3, primeiroVencimento: "2032-01-15");
        var parcelas = (await api.GrupoNoBancoAsync(grupo)).OrderBy(p => p.NumeroParcela).ToList();
        (await loja.Painel.Post($"{Rota}/lancamentos/{parcelas[0].Id}/pagamento", new { pago = true })).DeveSerSucesso();
        var paga = await api.LancamentoNoBancoPorIdAsync(parcelas[0].Id);
        var pagoEmAntes = paga.PagoEm;

        (await loja.Painel.Put($"{Rota}/lancamentos/{parcelas[1].Id}?modo=todas", Corpo(conta, "2032-02-20"))).DeveSerSucesso();

        var depois = (await api.GrupoNoBancoAsync(grupo)).OrderBy(p => p.NumeroParcela).ToList();
        Assert.Equal(pagoEmAntes, depois[0].PagoEm);                        // a paga não recebe a data nova nem PagoEm novo
        Assert.All(depois.Skip(1), p => Assert.Null(p.PagoEm));             // as pendentes seguem sem PagoEm
        Assert.Equal(20, depois[1].Vencimento.Day);
    }
}
