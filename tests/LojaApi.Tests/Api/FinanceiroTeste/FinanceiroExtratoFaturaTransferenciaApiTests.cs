using Microsoft.EntityFrameworkCore;
using static LojaApi.Tests.Suporte.CenariosExtrato;
using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Conciliação bancária: pagar a fatura de um cartão de crédito e registrar transferência entre contas a partir de uma linha do extrato.
// Cartão "Mercado Pago": fecha dia 9 e vence dia 14. A fatura de dez/2026 (vence 14/12) cobre as compras de 10/11 a 09/12 e soma R$ 488,23.
[Collection(ColecaoApi.Nome)]
public class FinanceiroExtratoFaturaTransferenciaApiTests(ApiFixture api)
{
    private static DateTime Utc(int a, int m, int d) => new(a, m, d, 12, 0, 0, DateTimeKind.Utc);

    private static async Task<(int, string)> Erro(Task<Resposta> r) { var x = await r; return (x.Codigo, x.Erro); }

    private async Task<(LojaTeste Loja, Guid Conta, Guid Cartao)> CenarioAsync(decimal juros = 0m, decimal saldo = 1000m)
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Santander", saldo);
        var r = await loja.Painel.Post($"{Rota}/cartoes", new { nome = "Mercado Pago", limite = 5000m, diaFechamento = 9, diaVencimento = 14, contaBancariaId = conta, taxaJurosMensal = juros });
        var cartao = r.Json.GetProperty("id").GetGuid();
        await loja.CompraNoCartaoAsync(cartao, 300m, "2026-11-20", "Compra de novembro");
        await loja.CompraNoCartaoAsync(cartao, 188.23m, "2026-12-05", "Compra de dezembro");
        return (loja, conta, cartao);
    }

    private static async Task<Guid> LinhaAsync(LojaTeste loja, Guid conta, decimal valor, string descricao = "Pix enviado - Mercado pago instituicao", string data = "20261214")
    {
        await loja.ImportarOkAsync(conta, Ofx(($"F{Guid.NewGuid():N}"[..12], data, valor, descricao)));
        return (await loja.LinhaPorDescricaoAsync(descricao)).GetProperty("id").GetGuid();
    }

    private static string PagarFatura(Guid linha) => $"{RotaExtrato}/linhas/{linha}/pagar-fatura";

    // ── Cartão pelo nome ─────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Linha_com_o_nome_do_cartao_ganha_a_dica_e_o_cartao_sugerido_sem_candidatos()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        await loja.AvulsoPelaApiAsync(conta, "pagar", "Mercado Pago aluguel", 187.47m, "2026-12-14");
        await LinhaAsync(loja, conta, -187.47m);

        var sugestao = (await loja.LinhaPorDescricaoAsync("Mercado pago")).GetProperty("sugestao");

        Assert.Equal(cartao, sugestao.GetProperty("cartaoSugeridoId").GetGuid());
        Assert.Equal("Mercado Pago", sugestao.GetProperty("cartaoSugeridoNome").GetString());
        Assert.Equal(("fatura_cartao", "Parece pagamento do cartão Mercado Pago"), (sugestao.GetProperty("dica").GetString(), sugestao.GetProperty("textoDica").GetString()));
        Assert.Empty(sugestao.GetProperty("candidatos").EnumerateArray());   // fatura de cartão não casa com conta a pagar sozinha
    }

    [FatoIntegracao]
    public async Task Linha_que_nao_tem_o_nome_do_cartao_nao_ganha_sugestao_de_cartao()
    {
        var (loja, conta, _) = await CenarioAsync();
        await LinhaAsync(loja, conta, -50m, "Pix enviado - Fulano de Tal");

        var sugestao = (await loja.LinhaPorDescricaoAsync("Fulano")).GetProperty("sugestao");

        Assert.Equal(JsonValueKind.Null, sugestao.GetProperty("cartaoSugeridoId").ValueKind);
        Assert.Equal(JsonValueKind.Null, sugestao.GetProperty("dica").ValueKind);
    }

    // ── Prévia da fatura ─────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Previa_escolhe_a_fatura_de_vencimento_mais_perto_e_mostra_quanto_falta()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        var linha = await LinhaAsync(loja, conta, -187.47m);

        var r = await loja.Painel.Get($"{RotaExtrato}/linhas/{linha}/fatura?cartaoId={cartao}");

        Assert.Equal(200, r.Codigo);
        Assert.Equal((2026, 12, "Mercado Pago", 488.23m, 0m, 488.23m, 187.47m, "parcelado", "pendente"),
            (r.Json.GetProperty("ano").GetInt32(), r.Json.GetProperty("mes").GetInt32(), r.Json.GetProperty("cartaoNome").GetString(), r.Json.GetProperty("totalCompras").GetDecimal(),
             r.Json.GetProperty("antecipado").GetDecimal(), r.Json.GetProperty("devido").GetDecimal(), r.Json.GetProperty("valorDoExtrato").GetDecimal(),
             r.Json.GetProperty("formaSugerida").GetString(), r.Json.GetProperty("status").GetString()));
        Assert.StartsWith("2026-12-14", r.Json.GetProperty("vencimento").GetString());
        Assert.Equal([11, 12, 1], r.Json.GetProperty("meses").EnumerateArray().Select(m => m.GetProperty("mes").GetInt32()));

        var outroMes = await loja.Painel.Get($"{RotaExtrato}/linhas/{linha}/fatura?cartaoId={cartao}&ano=2026&mes=11");
        Assert.Equal((11, 0m), (outroMes.Json.GetProperty("mes").GetInt32(), outroMes.Json.GetProperty("devido").GetDecimal() - outroMes.Json.GetProperty("devido").GetDecimal()));
    }

    [FatoIntegracao]
    public async Task Previa_sugere_total_quando_o_valor_fecha_com_a_fatura()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        var linha = await LinhaAsync(loja, conta, -488.23m);
        var r = await loja.Painel.Get($"{RotaExtrato}/linhas/{linha}/fatura?cartaoId={cartao}");
        Assert.Equal("total", r.Json.GetProperty("formaSugerida").GetString());
    }

    // ── Pagar a fatura ───────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Parcelado_com_entrada_do_extrato_financia_o_resto_e_desfazer_volta_tudo()
    {
        var (loja, conta, cartao) = await CenarioAsync(saldo: 1000m);
        var linha = await LinhaAsync(loja, conta, -187.47m);

        var r = await loja.Painel.Post(PagarFatura(linha), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "parcelado", totalParcelas = 2 });

        Assert.Equal(200, r.Codigo);
        var fatura = (await api.FaturasDoCartaoNoBancoAsync(cartao)).Single();
        Assert.Equal(("financiada", 187.47m, conta, Utc(2026, 12, 14)), (fatura.Status, fatura.ValorPago, fatura.ContaBancariaId, fatura.PagoEm));
        var parcelas = (await api.LancamentosDaLojaNoBancoAsync(loja.Id)).Where(l => l.FaturaCartaoId == fatura.Id).ToList();
        Assert.Equal([150.38m, 150.38m], parcelas.Select(p => p.Valor));                      // (488,23 - 187,47) / 2 = 150,38 (sem juros)
        Assert.All(parcelas, p => Assert.Equal(("pendente", "pagar", cartao), (p.Status, p.Tipo, p.CartaoOrigemId!.Value)));
        Assert.Equal(1000m - 187.47m, await loja.SaldoDaContaAsync(conta));                    // só a entrada saiu da conta

        var depois = await loja.LinhaPorDescricaoAsync("Mercado pago");
        Assert.Equal(("conciliada", "fatura"), (depois.GetProperty("status").GetString(), depois.GetProperty("decisao").GetString()));
        var info = depois.GetProperty("fatura");
        Assert.Equal(("Mercado Pago", 2026, 12, "financiada", false), (info.GetProperty("cartaoNome").GetString(), info.GetProperty("ano").GetInt32(), info.GetProperty("mes").GetInt32(),
            info.GetProperty("status").GetString(), info.GetProperty("antecipado").GetBoolean()));
        Assert.Equal(400, (await loja.Painel.Post(PagarFatura(linha), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "parcelado", totalParcelas = 2 })).Codigo);   // já decidida

        Assert.Equal(200, (await loja.Painel.Post($"{RotaExtrato}/linhas/{linha}/desfazer")).Codigo);

        var reaberta = (await api.FaturasDoCartaoNoBancoAsync(cartao)).Single();
        Assert.Equal(("pendente", 0m, null), (reaberta.Status, reaberta.ValorPago, reaberta.ContaBancariaId));
        Assert.DoesNotContain(await api.LancamentosDaLojaNoBancoAsync(loja.Id), l => l.FaturaCartaoId == fatura.Id);
        Assert.Equal(1000m, await loja.SaldoDaContaAsync(conta));
        Assert.Equal("pendente", (await loja.LinhaPorDescricaoAsync("Mercado pago")).GetProperty("status").GetString());
    }

    [FatoIntegracao]
    public async Task Parcelado_usa_os_juros_do_cartao_e_a_primeira_parcela_escolhida()
    {
        var (loja, conta, cartao) = await CenarioAsync(juros: 5m);
        var linha = await LinhaAsync(loja, conta, -188.23m);

        var r = await loja.Painel.Post(PagarFatura(linha), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "parcelado", totalParcelas = 3, primeiraParcela = "2027-03-01" });

        Assert.Equal(200, r.Codigo);
        var parcelas = (await api.LancamentosDaLojaNoBancoAsync(loja.Id)).Where(l => l.CartaoOrigemId == cartao).OrderBy(l => l.NumeroParcela).ToList();
        Assert.Equal(3, parcelas.Count);
        Assert.Equal(Math.Round(300m * (1 + 0.05m * 3) / 3, 2), parcelas[0].Valor);          // juros simples da fatura: taxa x parcelas
        Assert.Equal([3, 4, 5], parcelas.Select(p => p.Vencimento.Month));
    }

    [FatoIntegracao]
    public async Task Total_paga_a_fatura_inteira_so_se_o_valor_do_extrato_fecha_e_desfazer_reabre()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        var diferente = await LinhaAsync(loja, conta, -400m, "Pix enviado - Mercado pago A");
        var certa = await LinhaAsync(loja, conta, -488.23m, "Pix enviado - Mercado pago B");

        var erro = await loja.Painel.Post(PagarFatura(diferente), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "total" });
        Assert.Equal(400, erro.Codigo);
        Assert.Contains("diferente do total da fatura (R$ 488,23)", erro.Erro);
        Assert.Empty(await api.FaturasDoCartaoNoBancoAsync(cartao));

        Assert.Equal(200, (await loja.Painel.Post(PagarFatura(certa), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "total" })).Codigo);
        var fatura = (await api.FaturasDoCartaoNoBancoAsync(cartao)).Single();
        Assert.Equal(("pago", 488.23m, Utc(2026, 12, 14)), (fatura.Status, fatura.ValorPago, fatura.PagoEm));
        Assert.Equal(1000m - 488.23m, await loja.SaldoDaContaAsync(conta));

        Assert.Equal(200, (await loja.Painel.Post($"{RotaExtrato}/linhas/{certa}/desfazer")).Codigo);
        Assert.Equal(("pendente", 0m), ((await api.FaturasDoCartaoNoBancoAsync(cartao)).Single().Status, (await api.FaturasDoCartaoNoBancoAsync(cartao)).Single().ValorPago));
        Assert.Equal(1000m, await loja.SaldoDaContaAsync(conta));
    }

    [FatoIntegracao]
    public async Task Parcial_paga_parte_e_o_resto_vira_saldo_rotativo_com_juros_na_proxima_fatura()
    {
        var (loja, conta, cartao) = await CenarioAsync(juros: 10m);
        var linha = await LinhaAsync(loja, conta, -88.23m);

        Assert.Equal(200, (await loja.Painel.Post(PagarFatura(linha), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "parcial" })).Codigo);

        var fatura = (await api.FaturasDoCartaoNoBancoAsync(cartao)).Single();
        Assert.Equal(("parcial", 88.23m), (fatura.Status, fatura.ValorPago));
        var rotativo = (await api.ComprasDoCartaoNoBancoAsync(cartao)).Single(c => c.EhJurosRotativo);
        Assert.Equal(440m, rotativo.Valor);                                                    // (488,23 - 88,23) x 1,10

        Assert.Equal(200, (await loja.Painel.Post($"{RotaExtrato}/linhas/{linha}/desfazer")).Codigo);
        Assert.Equal("pendente", (await api.FaturasDoCartaoNoBancoAsync(cartao)).Single().Status);
    }

    [FatoIntegracao]
    public async Task Antecipacao_vira_adiantamento_na_conta_e_data_do_extrato_e_a_fatura_continua_aberta()
    {
        var (loja, conta, cartao) = await CenarioAsync(saldo: 1000m);
        var linha = await LinhaAsync(loja, conta, -100m);

        Assert.Equal(200, (await loja.Painel.Post(PagarFatura(linha), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "antecipado" })).Codigo);

        var fatura = (await api.FaturasDoCartaoNoBancoAsync(cartao)).Single();
        Assert.Equal("pendente", fatura.Status);
        var ant = (await api.AntecipadosDaFaturaNoBancoAsync(fatura.Id)).Single();
        Assert.Equal((100m, conta, Utc(2026, 12, 14)), (ant.Valor, ant.ContaBancariaId, ant.Data));
        Assert.Equal(900m, await loja.SaldoDaContaAsync(conta));
        var info = (await loja.LinhaPorDescricaoAsync("Mercado pago")).GetProperty("fatura");
        Assert.True(info.GetProperty("antecipado").GetBoolean());

        Assert.Equal(200, (await loja.Painel.Post($"{RotaExtrato}/linhas/{linha}/desfazer")).Codigo);
        Assert.Empty(await api.AntecipadosDaFaturaNoBancoAsync(fatura.Id));
        Assert.Equal(1000m, await loja.SaldoDaContaAsync(conta));
    }

    [FatoIntegracao]
    public async Task Antecipacao_pelo_extrato_vai_ate_o_total_que_a_tela_mostra_com_a_parcela_de_financiamento_do_mes()
    {
        var (loja, conta, cartao) = await CenarioAsync();                                               // compras do ciclo de dez/2026: 488,23
        await api.ParcelaDeFinanciamentoNoBancoAsync(loja.Id, conta, cartao, Utc(2026, 12, 14), 100m);   // total da tela: 588,23
        var acima = await LinhaAsync(loja, conta, -588.24m, "Pix enviado - Mercado pago acima");
        var exata = await LinhaAsync(loja, conta, -588.23m, "Pix enviado - Mercado pago exata");

        Assert.Equal((400, "O valor adiantado não pode ultrapassar o total da fatura."), await Erro(loja.Painel.Post(PagarFatura(acima), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "antecipado" })));
        Assert.Equal(200, (await loja.Painel.Post(PagarFatura(exata), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "antecipado" })).Codigo);

        var fatura = (await api.FaturasDoCartaoNoBancoAsync(cartao)).Single();
        Assert.Equal(588.23m, Assert.Single(await api.AntecipadosDaFaturaNoBancoAsync(fatura.Id)).Valor);
    }

    [FatoIntegracao]
    public async Task Antecipacao_nao_passa_do_total_da_fatura_nem_aceita_data_futura()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        var grande = await LinhaAsync(loja, conta, -500m, "Pix enviado - Mercado pago grande");
        var futura = await LinhaAsync(loja, conta, -10m, "Pix enviado - Mercado pago futuro", "20990101");

        Assert.Equal((400, "O valor adiantado não pode ultrapassar o total da fatura."), await Erro(loja.Painel.Post(PagarFatura(grande), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "antecipado" })));
        Assert.Equal((400, "A data não pode ser no futuro."), await Erro(loja.Painel.Post(PagarFatura(futura), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "antecipado" })));
        Assert.All(await loja.LinhasDoExtratoAsync(), l => Assert.Equal("pendente", l.GetProperty("status").GetString()));
    }

    [FatoIntegracao]
    public async Task Pedidos_invalidos_sao_recusados_sem_mexer_em_nada()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        var outra = await api.NovaLojaAsync();
        var cartaoDeOutra = (await outra.Painel.Post($"{Rota}/cartoes", new { nome = "Alheio", limite = 1m, diaFechamento = 1, diaVencimento = 5, contaBancariaId = await outra.ContaPelaApiAsync() })).Json.GetProperty("id").GetGuid();
        var saida = await LinhaAsync(loja, conta, -100m);
        var entrada = await LinhaAsync(loja, conta, 100m, "Pix recebido - Cliente");

        Assert.Equal((400, "Só uma saída do extrato pode pagar a fatura de um cartão."), await Erro(loja.Painel.Post(PagarFatura(entrada), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "antecipado" })));
        Assert.Equal(404, (await loja.Painel.Post(PagarFatura(saida), new { cartaoId = Guid.NewGuid(), ano = 2026, mes = 12, modo = "antecipado" })).Codigo);
        Assert.Equal(404, (await loja.Painel.Post(PagarFatura(saida), new { cartaoId = cartaoDeOutra, ano = 2026, mes = 12, modo = "antecipado" })).Codigo);
        Assert.Equal(404, (await loja.Painel.Post(PagarFatura(Guid.NewGuid()), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "antecipado" })).Codigo);
        Assert.Equal((400, "Mês da fatura inválido."), await Erro(loja.Painel.Post(PagarFatura(saida), new { cartaoId = cartao, ano = 2026, mes = 13, modo = "antecipado" })));
        Assert.Contains("Escolha como a fatura foi paga", (await loja.Painel.Post(PagarFatura(saida), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "pago" })).Erro);
        Assert.Contains("Escolha como a fatura foi paga", (await loja.Painel.Post(PagarFatura(saida), new { cartaoId = cartao, ano = 2026, mes = 12 })).Erro);
        Assert.Equal((400, "Escolha entre 2 e 24 parcelas."), await Erro(loja.Painel.Post(PagarFatura(saida), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "parcelado", totalParcelas = 1 })));
        var grande = await LinhaAsync(loja, conta, -600m, "Pix enviado - Mercado pago grande");
        Assert.Contains("menor que o total", (await loja.Painel.Post(PagarFatura(grande), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "parcial" })).Erro);

        Assert.All(await loja.LinhasDoExtratoAsync(), l => Assert.Equal("pendente", l.GetProperty("status").GetString()));
        Assert.Equal(404, (await outra.Painel.Post(PagarFatura(saida), new { cartaoId = cartaoDeOutra, ano = 2026, mes = 12, modo = "antecipado" })).Codigo);   // linha de outra loja
        Assert.Equal(404, (await outra.Painel.Get($"{RotaExtrato}/linhas/{saida}/fatura?cartaoId={cartaoDeOutra}")).Codigo);
    }

    [FatoIntegracao]
    public async Task Fatura_que_ja_foi_paga_nao_recebe_outra_linha()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        var primeira = await LinhaAsync(loja, conta, -488.23m, "Pix enviado - Mercado pago 1");
        var segunda = await LinhaAsync(loja, conta, -488.23m, "Pix enviado - Mercado pago 2");
        await loja.Painel.Post(PagarFatura(primeira), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "total" });

        var r = await loja.Painel.Post(PagarFatura(segunda), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "total" });

        Assert.Equal(400, r.Codigo);
        Assert.Contains("já está paga", r.Erro);
    }

    [FatoIntegracao]
    public async Task Desfazer_recusa_se_a_fatura_mudou_ou_se_uma_parcela_ja_foi_paga()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        var linhaParcelada = await LinhaAsync(loja, conta, -187.47m, "Pix enviado - Mercado pago parcelada");
        await loja.Painel.Post(PagarFatura(linhaParcelada), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "parcelado", totalParcelas = 2 });
        var parcela = (await api.LancamentosDaLojaNoBancoAsync(loja.Id)).First(l => l.CartaoOrigemId == cartao);

        // o usuário pagou a primeira parcela
        await loja.Painel.Post($"{Rota}/lancamentos/{parcela.Id}/pagamento", new { pago = true });
        var r = await loja.Painel.Post($"{RotaExtrato}/linhas/{linhaParcelada}/desfazer");
        Assert.Equal(409, r.Codigo);
        Assert.Contains("parcela deste parcelamento já foi paga", r.Erro);
        Assert.Equal("financiada", (await api.FaturasDoCartaoNoBancoAsync(cartao)).Single().Status);

        // outra fatura: o usuário desfez o pagamento por Cartões e pagou de outro jeito
        var linhaTotal = await LinhaAsync(loja, conta, -100m, "Pix enviado - Mercado pago parte", "20261215");
        await loja.CompraNoCartaoAsync(cartao, 100m, "2027-01-05", "Compra de janeiro");
        Assert.Equal(200, (await loja.Painel.Post(PagarFatura(linhaTotal), new { cartaoId = cartao, ano = 2027, mes = 1, modo = "total" })).Codigo);
        await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/pagamento?ano=2027&mes=1", new { modo = "desfazer" });
        await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/pagamento?ano=2027&mes=1", new { modo = "parcial", valorPago = 30m });
        var conflito = await loja.Painel.Post($"{RotaExtrato}/linhas/{linhaTotal}/desfazer");
        Assert.Equal((409, "Esta fatura foi alterada"), (conflito.Codigo, conflito.Erro[..24]));
    }

    [FatoIntegracao]
    public async Task Linha_de_pagamento_de_fatura_aparece_so_na_loja_dona()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        var outra = await api.NovaLojaAsync();
        var linha = await LinhaAsync(loja, conta, -187.47m);
        await loja.Painel.Post(PagarFatura(linha), new { cartaoId = cartao, ano = 2026, mes = 12, modo = "parcelado", totalParcelas = 2 });

        Assert.Empty(await outra.LinhasDoExtratoAsync("conciliada"));
        Assert.Equal(404, (await outra.Painel.Post($"{RotaExtrato}/linhas/{linha}/desfazer")).Codigo);
        Assert.Equal("financiada", (await api.FaturasDoCartaoNoBancoAsync(cartao)).Single().Status);
    }

    // ── Transferência entre contas ───────────────────────────────────────────

    private static string Transferencia(Guid linha) => $"{RotaExtrato}/linhas/{linha}/transferencia";

    [FatoIntegracao]
    public async Task Saida_do_extrato_registra_a_transferencia_para_a_outra_conta_e_desfazer_apaga_os_dois_lados()
    {
        var (loja, santander, _) = await CenarioAsync(saldo: 1000m);
        var caixa = await loja.ContaPelaApiAsync("Caixa da loja", 50m);
        var linha = await LinhaAsync(loja, santander, -500m, "TRANSFERENCIA PARA CAIXA");

        var r = await loja.Painel.Post(Transferencia(linha), new { contaOutraId = caixa });

        Assert.Equal(200, r.Codigo);
        Assert.Equal((500m, 550m), (await loja.SaldoDaContaAsync(santander), await loja.SaldoDaContaAsync(caixa)));
        var grupo = r.Json.GetProperty("transferenciaGrupoId").GetGuid();
        var ajustes = await api.NoBancoAsync(db => db.AjustesContaBancaria.AsNoTracking().Where(a => a.TransferenciaGrupoId == grupo).OrderBy(a => a.Tipo).ToListAsync());
        Assert.Equal([("entrada", caixa, 500m), ("saida", santander, 500m)], ajustes.Select(a => (a.Tipo, a.ContaBancariaId, a.Valor)));
        Assert.All(ajustes, a => Assert.Equal((Utc(2026, 12, 14), loja.Id), (a.CriadoEm, a.LojaId)));
        Assert.Equal("Transferência para Caixa da loja — extrato bancário", ajustes.Single(a => a.Tipo == "saida").Observacao);
        Assert.Equal("Transferência de Santander — extrato bancário", ajustes.Single(a => a.Tipo == "entrada").Observacao);

        var depois = await loja.LinhaPorDescricaoAsync("TRANSFERENCIA");
        Assert.Equal(("conciliada", "transferiu", "Caixa da loja"), (depois.GetProperty("status").GetString(), depois.GetProperty("decisao").GetString(), depois.GetProperty("transferencia").GetProperty("outraContaNome").GetString()));

        Assert.Equal(200, (await loja.Painel.Post($"{RotaExtrato}/linhas/{linha}/desfazer")).Codigo);
        Assert.Equal((1000m, 50m), (await loja.SaldoDaContaAsync(santander), await loja.SaldoDaContaAsync(caixa)));
        Assert.Empty(await api.NoBancoAsync(db => db.AjustesContaBancaria.Where(a => a.TransferenciaGrupoId == grupo).ToListAsync()));
        Assert.Equal("pendente", (await loja.LinhaPorDescricaoAsync("TRANSFERENCIA")).GetProperty("status").GetString());
    }

    [FatoIntegracao]
    public async Task Entrada_do_extrato_registra_a_transferencia_vinda_da_outra_conta()
    {
        var (loja, santander, _) = await CenarioAsync(saldo: 100m);
        var caixa = await loja.ContaPelaApiAsync("Caixa da loja", 700m);
        var linha = await LinhaAsync(loja, santander, 300m, "TRANSFERENCIA DO CAIXA");

        Assert.Equal(200, (await loja.Painel.Post(Transferencia(linha), new { contaOutraId = caixa })).Codigo);

        Assert.Equal((400m, 400m), (await loja.SaldoDaContaAsync(santander), await loja.SaldoDaContaAsync(caixa)));
    }

    [FatoIntegracao]
    public async Task Ponta_da_transferencia_ja_registrada_so_liga_a_linha_sem_contar_duas_vezes()
    {
        var (loja, santander, _) = await CenarioAsync(saldo: 1000m);
        var caixa = await loja.ContaPelaApiAsync("Caixa da loja", 0m);
        var saida = await LinhaAsync(loja, santander, -500m, "TRANSFERENCIA PARA CAIXA");
        var grupo = (await loja.Painel.Post(Transferencia(saida), new { contaOutraId = caixa })).Json.GetProperty("transferenciaGrupoId").GetGuid();
        var segunda = await LinhaAsync(loja, caixa, 500m, "TRANSFERENCIA DO SANTANDER");   // o extrato da outra conta traz a entrada

        var sugestao = (await loja.LinhaPorDescricaoAsync("TRANSFERENCIA DO SANTANDER")).GetProperty("sugestao").GetProperty("transferenciaExistente");
        Assert.Equal((grupo, 500m), (sugestao.GetProperty("grupoId").GetGuid(), sugestao.GetProperty("valor").GetDecimal()));
        var saldosAntes = (await loja.SaldoDaContaAsync(santander), await loja.SaldoDaContaAsync(caixa));

        var r = await loja.Painel.Post(Transferencia(segunda), new { contaOutraId = santander, transferenciaGrupoId = grupo });

        Assert.Equal(200, r.Codigo);
        Assert.Equal(saldosAntes, (await loja.SaldoDaContaAsync(santander), await loja.SaldoDaContaAsync(caixa)));
        Assert.Equal(2, (await api.NoBancoAsync(db => db.AjustesContaBancaria.Where(a => a.TransferenciaGrupoId == grupo).ToListAsync())).Count);
        Assert.Equal("ja_registrada", (await loja.LinhaPorDescricaoAsync("TRANSFERENCIA DO SANTANDER")).GetProperty("decisao").GetString());

        // quem registrou a transferência não pode desfazê-la enquanto a outra ponta está ligada a ela
        var recusa = await loja.Painel.Post($"{RotaExtrato}/linhas/{saida}/desfazer");
        Assert.Equal(409, recusa.Codigo);
        Assert.Contains("A outra ponta desta transferência", recusa.Erro);
        Assert.Equal(2, (await api.NoBancoAsync(db => db.AjustesContaBancaria.Where(a => a.TransferenciaGrupoId == grupo).ToListAsync())).Count);

        // a transferência não "sobra" como sugestão para outra linha, e desfazer a ligação não apaga nada
        var terceira = await LinhaAsync(loja, caixa, 500m, "OUTRA ENTRADA IGUAL");
        Assert.Equal(JsonValueKind.Null, (await loja.LinhaPorDescricaoAsync("OUTRA ENTRADA IGUAL")).GetProperty("sugestao").GetProperty("transferenciaExistente").ValueKind);
        Assert.Equal((400, "Essa transferência já está ligada a outra linha do extrato."), await Erro(loja.Painel.Post(Transferencia(terceira), new { contaOutraId = santander, transferenciaGrupoId = grupo })));

        Assert.Equal(200, (await loja.Painel.Post($"{RotaExtrato}/linhas/{segunda}/desfazer")).Codigo);
        Assert.Equal(saldosAntes, (await loja.SaldoDaContaAsync(santander), await loja.SaldoDaContaAsync(caixa)));
        Assert.Equal(2, (await api.NoBancoAsync(db => db.AjustesContaBancaria.Where(a => a.TransferenciaGrupoId == grupo).ToListAsync())).Count);
    }

    [FatoIntegracao]
    public async Task Ligar_a_transferencia_errada_ou_contas_invalidas_e_recusado()
    {
        var (loja, santander, _) = await CenarioAsync(saldo: 1000m);
        var caixa = await loja.ContaPelaApiAsync("Caixa da loja");
        var terceira = await loja.ContaPelaApiAsync("Poupança");
        var outra = await api.NovaLojaAsync();
        var contaAlheia = await outra.ContaPelaApiAsync("Alheia");
        var saida = await LinhaAsync(loja, santander, -500m, "TRANSFERENCIA PARA CAIXA");
        var grupo = (await loja.Painel.Post(Transferencia(await LinhaAsync(loja, santander, -500m, "OUTRA TRANSFERENCIA")), new { contaOutraId = caixa })).Json.GetProperty("transferenciaGrupoId").GetGuid();
        var entrada = await LinhaAsync(loja, caixa, 500m, "ENTRADA NO CAIXA");

        Assert.Equal((400, "Escolha a outra conta: ela precisa ser diferente da conta deste extrato."), await Erro(loja.Painel.Post(Transferencia(saida), new { contaOutraId = santander })));
        Assert.Equal(404, (await loja.Painel.Post(Transferencia(saida), new { contaOutraId = contaAlheia })).Codigo);
        Assert.Equal(404, (await loja.Painel.Post(Transferencia(saida), new { contaOutraId = Guid.NewGuid() })).Codigo);
        // sentido errado (uma saída ligada à transferência que entrou nesta conta), outra conta e grupo inexistente
        Assert.Contains("não combina com esta linha", (await loja.Painel.Post(Transferencia(entrada), new { contaOutraId = terceira, transferenciaGrupoId = grupo })).Erro);
        Assert.Contains("não combina com esta linha", (await loja.Painel.Post(Transferencia(saida), new { contaOutraId = caixa, transferenciaGrupoId = Guid.NewGuid() })).Erro);
        Assert.Contains("não combina com esta linha", (await loja.Painel.Post(Transferencia(await LinhaAsync(loja, santander, -499m, "VALOR DIFERENTE")), new { contaOutraId = caixa, transferenciaGrupoId = grupo })).Erro);
        Assert.Equal(404, (await outra.Painel.Post(Transferencia(saida), new { contaOutraId = contaAlheia })).Codigo);   // linha de outra loja
        Assert.Equal(404, (await loja.Painel.Post(Transferencia(Guid.NewGuid()), new { contaOutraId = caixa })).Codigo);

        var zero = await LinhaAsync(loja, santander, 0m, "AJUSTE ZERO");
        Assert.Equal((400, "Esta linha tem valor zero e não pode virar lançamento."), await Erro(loja.Painel.Post(Transferencia(zero), new { contaOutraId = caixa })));
    }

    [FatoIntegracao]
    public async Task Desfazer_a_transferencia_recusa_se_os_ajustes_foram_alterados()
    {
        var (loja, santander, _) = await CenarioAsync(saldo: 1000m);
        var caixa = await loja.ContaPelaApiAsync("Caixa da loja");
        var linha = await LinhaAsync(loja, santander, -500m, "TRANSFERENCIA PARA CAIXA");
        var grupo = (await loja.Painel.Post(Transferencia(linha), new { contaOutraId = caixa })).Json.GetProperty("transferenciaGrupoId").GetGuid();
        await api.NoBancoAsync(async db =>
        {
            var a = await db.AjustesContaBancaria.FirstAsync(x => x.TransferenciaGrupoId == grupo && x.Tipo == "saida");
            a.Valor = 450m;
            await db.SaveChangesAsync();
        });

        var r = await loja.Painel.Post($"{RotaExtrato}/linhas/{linha}/desfazer");

        Assert.Equal(409, r.Codigo);
        Assert.Contains("transferência foi alterada", r.Erro);
        Assert.Equal(2, (await api.NoBancoAsync(db => db.AjustesContaBancaria.Where(a => a.TransferenciaGrupoId == grupo).ToListAsync())).Count);
    }

    [FatoIntegracao]
    public async Task Transferencia_excluida_depois_nao_impede_de_desfazer()
    {
        var (loja, santander, _) = await CenarioAsync();
        var caixa = await loja.ContaPelaApiAsync("Caixa da loja");
        var linha = await LinhaAsync(loja, santander, -500m, "TRANSFERENCIA PARA CAIXA");
        var grupo = (await loja.Painel.Post(Transferencia(linha), new { contaOutraId = caixa })).Json.GetProperty("transferenciaGrupoId").GetGuid();
        await api.NoBancoAsync(async db => { db.AjustesContaBancaria.RemoveRange(db.AjustesContaBancaria.Where(a => a.TransferenciaGrupoId == grupo)); await db.SaveChangesAsync(); });

        Assert.Equal(200, (await loja.Painel.Post($"{RotaExtrato}/linhas/{linha}/desfazer")).Codigo);
        Assert.Equal("pendente", (await loja.LinhaPorDescricaoAsync("TRANSFERENCIA")).GetProperty("status").GetString());
    }

    [FatoIntegracao]
    public async Task Todas_as_rotas_novas_exigem_login()
    {
        var (loja, _, cartao) = await CenarioAsync();
        var id = Guid.NewGuid();
        Assert.Equal(401, (await loja.Site.Get($"{RotaExtrato}/linhas/{id}/fatura?cartaoId={cartao}")).Codigo);
        Assert.Equal(401, (await loja.Site.Post(PagarFatura(id), new { })).Codigo);
        Assert.Equal(401, (await loja.Site.Post(Transferencia(id), new { })).Codigo);
    }
}
