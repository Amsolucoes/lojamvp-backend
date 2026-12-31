using System.Text.Json;
using LojaApi.Models;
using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Movimentações da conta: além dos ajustes (entradas/saídas manuais, ajuste de saldo, pontas de transferência), agora também os lançamentos PAGOS da conta
// (despesa = saída, receita = entrada), o pagamento de fatura de cartão que saiu dela, os pagamentos antecipados e os juros da fatura (que são lançamentos pagos).
// O extrato bate com o saldo: saldo inicial + soma dos valores com sinal = saldo atual. Cada item ganha "origem": ajuste | lancamento | fatura.
[Collection(ColecaoApi.Nome)]
public class FinanceiroMovimentacoesDaContaComLancamentosApiTests(ApiFixture api)
{
    private static string Movs(Guid conta, string consulta = "") => $"{Rota}/contas/{conta}/movimentacoes{consulta}";
    private static DateTime Utc(int a, int m, int d, int h = 12, int min = 0) => new(a, m, d, h, min, 0, DateTimeKind.Utc);

    private Task LancamentoAsync(Guid lojaId, Guid conta, string tipo, string descricao, decimal valor, DateTime? pagoEm, bool naoAfetaSaldo = false, string? status = null) => api.NoBancoAsync(async db =>
    {
        db.LancamentosFinanceiros.Add(new LancamentoFinanceiro
        {
            LojaId = lojaId, ContaBancariaId = conta, Tipo = tipo, Modo = "avulsa", Descricao = descricao, Valor = valor, Vencimento = pagoEm ?? Utc(2032, 1, 5),
            Status = status ?? (pagoEm.HasValue ? "pago" : "pendente"), PagoEm = pagoEm, NaoAfetaSaldo = naoAfetaSaldo,
        });
        await db.SaveChangesAsync();
    });

    private Task AjusteAsync(Guid lojaId, Guid conta, string tipo, decimal valor, DateTime quando, string? obs = null, Guid? grupo = null) => api.NoBancoAsync(async db =>
    {
        db.AjustesContaBancaria.Add(new AjusteContaBancaria { LojaId = lojaId, ContaBancariaId = conta, Tipo = tipo, Valor = valor, CriadoEm = quando, Observacao = obs, TransferenciaGrupoId = grupo });
        await db.SaveChangesAsync();
    });

    private static List<JsonElement> Itens(Resposta r) => r.Json.GetProperty("itens").EnumerateArray().ToList();
    private static string? Desc(JsonElement i) => i.GetProperty("descricao").GetString();
    private static decimal Valor(JsonElement i) => i.GetProperty("valor").GetDecimal();

    private static async Task<decimal> SaldoAsync(LojaTeste loja, Guid conta) =>
        (await loja.Painel.Get($"{Rota}/contas")).Json.EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == conta).GetProperty("saldoAtual").GetDecimal();

    [FatoIntegracao]
    public async Task Despesa_e_receita_pagas_aparecem_como_saida_e_entrada_com_data_do_pagamento_e_origem()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Principal", 1000m);
        await LancamentoAsync(loja.Id, conta, "pagar", "Aluguel", 300m, Utc(2032, 1, 10));
        await LancamentoAsync(loja.Id, conta, "receber", "Venda", 120m, Utc(2032, 1, 12));

        var r = await loja.Painel.Get(Movs(conta));

        Assert.Equal(200, r.Codigo);
        var itens = Itens(r);
        Assert.Equal(["Venda", "Aluguel"], itens.Select(Desc));   // mais recente primeiro
        var aluguel = itens[1];
        Assert.Equal(("saida", -300m, "lancamento", false), (aluguel.GetProperty("tipo").GetString(), Valor(aluguel), aluguel.GetProperty("origem").GetString(), aluguel.GetProperty("transferencia").GetBoolean()));
        Assert.Equal(Utc(2032, 1, 10), aluguel.GetProperty("data").GetDateTime().ToUniversalTime());
        Assert.Equal(("entrada", 120m), (itens[0].GetProperty("tipo").GetString(), Valor(itens[0])));
        Assert.Equal((120m, 300m, 2), (r.Json.GetProperty("totalEntradas").GetDecimal(), r.Json.GetProperty("totalSaidas").GetDecimal(), r.Json.GetProperty("total").GetInt32()));
    }

    [FatoIntegracao]
    public async Task Os_ajustes_continuam_com_os_campos_de_sempre_e_origem_ajuste()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var grupo = Guid.NewGuid();
        await AjusteAsync(loja.Id, conta, "saida", 30m, Utc(2032, 1, 3), "Transferência para X", grupo);

        var item = Assert.Single(Itens(await loja.Painel.Get(Movs(conta))));

        Assert.Equal(["id", "data", "tipo", "valor", "descricao", "transferencia", "origem"], item.EnumerateObject().Select(x => x.Name));
        Assert.Equal(("saida", -30m, "Transferência para X", true, "ajuste"), (item.GetProperty("tipo").GetString(), Valor(item), Desc(item), item.GetProperty("transferencia").GetBoolean(), item.GetProperty("origem").GetString()));
    }

    [FatoIntegracao]
    public async Task Pendente_sem_afetar_saldo_de_outra_conta_ou_de_outra_loja_nao_aparece()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Principal");
        var outraConta = await loja.ContaPelaApiAsync("Outra");
        var alheia = await api.NovaLojaAsync();
        var contaAlheia = await alheia.ContaPelaApiAsync();
        await LancamentoAsync(loja.Id, conta, "pagar", "Pendente", 10m, null);
        await LancamentoAsync(loja.Id, conta, "pagar", "Absorvida", 20m, Utc(2032, 1, 4), naoAfetaSaldo: true);
        await LancamentoAsync(loja.Id, outraConta, "pagar", "DaOutraConta", 30m, Utc(2032, 1, 4));
        await LancamentoAsync(alheia.Id, contaAlheia, "pagar", "DeOutraLoja", 40m, Utc(2032, 1, 4));
        await LancamentoAsync(loja.Id, conta, "pagar", "Valendo", 50m, Utc(2032, 1, 4));

        Assert.Equal(["Valendo"], Itens(await loja.Painel.Get(Movs(conta))).Select(Desc));
        Assert.Equal(404, (await loja.Painel.Get(Movs(contaAlheia))).Codigo);
    }

    [FatoIntegracao]
    public async Task Mistura_com_ajustes_ordenada_pela_data_e_paginacao_correta_sobre_a_uniao()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        await AjusteAsync(loja.Id, conta, "entrada", 10m, Utc(2032, 1, 1), "A1");
        await LancamentoAsync(loja.Id, conta, "pagar", "L2", 20m, Utc(2032, 1, 2));
        await AjusteAsync(loja.Id, conta, "saida", 30m, Utc(2032, 1, 3), "A3");
        await LancamentoAsync(loja.Id, conta, "receber", "L4", 40m, Utc(2032, 1, 4));
        await AjusteAsync(loja.Id, conta, "entrada", 50m, Utc(2032, 1, 5), "A5");

        var p1 = await loja.Painel.Get(Movs(conta, "?pagina=1&porPagina=2"));
        var p2 = await loja.Painel.Get(Movs(conta, "?pagina=2&porPagina=2"));
        var p3 = await loja.Painel.Get(Movs(conta, "?pagina=3&porPagina=2"));

        Assert.Equal(["A5", "L4"], Itens(p1).Select(Desc));
        Assert.Equal(["A3", "L2"], Itens(p2).Select(Desc));
        Assert.Equal(["A1"], Itens(p3).Select(Desc));
        Assert.All(new[] { p1, p2, p3 }, p => Assert.Equal(5, p.Json.GetProperty("total").GetInt32()));
        Assert.All(new[] { p1, p2, p3 }, p => Assert.Equal((100m, 50m), (p.Json.GetProperty("totalEntradas").GetDecimal(), p.Json.GetProperty("totalSaidas").GetDecimal())));   // totais do filtro inteiro
    }

    [FatoIntegracao]
    public async Task Filtro_de_mes_vale_para_os_lancamentos_pela_data_do_pagamento_em_utc()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        await LancamentoAsync(loja.Id, conta, "pagar", "Dezembro", 10m, Utc(2031, 12, 31, 23, 59));
        await LancamentoAsync(loja.Id, conta, "pagar", "Janeiro", 20m, Utc(2032, 1, 1, 0, 0));
        // pagamento antigo gravado com o "agora" às 23h30 em UTC-4 (03h30 UTC do dia seguinte): vale o dia em UTC
        await LancamentoAsync(loja.Id, conta, "pagar", "AntigoUtcMenos4", 30m, Utc(2032, 1, 1, 3, 30));

        var jan = await loja.Painel.Get(Movs(conta, "?ano=2032&mes=1"));

        Assert.Equal(["AntigoUtcMenos4", "Janeiro"], Itens(jan).Select(Desc));
        Assert.Equal(50m, jan.Json.GetProperty("totalSaidas").GetDecimal());
        Assert.Equal(["Dezembro"], Itens(await loja.Painel.Get(Movs(conta, "?ano=2031&mes=12"))).Select(Desc));
    }

    // ── Faturas de cartão ────────────────────────────────────────────────────

    private async Task<(LojaTeste Loja, Guid Conta, Guid Cartao)> CartaoAsync()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Principal", 1000m);
        var r = await loja.Painel.Post($"{Rota}/cartoes", new { nome = "Cartão Conta", limite = 5000m, diaFechamento = 10, diaVencimento = 15, contaBancariaId = conta, taxaJurosMensal = 0m });
        var cartao = r.Json.GetProperty("id").GetGuid();
        await loja.CompraNoCartaoAsync(cartao, 200m, "2032-01-05", "Mercado");
        return (loja, conta, cartao);
    }

    [FatoIntegracao]
    public async Task Fatura_paga_e_os_juros_aparecem_na_conta_de_onde_saiu_o_dinheiro()
    {
        var (loja, conta, cartao) = await CartaoAsync();
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/pagamento?ano=2032&mes=1", new { modo = "total", contaBancariaId = conta, dataPagamento = "2032-01-12", juros = 7m })).DeveSerSucesso();

        var itens = Itens(await loja.Painel.Get(Movs(conta)));

        Assert.Equal(2, itens.Count);
        var fatura = itens.Single(i => i.GetProperty("origem").GetString() == "fatura");
        var juros = itens.Single(i => i.GetProperty("origem").GetString() == "lancamento");
        Assert.Equal(("Fatura Cartão Conta", -200m, "saida"), (Desc(fatura), Valor(fatura), fatura.GetProperty("tipo").GetString()));
        Assert.Equal(Utc(2032, 1, 12), fatura.GetProperty("data").GetDateTime().ToUniversalTime());
        Assert.Equal(("Juros - Fatura Cartão Conta", -7m), (Desc(juros), Valor(juros)));
    }

    [FatoIntegracao]
    public async Task Fatura_paga_sem_afetar_saldo_ou_pendente_ou_de_outra_conta_nao_aparece()
    {
        var (loja, conta, cartao) = await CartaoAsync();
        var outraConta = await loja.ContaPelaApiAsync("Outra");
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/pagamento?ano=2032&mes=1", new { modo = "total", contaBancariaId = conta, naoAfetaSaldo = true })).DeveSerSucesso();

        Assert.Empty(Itens(await loja.Painel.Get(Movs(conta))));
        Assert.Empty(Itens(await loja.Painel.Get(Movs(outraConta))));
    }

    [FatoIntegracao]
    public async Task Pagamento_parcial_mostra_so_o_valor_pago_e_o_antecipado_aparece_como_saida_da_fatura()
    {
        var (loja, conta, cartao) = await CartaoAsync();
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/antecipado?ano=2032&mes=1", new { valor = 40m, data = "2025-01-08", contaBancariaId = conta })).DeveSerSucesso();
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/pagamento?ano=2032&mes=1", new { modo = "parcial", valorPago = 50m, contaBancariaId = conta, dataPagamento = "2032-01-12" })).DeveSerSucesso();

        var itens = Itens(await loja.Painel.Get(Movs(conta)));

        Assert.Equal([-50m, -40m], itens.OrderByDescending(i => i.GetProperty("data").GetDateTime()).Select(Valor));
        Assert.All(itens, i => Assert.Equal("fatura", i.GetProperty("origem").GetString()));
    }

    // ── O extrato bate com o saldo ───────────────────────────────────────────

    [FatoIntegracao]
    public async Task Saldo_inicial_mais_a_soma_do_extrato_e_igual_ao_saldo_atual_da_conta()
    {
        var (loja, conta, cartao) = await CartaoAsync();   // saldo inicial 1000
        var outra = await loja.ContaPelaApiAsync("Destino", 0m);
        await AjusteAsync(loja.Id, conta, "entrada", 100m, Utc(2032, 1, 2), "Aporte");
        await AjusteAsync(loja.Id, conta, "saida", 15m, Utc(2032, 1, 3), "Retirada");
        (await loja.Painel.Post($"{Rota}/contas/transferencia", new { contaOrigemId = conta, contaDestinoId = outra, valor = 25m, registrar = true, data = "2025-01-04" })).DeveSerSucesso();   // não gera lançamento pago
        await LancamentoAsync(loja.Id, conta, "pagar", "Aluguel", 300m, Utc(2032, 1, 10));
        await LancamentoAsync(loja.Id, conta, "receber", "Venda", 120m, Utc(2032, 1, 11));
        await LancamentoAsync(loja.Id, conta, "pagar", "Absorvida", 77m, Utc(2032, 1, 11), naoAfetaSaldo: true);
        await LancamentoAsync(loja.Id, conta, "pagar", "Pendente", 88m, null);
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/antecipado?ano=2032&mes=1", new { valor = 30m, data = "2025-01-08", contaBancariaId = conta })).DeveSerSucesso();
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/pagamento?ano=2032&mes=1", new { modo = "total", contaBancariaId = conta, dataPagamento = "2032-01-12", juros = 5m })).DeveSerSucesso();

        var r = await loja.Painel.Get(Movs(conta, "?porPagina=100"));

        var soma = Itens(r).Sum(Valor);
        Assert.Equal(await SaldoAsync(loja, conta), 1000m + soma);
        Assert.Equal(r.Json.GetProperty("totalEntradas").GetDecimal() - r.Json.GetProperty("totalSaidas").GetDecimal(), soma);
        Assert.Equal(8, r.Json.GetProperty("total").GetInt32());   // aporte, retirada, transferência, aluguel, venda, antecipado, fatura e juros (sem a pendente nem a absorvida)
        Assert.Equal(1, Itens(r).Count(i => i.GetProperty("transferencia").GetBoolean()));
        Assert.Equal(25m, Math.Abs(Valor(Itens(r).Single(i => i.GetProperty("transferencia").GetBoolean()))));
    }
}
