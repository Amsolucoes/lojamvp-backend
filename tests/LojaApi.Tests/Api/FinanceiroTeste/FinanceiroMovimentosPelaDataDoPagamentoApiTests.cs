using System.Text.Json;
using LojaApi.Models;
using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// pagar-unificado e receber-unificado com pelaDataDoPagamento=true: a conta PAGA entra no período pelo DIA DO PAGAMENTO (pago_em, UTC) e a pendente continua pelo VENCIMENTO.
// Cada conta aparece em exatamente um mês. Sem o parâmetro (padrão false) tudo continua pelo vencimento, como sempre.
// Cartão de teste: fecha dia 10 e vence dia 15.
[Collection(ColecaoApi.Nome)]
public class FinanceiroMovimentosPelaDataDoPagamentoApiTests(ApiFixture api)
{
    private static DateTime Meio(int a, int m, int d, int hora = 12, int min = 0) => new(a, m, d, hora, min, 0, DateTimeKind.Utc);

    private Task SemearAsync(LojaTeste loja, Guid conta, string tipo, string descricao, DateTime vencimento, DateTime? pagoEm) =>
        api.NoBancoAsync(async db =>
        {
            db.LancamentosFinanceiros.Add(new LancamentoFinanceiro
            {
                LojaId = loja.Id, ContaBancariaId = conta, Tipo = tipo, Modo = "avulsa", Descricao = descricao, Valor = 100m, Vencimento = vencimento,
                Status = pagoEm.HasValue ? "pago" : "pendente", PagoEm = pagoEm,
            });
            await db.SaveChangesAsync();
        });

    private static async Task<List<string?>> PagarAsync(LojaTeste loja, string consulta) =>
        (await loja.Painel.Get($"{Rota}/pagar-unificado?{consulta}")).Json.EnumerateArray().Select(x => x.GetProperty("descricao").GetString()).ToList();

    private static async Task<JsonElement> ReceberRespostaAsync(LojaTeste loja, string consulta)
    {
        var r = await loja.Painel.Get($"{Rota}/receber-unificado?{consulta}");
        Assert.True(r.Codigo == 200, $"{r.Codigo}: {r.Json}");
        return r.Json;
    }

    private static async Task<List<string?>> ReceberAsync(LojaTeste loja, string consulta) =>
        (await ReceberRespostaAsync(loja, consulta)).EnumerateArray().Select(x => x.GetProperty("descricao").GetString()).ToList();

    private const string Dez = "ano=2031&mes=12";
    private const string Jan = "ano=2032&mes=1";
    private const string Pela = "&pelaDataDoPagamento=true";

    // ── Contas a pagar ───────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Paga_adiantada_em_dezembro_com_vencimento_em_janeiro_aparece_em_dezembro_e_nao_em_janeiro()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        await SemearAsync(loja, conta, "pagar", "Adiantada", Meio(2032, 1, 5), Meio(2031, 12, 31));

        Assert.Equal(["Adiantada"], await PagarAsync(loja, Dez + Pela));
        Assert.Empty(await PagarAsync(loja, Jan + Pela));
    }

    [FatoIntegracao]
    public async Task Paga_atrasada_em_janeiro_com_vencimento_em_dezembro_aparece_em_janeiro_e_nao_em_dezembro()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        await SemearAsync(loja, conta, "pagar", "Atrasada", Meio(2031, 12, 20), Meio(2032, 1, 3));

        Assert.Equal(["Atrasada"], await PagarAsync(loja, Jan + Pela));
        Assert.Empty(await PagarAsync(loja, Dez + Pela));
    }

    [FatoIntegracao]
    public async Task Sem_o_parametro_ou_com_false_a_lista_continua_pelo_vencimento()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        await SemearAsync(loja, conta, "pagar", "Adiantada", Meio(2032, 1, 5), Meio(2031, 12, 31));

        Assert.Equal(["Adiantada"], await PagarAsync(loja, Jan));
        Assert.Equal(["Adiantada"], await PagarAsync(loja, Jan + "&pelaDataDoPagamento=false"));
        Assert.Empty(await PagarAsync(loja, Dez));
    }

    [FatoIntegracao]
    public async Task Pendente_e_paga_no_proprio_mes_do_vencimento_nao_mudam_com_o_parametro()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        await SemearAsync(loja, conta, "pagar", "Pendente", Meio(2032, 1, 20), null);
        await SemearAsync(loja, conta, "pagar", "PagaNoMes", Meio(2032, 1, 8), Meio(2032, 1, 7));

        var sem = await PagarAsync(loja, Jan);
        var com = await PagarAsync(loja, Jan + Pela);

        Assert.Equal(["PagaNoMes", "Pendente"], com);   // ordenada pelo dia exibido (7 e 20)
        Assert.Equal(sem.Order(), com.Order());
        Assert.Empty(await PagarAsync(loja, Dez + Pela));
    }

    [FatoIntegracao]
    public async Task Pago_sem_data_de_pagamento_legado_continua_pelo_vencimento()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        await api.NoBancoAsync(async db =>
        {
            db.LancamentosFinanceiros.Add(new LancamentoFinanceiro { LojaId = loja.Id, ContaBancariaId = conta, Tipo = "pagar", Modo = "avulsa", Descricao = "Legado", Valor = 10m, Vencimento = Meio(2032, 1, 9), Status = "pago", PagoEm = null });
            await db.SaveChangesAsync();
        });

        Assert.Equal(["Legado"], await PagarAsync(loja, Jan + Pela));
    }

    [FatoIntegracao]
    public async Task Cada_conta_aparece_em_exatamente_um_mes_nos_dois_modos()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        await SemearAsync(loja, conta, "pagar", "A", Meio(2032, 1, 5), Meio(2031, 12, 31));
        await SemearAsync(loja, conta, "pagar", "B", Meio(2031, 12, 20), Meio(2032, 1, 3));
        await SemearAsync(loja, conta, "pagar", "C", Meio(2032, 1, 20), null);
        await SemearAsync(loja, conta, "pagar", "D", Meio(2032, 1, 8), Meio(2032, 1, 7));

        var porPagamento = (await PagarAsync(loja, Dez + Pela)).Concat(await PagarAsync(loja, Jan + Pela)).Order().ToList();
        var porVencimento = (await PagarAsync(loja, Dez)).Concat(await PagarAsync(loja, Jan)).Order().ToList();

        Assert.Equal(["A", "B", "C", "D"], porPagamento);
        Assert.Equal(["A", "B", "C", "D"], porVencimento);
    }

    [FatoIntegracao]
    public async Task Intervalo_de_ate_tambem_escolhe_a_paga_pelo_dia_do_pagamento_e_o_ultimo_dia_entra()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        await SemearAsync(loja, conta, "pagar", "UltimoDia", Meio(2032, 1, 5), Meio(2031, 12, 31, 23, 59));
        await SemearAsync(loja, conta, "pagar", "PrimeiroDia", Meio(2032, 1, 6), Meio(2032, 1, 1, 0, 0));

        Assert.Equal(["UltimoDia"], await PagarAsync(loja, "de=2031-12-01&ate=2031-12-31" + Pela));
        Assert.Equal(["PrimeiroDia"], await PagarAsync(loja, "de=2032-01-01&ate=2032-01-31" + Pela));
    }

    [FatoIntegracao]
    public async Task Pagamento_antigo_gravado_com_o_agora_as_23h30_em_UTC_menos_4_cai_no_dia_seguinte_em_UTC()
    {
        // Documenta o limite: pago_em é UTC. 23h30 em Campo Grande (31/12) = 03h30 UTC de 01/01; antes do #134 o "agora" era gravado assim e aparece em JANEIRO.
        // Pagamentos novos gravam o dia informado ao meio-dia, que não tem esse problema.
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        await SemearAsync(loja, conta, "pagar", "Antiga", Meio(2032, 1, 5), Meio(2032, 1, 1, 3, 30));

        Assert.Equal(["Antiga"], await PagarAsync(loja, Jan + Pela));
        Assert.Empty(await PagarAsync(loja, Dez + Pela));
    }

    [FatoIntegracao]
    public async Task Pagar_unificado_com_o_parametro_so_enxerga_a_propria_loja()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        await SemearAsync(loja, conta, "pagar", "Minha", Meio(2032, 1, 5), Meio(2031, 12, 31));
        var outra = await api.NovaLojaAsync();

        Assert.Empty(await PagarAsync(outra, Dez + Pela));
    }

    // ── Faturas de cartão ────────────────────────────────────────────────────

    private async Task<(LojaTeste Loja, Guid Conta, Guid Cartao)> CartaoAsync()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var r = await loja.Painel.Post($"{Rota}/cartoes", new { nome = "Cartão Mov", limite = 5000m, diaFechamento = 10, diaVencimento = 15, contaBancariaId = conta, taxaJurosMensal = 0m });
        return (loja, conta, r.Json.GetProperty("id").GetGuid());
    }

    private static async Task<List<JsonElement>> FaturasAsync(LojaTeste loja, string consulta) =>
        (await loja.Painel.Get($"{Rota}/pagar-unificado?{consulta}")).Json.EnumerateArray().Where(x => x.GetProperty("origem").GetString() == "cartao_fatura").ToList();

    private const string Incluir = "&incluirFaturasPagas=true";

    [FatoIntegracao]
    public async Task Fatura_paga_adiantada_aparece_no_mes_do_pagamento_e_nao_no_do_vencimento()
    {
        var (loja, conta, cartao) = await CartaoAsync();
        await loja.CompraNoCartaoAsync(cartao, 200m, "2032-01-05", "Mercado");   // fatura de janeiro (vence 15/01)
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/pagamento?ano=2032&mes=1", new { modo = "total", contaBancariaId = conta, dataPagamento = "2031-12-20" })).DeveSerSucesso();
        var fatura = Assert.Single(await api.FaturasDoCartaoNoBancoAsync(cartao));

        var dezembro = Assert.Single(await FaturasAsync(loja, Dez + Incluir + Pela));
        Assert.Equal((fatura.Id, "pago", 200m, "Fatura Cartão Mov"), (dezembro.GetProperty("id").GetGuid(), dezembro.GetProperty("status").GetString(), dezembro.GetProperty("valor").GetDecimal(), dezembro.GetProperty("descricao").GetString()));
        Assert.Equal(Meio(2031, 12, 20), dezembro.GetProperty("pagoEm").GetDateTime().ToUniversalTime());
        Assert.Empty(await FaturasAsync(loja, Jan + Incluir + Pela));   // nem paga nem pendente em janeiro
    }

    [FatoIntegracao]
    public async Task Fatura_paga_atrasada_aparece_no_mes_do_pagamento_e_nao_no_do_vencimento()
    {
        var (loja, conta, cartao) = await CartaoAsync();
        await loja.CompraNoCartaoAsync(cartao, 150m, "2031-12-05", "Mercado");   // fatura de dezembro (vence 15/12)
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/pagamento?ano=2031&mes=12", new { modo = "total", contaBancariaId = conta, dataPagamento = "2032-01-03" })).DeveSerSucesso();

        Assert.Equal(150m, Assert.Single(await FaturasAsync(loja, Jan + Incluir + Pela)).GetProperty("valor").GetDecimal());
        Assert.Empty(await FaturasAsync(loja, Dez + Incluir + Pela));
    }

    [FatoIntegracao]
    public async Task Sem_o_parametro_a_fatura_paga_continua_no_mes_do_vencimento()
    {
        var (loja, conta, cartao) = await CartaoAsync();
        await loja.CompraNoCartaoAsync(cartao, 200m, "2032-01-05", "Mercado");
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/pagamento?ano=2032&mes=1", new { modo = "total", contaBancariaId = conta, dataPagamento = "2031-12-20" })).DeveSerSucesso();

        Assert.Single(await FaturasAsync(loja, Jan + Incluir));
        Assert.Empty(await FaturasAsync(loja, Dez + Incluir));
    }

    [FatoIntegracao]
    public async Task Fatura_pendente_continua_no_mes_do_vencimento_com_o_parametro()
    {
        var (loja, _, cartao) = await CartaoAsync();
        await loja.CompraNoCartaoAsync(cartao, 200m, "2032-01-05", "Mercado");

        var pendente = Assert.Single(await FaturasAsync(loja, Jan + Incluir + Pela));
        Assert.Equal(("pendente", cartao), (pendente.GetProperty("status").GetString(), pendente.GetProperty("id").GetGuid()));
        Assert.Empty(await FaturasAsync(loja, Dez + Incluir + Pela));
    }

    [FatoIntegracao]
    public async Task Fatura_paga_so_entra_pelo_pagamento_quando_pede_as_faturas_pagas_e_o_modo_detalhado_nao_ganha_linha()
    {
        var (loja, conta, cartao) = await CartaoAsync();
        await loja.CompraNoCartaoAsync(cartao, 200m, "2032-01-05", "Mercado");
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/pagamento?ano=2032&mes=1", new { modo = "total", contaBancariaId = conta, dataPagamento = "2031-12-20" })).DeveSerSucesso();

        Assert.Empty(await FaturasAsync(loja, Dez + Pela));                                   // sem incluirFaturasPagas: nada
        var detalhado = (await loja.Painel.Get($"{Rota}/pagar-unificado?{Dez}{Pela}{Incluir}&modo=detalhado")).Json.EnumerateArray();
        Assert.DoesNotContain(detalhado, x => x.GetProperty("origem").GetString() is "cartao_fatura" or "cartao_item");
    }

    [FatoIntegracao]
    public async Task Fatura_paga_adiantada_totalmente_mostra_o_total_quando_o_valor_pago_e_zero()
    {
        var (loja, conta, cartao) = await CartaoAsync();
        await loja.CompraNoCartaoAsync(cartao, 200m, "2032-01-05", "Mercado");
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/antecipado?ano=2032&mes=1", new { valor = 200m, data = "2025-01-08", contaBancariaId = conta })).DeveSerSucesso();
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/pagamento?ano=2032&mes=1", new { modo = "total", contaBancariaId = conta, dataPagamento = "2031-12-20" })).DeveSerSucesso();

        Assert.Equal(200m, Assert.Single(await FaturasAsync(loja, Dez + Incluir + Pela)).GetProperty("valor").GetDecimal());
    }

    [FatoIntegracao]
    public async Task Fatura_paga_de_outra_loja_nao_aparece_pelo_pagamento()
    {
        var (loja, conta, cartao) = await CartaoAsync();
        await loja.CompraNoCartaoAsync(cartao, 200m, "2032-01-05", "Mercado");
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/pagamento?ano=2032&mes=1", new { modo = "total", contaBancariaId = conta, dataPagamento = "2031-12-20" })).DeveSerSucesso();
        var outra = await api.NovaLojaAsync();

        Assert.Empty(await FaturasAsync(outra, Dez + Incluir + Pela));
    }

    // ── Contas a receber ─────────────────────────────────────────────────────

    private const string DezRec = "de=2031-12-01&ate=2031-12-31";
    private const string JanRec = "de=2032-01-01&ate=2032-01-31";

    [FatoIntegracao]
    public async Task Receita_paga_adiantada_ou_atrasada_aparece_no_mes_do_pagamento()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        await SemearAsync(loja, conta, "receber", "Adiantada", Meio(2032, 1, 5), Meio(2031, 12, 31));
        await SemearAsync(loja, conta, "receber", "Atrasada", Meio(2031, 12, 20), Meio(2032, 1, 3));

        Assert.Equal(["Adiantada"], await ReceberAsync(loja, DezRec + Pela));
        Assert.Equal(["Atrasada"], await ReceberAsync(loja, JanRec + Pela));
    }

    [FatoIntegracao]
    public async Task Receita_sem_o_parametro_ou_pendente_continua_pelo_vencimento()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        await SemearAsync(loja, conta, "receber", "Adiantada", Meio(2032, 1, 5), Meio(2031, 12, 31));
        await SemearAsync(loja, conta, "receber", "Pendente", Meio(2032, 1, 20), null);

        Assert.Equal(["Adiantada", "Pendente"], await ReceberAsync(loja, JanRec));
        Assert.Equal(["Pendente"], await ReceberAsync(loja, JanRec + Pela));
        Assert.Empty(await ReceberAsync(loja, DezRec));
    }

    [FatoIntegracao]
    public async Task Receita_cada_conta_em_exatamente_um_mes_e_o_ultimo_dia_do_periodo_entra()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        await SemearAsync(loja, conta, "receber", "UltimoDia", Meio(2032, 1, 5), Meio(2031, 12, 31, 23, 59));
        await SemearAsync(loja, conta, "receber", "PrimeiroDia", Meio(2031, 12, 5), Meio(2032, 1, 1, 0, 0));

        Assert.Equal(["UltimoDia"], await ReceberAsync(loja, DezRec + Pela));
        Assert.Equal(["PrimeiroDia"], await ReceberAsync(loja, JanRec + Pela));
    }

    [FatoIntegracao]
    public async Task Mensalidade_de_plano_paga_entra_pelo_dia_do_pagamento_e_a_pendente_pelo_mes_de_referencia()
    {
        var loja = await api.NovaLojaAsync();
        var plano = await loja.Painel.Post("/api/planos", new { nome = "Plano Mov", valor = 150m, servicosIds = (string?)null, limiteUsosMes = (int?)null, diasSemana = (int[]?)null });
        plano.DeveSerSucesso();
        var cliente = await loja.ClienteIdAsync("Assinante Mov", "67999990001");
        var assinatura = (await loja.Painel.Post("/api/planos/assinantes", new { clienteId = cliente, planoId = plano.Json.GetProperty("id").GetGuid(), diaVencimento = 10, iniciarProximoMes = false })).Json.GetProperty("id").GetGuid();
        await api.NoBancoAsync(async db =>
        {
            db.PagamentosPlano.RemoveRange(db.PagamentosPlano.Where(p => p.AssinaturaId == assinatura));
            db.PagamentosPlano.Add(new PagamentoPlano { AssinaturaId = assinatura, LojaId = loja.Id, MesReferencia = Meio(2032, 1, 1), Valor = 150m, Status = "pago", PagoEm = Meio(2031, 12, 28) });
            db.PagamentosPlano.Add(new PagamentoPlano { AssinaturaId = assinatura, LojaId = loja.Id, MesReferencia = Meio(2032, 2, 1), Valor = 150m, Status = "pendente" });
            await db.SaveChangesAsync();
        });
        var fev = "de=2032-02-01&ate=2032-02-29";

        Assert.Equal(["Mensalidade - Assinante Mov"], await ReceberAsync(loja, DezRec + Pela));   // paga em 28/12, referente a janeiro
        Assert.Empty(await ReceberAsync(loja, JanRec + Pela));
        Assert.Equal(["Mensalidade - Assinante Mov"], await ReceberAsync(loja, fev + Pela));       // pendente: pelo mês de referência
        Assert.Equal(["Mensalidade - Assinante Mov"], await ReceberAsync(loja, JanRec));           // sem o parâmetro: pelo mês de referência
    }
}
