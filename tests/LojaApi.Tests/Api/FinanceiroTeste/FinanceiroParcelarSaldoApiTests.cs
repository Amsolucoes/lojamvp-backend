using Microsoft.EntityFrameworkCore;
using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Financeiro, parte 3c: parcelar o saldo rotativo da fatura com o valor de parcela informado pelo banco.
// Cartão de teste: fecha dia 10 e vence dia 15. A fatura de jan/2032 cobre 11/12/2031 a 10/01/2032; o saldo rotativo dela cai em 11/01/2032 (fatura de fev).
[Collection(ColecaoApi.Nome)]
public class FinanceiroParcelarSaldoApiTests(ApiFixture api)
{
    private static async Task<(int, string)> Erro(Task<Resposta> r) { var x = await r; return (x.Codigo, x.Erro); }

    private static DateTime Utc(int ano, int mes, int dia, int hora = 0) => new(ano, mes, dia, hora, 0, 0, DateTimeKind.Utc);

    private static string Parcelar(Guid compra) => $"{Rota}/cartoes/lancamentos/{compra}/parcelar-saldo";

    private static string Fatura(Guid cartao, string rota = "fatura", int ano = 2032, int mes = 1) => $"{Rota}/cartoes/{cartao}/{rota}?ano={ano}&mes={mes}";

    private static object Pedido(int parcelas = 12, decimal valor = 158.33m, string primeira = "2032-03-20") => new { totalParcelas = parcelas, valorParcela = valor, primeiraParcela = primeira };

    // Compra de 1.500,00 em jan/2032, pagamento parcial de 140,94 => saldo rotativo de 1.359,06 (sem juros do cartão) na fatura de fev
    private async Task<(LojaTeste Loja, Guid Conta, Guid Cartao, Guid Rotativo)> CenarioAsync(decimal juros = 0m, decimal saldo = 1359.06m)
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var r = await loja.Painel.Post($"{Rota}/cartoes", new { nome = "Itaú", limite = 50000m, diaFechamento = 10, diaVencimento = 15, contaBancariaId = conta, taxaJurosMensal = juros });
        var cartao = r.Json.GetProperty("id").GetGuid();
        await loja.CompraNoCartaoAsync(cartao, 1500m, "2032-01-05");
        (await loja.Painel.Post(Fatura(cartao, "fatura/pagamento"), new { modo = "parcial", valorPago = 1500m - saldo })).DeveSerSucesso();
        var rotativo = (await api.ComprasDoCartaoNoBancoAsync(cartao)).Single(c => c.EhJurosRotativo).Id;
        return (loja, conta, cartao, rotativo);
    }

    [FatoIntegracao]
    public async Task A_fatura_marca_qual_item_e_o_saldo_rotativo()
    {
        var (loja, _, cartao, _) = await CenarioAsync();
        await loja.CompraNoCartaoAsync(cartao, 30m, "2032-01-20", "Compra comum");

        var itens = (await loja.Painel.Get(Fatura(cartao, mes: 2))).Json.GetProperty("itens").EnumerateArray().ToList();

        Assert.Equal([true, false], itens.Select(i => i.GetProperty("ehJurosRotativo").GetBoolean()));
        Assert.Equal(["Saldo rotativo (fatura Jan) + juros", "Compra comum"], itens.Select(i => i.GetProperty("descricao").GetString()));
    }

    [FatoIntegracao]
    public async Task Exige_login_e_qualquer_papel_da_loja_pode_parcelar()
    {
        var (loja, _, cartao, rotativo) = await CenarioAsync();
        var operador = await api.OperadorAsync(loja);

        Assert.Equal(401, (await loja.Site.Post(Parcelar(rotativo), Pedido())).Codigo);
        Assert.Equal(200, (await operador.Post(Parcelar(rotativo), Pedido())).Codigo);
        Assert.Equal(12, (await api.ComprasDoCartaoNoBancoAsync(cartao)).Count(c => c.Modo == "parcelada"));
    }

    [FatoIntegracao]
    public async Task Troca_o_saldo_rotativo_por_parcelas_com_o_valor_do_banco_uma_por_fatura()
    {
        var (loja, _, cartao, rotativo) = await CenarioAsync();
        var categoria = (await loja.Painel.Post($"{Rota}/categorias", new { nome = "Juros", tipo = "pagar" })).Json.GetProperty("id").GetGuid();
        await api.NoBancoAsync(db => db.LancamentosCartao.Where(l => l.Id == rotativo).ExecuteUpdateAsync(s => s.SetProperty(l => l.CategoriaId, categoria)));

        var r = await loja.Painel.Post(Parcelar(rotativo), Pedido());

        Assert.Equal(200, r.Codigo);
        Assert.Equal((12, 158.33m, 1899.96m, 1359.06m, 540.90m), (r.Json.GetProperty("totalParcelas").GetInt32(), r.Json.GetProperty("valorParcela").GetDecimal(),
            r.Json.GetProperty("total").GetDecimal(), r.Json.GetProperty("saldoOriginal").GetDecimal(), r.Json.GetProperty("juros").GetDecimal()));
        var compras = await api.ComprasDoCartaoNoBancoAsync(cartao);
        Assert.DoesNotContain(compras, c => c.EhJurosRotativo);
        var parcelas = compras.Where(c => c.Modo == "parcelada").OrderBy(c => c.NumeroParcela).ToList();
        Assert.Equal(12, parcelas.Count);
        Assert.Equal(r.Json.GetProperty("grupoParcelamentoId").GetGuid(), Assert.Single(parcelas.Select(p => p.GrupoParcelamentoId!.Value).Distinct()));
        Assert.Equal(Enumerable.Range(1, 12), parcelas.Select(p => p.NumeroParcela!.Value));
        Assert.All(parcelas, p => Assert.Equal((158.33m, 12, false, categoria), (p.Valor, p.TotalParcelas!.Value, p.EhJurosRotativo, p.CategoriaId!.Value)));
        Assert.Equal("Parcelamento da fatura Itaú (1/12)", parcelas[0].Descricao);
        Assert.Equal("Parcelamento da fatura Itaú (12/12)", parcelas[11].Descricao);
        Assert.Equal("Parcelamento do saldo rotativo de R$ 1.359,06 em 12x de R$ 158,33 (total R$ 1.899,96; juros R$ 540,90).", parcelas[0].Observacao);
        // 1ª parcela na fatura de mar/2032 (a data usa só mês/ano; o dia vem do ciclo do cartão), uma por mês
        Assert.Equal(Utc(2032, 2, 11), parcelas[0].DataCompra);
        Assert.Equal(Utc(2032, 3, 11), parcelas[1].DataCompra);
        Assert.Equal(Utc(2033, 1, 11), parcelas[11].DataCompra);
    }

    [FatoIntegracao]
    public async Task Cada_fatura_soma_so_a_sua_parcela_e_a_fatura_do_saldo_antigo_fica_sem_ele()
    {
        var (loja, _, cartao, rotativo) = await CenarioAsync();
        Assert.Equal(1359.06m, (await loja.Painel.Get(Fatura(cartao, mes: 2))).Json.GetProperty("total").GetDecimal());

        (await loja.Painel.Post(Parcelar(rotativo), Pedido())).DeveSerSucesso();

        Assert.Equal(0m, (await loja.Painel.Get(Fatura(cartao, mes: 2))).Json.GetProperty("total").GetDecimal());
        foreach (var (ano, mes) in new[] { (2032, 3), (2032, 8), (2033, 2) })
        {
            var fatura = (await loja.Painel.Get(Fatura(cartao, ano: ano, mes: mes))).Json;
            Assert.Equal(158.33m, fatura.GetProperty("total").GetDecimal());
            Assert.Equal("Parcelamento da fatura Itaú", fatura.GetProperty("itens")[0].GetProperty("descricao").GetString()![..27]);
        }
        Assert.Equal(0m, (await loja.Painel.Get(Fatura(cartao, ano: 2033, mes: 3))).Json.GetProperty("total").GetDecimal());   // só 12 parcelas
    }

    [FatoIntegracao]
    public async Task O_limite_usado_passa_a_contar_o_total_das_parcelas_e_nao_mais_o_saldo()
    {
        var (loja, _, cartao, rotativo) = await CenarioAsync();
        decimal Usado(System.Text.Json.JsonElement json) => json.EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == cartao).GetProperty("usado").GetDecimal();
        var antes = Usado((await loja.Painel.Get($"{Rota}/cartoes-resumo")).Json);

        (await loja.Painel.Post(Parcelar(rotativo), Pedido())).DeveSerSucesso();

        // o limite passa a refletir o total das parcelas (1.899,96) no lugar do saldo (1.359,06): +540,90 de juros
        Assert.Equal(540.90m, Usado((await loja.Painel.Get($"{Rota}/cartoes-resumo")).Json) - antes);
    }

    [FatoIntegracao]
    public async Task Pagar_a_fatura_do_mes_seguinte_inclui_a_parcela_e_a_do_mes_da_primeira_parcela_so_ela()
    {
        var (loja, _, cartao, rotativo) = await CenarioAsync();
        (await loja.Painel.Post(Parcelar(rotativo), Pedido())).DeveSerSucesso();

        var r = await loja.Painel.Post(Fatura(cartao, "fatura/pagamento", mes: 3), new { modo = "total" });

        Assert.Equal(("pago", 158.33m, 158.33m), (r.Json.GetProperty("status").GetString()!, r.Json.GetProperty("total").GetDecimal(), r.Json.GetProperty("valorPago").GetDecimal()));
        var parcial = await loja.Painel.Post(Fatura(cartao, "fatura/pagamento", mes: 4), new { modo = "parcial", valorPago = 100m });
        Assert.Equal(("parcial", 158.33m), (parcial.Json.GetProperty("status").GetString()!, parcial.Json.GetProperty("total").GetDecimal()));
    }

    [FatoIntegracao]
    public async Task Desfazer_o_pagamento_parcial_nao_apaga_as_parcelas_que_ja_sao_independentes()
    {
        var (loja, _, cartao, rotativo) = await CenarioAsync();
        (await loja.Painel.Post(Parcelar(rotativo), Pedido())).DeveSerSucesso();

        var r = await loja.Painel.Post(Fatura(cartao, "fatura/pagamento"), new { modo = "desfazer" });

        Assert.Equal(200, r.Codigo);
        Assert.Equal("pendente", (await api.FaturasDoCartaoNoBancoAsync(cartao)).Single().Status);
        Assert.Equal(12, (await api.ComprasDoCartaoNoBancoAsync(cartao)).Count(c => c.Modo == "parcelada"));
    }

    [FatoIntegracao]
    public async Task Valida_quantidade_valor_e_primeira_parcela_sem_alterar_nada()
    {
        var (loja, _, cartao, rotativo) = await CenarioAsync();
        var antes = await api.ComprasDoCartaoNoBancoAsync(cartao);

        Assert.Equal((400, "Escolha entre 2 e 24 parcelas."), await Erro(loja.Painel.Post(Parcelar(rotativo), Pedido(parcelas: 1))));
        Assert.Equal((400, "Escolha entre 2 e 24 parcelas."), await Erro(loja.Painel.Post(Parcelar(rotativo), Pedido(parcelas: 25))));
        const string msgValor = "Informe o valor de cada parcela: maior que zero, em centavos.";
        Assert.Equal((400, msgValor), await Erro(loja.Painel.Post(Parcelar(rotativo), Pedido(valor: 0m))));
        Assert.Equal((400, msgValor), await Erro(loja.Painel.Post(Parcelar(rotativo), Pedido(valor: -10m))));
        Assert.Equal((400, msgValor), await Erro(loja.Painel.Post(Parcelar(rotativo), Pedido(valor: 10.005m))));
        const string msgMes = "A 1ª parcela precisa cair numa fatura que ainda não fechou.";
        Assert.Equal((400, msgMes), await Erro(loja.Painel.Post(Parcelar(rotativo), Pedido(primeira: "2020-01-20"))));
        Assert.Equal((400, msgMes), await Erro(loja.Painel.Post(Parcelar(rotativo), new { totalParcelas = 12, valorParcela = 158.33m })));

        var depois = await api.ComprasDoCartaoNoBancoAsync(cartao);
        Assert.Equal(antes.Select(c => (c.Id, c.Valor)), depois.Select(c => (c.Id, c.Valor)));
    }

    [FatoIntegracao]
    public async Task Aceita_os_limites_de_2_e_24_parcelas()
    {
        var (loja, _, cartao, rotativo) = await CenarioAsync();

        var dois = await loja.Painel.Post(Parcelar(rotativo), Pedido(parcelas: 2, valor: 700m));

        Assert.Equal(200, dois.Codigo);
        Assert.Equal(2, (await api.ComprasDoCartaoNoBancoAsync(cartao)).Count(c => c.Modo == "parcelada"));

        var (loja2, _, cartao2, rotativo2) = await CenarioAsync();
        var vinte4 = await loja2.Painel.Post(Parcelar(rotativo2), Pedido(parcelas: 24, valor: 80m));
        Assert.Equal(200, vinte4.Codigo);
        Assert.Equal(24, (await api.ComprasDoCartaoNoBancoAsync(cartao2)).Count(c => c.Modo == "parcelada"));
    }

    [FatoIntegracao]
    public async Task So_vale_para_o_saldo_rotativo_da_propria_loja_e_so_uma_vez()
    {
        var (loja, _, cartao, rotativo) = await CenarioAsync();
        var outra = await api.NovaLojaAsync();
        await loja.CompraNoCartaoAsync(cartao, 30m, "2032-02-20", "Compra comum");
        var comum = (await api.ComprasDoCartaoNoBancoAsync(cartao)).Single(c => c.Descricao == "Compra comum").Id;

        Assert.Equal((400, "Só o saldo rotativo da fatura pode ser parcelado."), await Erro(loja.Painel.Post(Parcelar(comum), Pedido())));
        Assert.Equal(404, (await outra.Painel.Post(Parcelar(rotativo), Pedido())).Codigo);
        Assert.Equal(404, (await loja.Painel.Post(Parcelar(Guid.NewGuid()), Pedido())).Codigo);
        Assert.Equal(200, (await loja.Painel.Post(Parcelar(rotativo), Pedido())).Codigo);
        Assert.Equal(404, (await loja.Painel.Post(Parcelar(rotativo), Pedido())).Codigo);   // o saldo já foi trocado pelas parcelas
        Assert.Equal(12, (await api.ComprasDoCartaoNoBancoAsync(cartao)).Count(c => c.Modo == "parcelada"));
    }

    [FatoIntegracao]
    public async Task Nao_parcela_se_a_fatura_do_saldo_ja_foi_paga_em_parte_ou_financiada()
    {
        var (loja, _, cartao, rotativo) = await CenarioAsync();
        const string msg = "A fatura onde está este saldo já foi paga, paga em parte ou parcelada. Desfaça o pagamento antes de parcelar o saldo.";

        foreach (var status in new[] { "pago", "parcial", "financiada" })
        {
            await api.NoBancoAsync(db => db.FaturasCartao.Where(f => f.CartaoCreditoId == cartao && f.MesReferencia.Month == 2).ExecuteDeleteAsync());
            await api.FaturaPagaDoMesNoBancoAsync(loja.Id, cartao, 2032, 2, status);

            Assert.Equal((400, msg), await Erro(loja.Painel.Post(Parcelar(rotativo), Pedido())));
        }
        Assert.Contains(await api.ComprasDoCartaoNoBancoAsync(cartao), c => c.Id == rotativo);
    }

    [FatoIntegracao]
    public async Task Nao_parcela_se_alguma_parcela_cairia_numa_fatura_ja_paga()
    {
        var (loja, _, cartao, rotativo) = await CenarioAsync();
        await api.FaturaPagaDoMesNoBancoAsync(loja.Id, cartao, 2032, 5);

        var erro = await Erro(loja.Painel.Post(Parcelar(rotativo), Pedido()));

        Assert.Equal((400, "A fatura de Mai/2032 já foi paga, paga em parte ou parcelada. Escolha outra 1ª parcela ou menos parcelas."), erro);
        Assert.Equal(200, (await loja.Painel.Post(Parcelar(rotativo), Pedido(parcelas: 2))).Codigo);   // mar e abr: não chega em maio
    }

    [FatoIntegracao]
    public async Task Confere_tambem_a_ultima_parcela_contra_faturas_ja_pagas()
    {
        var (loja, _, cartao, rotativo) = await CenarioAsync();
        await api.FaturaPagaDoMesNoBancoAsync(loja.Id, cartao, 2033, 2, "financiada");   // mês da 12ª parcela (1ª em mar/2032)

        var erro = await Erro(loja.Painel.Post(Parcelar(rotativo), Pedido()));

        Assert.Equal((400, "A fatura de Fev/2033 já foi paga, paga em parte ou parcelada. Escolha outra 1ª parcela ou menos parcelas."), erro);
        Assert.Equal(200, (await loja.Painel.Post(Parcelar(rotativo), Pedido(parcelas: 11))).Codigo);   // até jan/2033
    }

    [FatoIntegracao]
    public async Task Pagamento_parcial_com_juros_do_cartao_e_parcelado_com_o_valor_do_banco_sem_recalcular_juros()
    {
        var (loja, _, cartao, rotativo) = await CenarioAsync(juros: 10m, saldo: 1000m);
        Assert.Equal(1100m, (await api.ComprasDoCartaoNoBancoAsync(cartao)).Single(c => c.Id == rotativo).Valor);   // 1.000 x 1,10

        var r = await loja.Painel.Post(Parcelar(rotativo), Pedido(parcelas: 10, valor: 130m));

        Assert.Equal((1300m, 200m), (r.Json.GetProperty("total").GetDecimal(), r.Json.GetProperty("juros").GetDecimal()));   // diferença para o valor lançado (1.100)
        Assert.Equal(130m, (await api.ComprasDoCartaoNoBancoAsync(cartao)).First(c => c.Modo == "parcelada").Valor);
    }
}
