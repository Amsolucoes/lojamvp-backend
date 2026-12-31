using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Criar um lançamento JÁ PAGO com data passada: o PagoEm é o dia informado (meio-dia UTC), não o momento do cadastro. Data futura (pagamento adiantado) segue usando o agora.
[Collection(ColecaoApi.Nome)]
public class FinanceiroPagoEmAoCriarApiTests(ApiFixture api)
{
    private static DateTime Meio(DateTime d) => new(d.Year, d.Month, d.Day, 12, 0, 0, DateTimeKind.Utc);
    private static string Dia(DateTime d) => d.ToString("yyyy-MM-dd");
    private static void PertoDeAgora(DateTime? pagoEm) => Assert.InRange((DateTime.UtcNow - pagoEm!.Value).TotalMinutes, -1, 5);

    // ── Avulso ───────────────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Avulso_pago_com_data_passada_grava_o_PagoEm_no_dia_informado()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var dia = DateTime.UtcNow.Date.AddDays(-5);

        var id = await loja.AvulsoPelaApiAsync(conta, jaPago: true, vencimento: Dia(dia));

        var l = await api.LancamentoNoBancoPorIdAsync(id);
        Assert.Equal(("pago", Meio(dia), Meio(dia)), (l.Status, l.PagoEm, l.Vencimento));
    }

    [FatoIntegracao]
    public async Task Avulso_pago_com_a_data_de_hoje_usa_o_dia_informado_ao_meio_dia()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var hoje = DateTime.UtcNow.Date;

        var id = await loja.AvulsoPelaApiAsync(conta, jaPago: true, vencimento: Dia(hoje));

        Assert.Equal(Meio(hoje), (await api.LancamentoNoBancoPorIdAsync(id)).PagoEm);
    }

    [FatoIntegracao]
    public async Task Avulso_pago_com_data_futura_usa_o_agora()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();

        var id = await loja.AvulsoPelaApiAsync(conta, jaPago: true, vencimento: Dia(DateTime.UtcNow.Date.AddDays(10)));

        PertoDeAgora((await api.LancamentoNoBancoPorIdAsync(id)).PagoEm);
    }

    [FatoIntegracao]
    public async Task Avulso_pendente_com_data_passada_continua_sem_PagoEm()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();

        var id = await loja.AvulsoPelaApiAsync(conta, jaPago: false, vencimento: Dia(DateTime.UtcNow.Date.AddDays(-5)));

        var l = await api.LancamentoNoBancoPorIdAsync(id);
        Assert.Equal(("pendente", null), (l.Status, l.PagoEm));
    }

    // ── Parcelado ────────────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Parcelado_pago_com_data_passada_a_primeira_parcela_paga_no_dia_informado_e_as_outras_sem_PagoEm()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var dia = DateTime.UtcNow.Date.AddDays(-5);

        var r = await loja.Painel.Post($"{Rota}/lancamentos/parcelado", new { contaBancariaId = conta, tipo = "pagar", descricao = "Sofá", valorParcela = 100m, totalParcelas = 3, primeiroVencimento = Dia(dia), jaPago = true });
        r.DeveSerSucesso();

        var parcelas = (await api.GrupoNoBancoAsync(r.Json.GetProperty("grupoParcelamentoId").GetGuid())).OrderBy(p => p.NumeroParcela).ToList();
        Assert.Equal(("pago", Meio(dia)), (parcelas[0].Status, parcelas[0].PagoEm));
        Assert.All(parcelas.Skip(1), p => Assert.Equal(("pendente", null), (p.Status, p.PagoEm)));
    }

    [FatoIntegracao]
    public async Task Parcelado_pago_com_primeiro_vencimento_futuro_usa_o_agora()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();

        var r = await loja.Painel.Post($"{Rota}/lancamentos/parcelado", new { contaBancariaId = conta, tipo = "pagar", descricao = "Sofá", valorParcela = 100m, totalParcelas = 2, primeiroVencimento = Dia(DateTime.UtcNow.Date.AddDays(20)), jaPago = true });
        r.DeveSerSucesso();

        var primeira = (await api.GrupoNoBancoAsync(r.Json.GetProperty("grupoParcelamentoId").GetGuid())).Single(p => p.NumeroParcela == 1);
        PertoDeAgora(primeira.PagoEm);
    }

    // ── Fixo ─────────────────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Fixo_pago_com_primeira_ocorrencia_no_passado_grava_o_PagoEm_no_dia_da_ocorrencia()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();

        // Dia 1 do mês: a ocorrência do mês atual é sempre de hoje para trás
        (await loja.Painel.Post($"{Rota}/fixos", new { contaBancariaId = conta, tipo = "pagar", descricao = "Seguro", valor = 50m, diaVencimento = 1, jaPago = true })).DeveSerSucesso();

        var todas = await api.LancamentosDaLojaNoBancoAsync(loja.Id);
        var primeira = todas.OrderBy(l => l.Vencimento).First();
        Assert.Equal(1, primeira.Vencimento.Day);
        Assert.Equal(("pago", Meio(primeira.Vencimento)), (primeira.Status, primeira.PagoEm));
        Assert.Equal(1, todas.Count(l => l.Status == "pago"));
    }

    [FatoIntegracao]
    public async Task Fixo_pago_com_primeira_ocorrencia_no_futuro_usa_o_agora()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var inicio = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(2);

        (await loja.Painel.Post($"{Rota}/fixos", new { contaBancariaId = conta, tipo = "pagar", descricao = "Seguro", valor = 50m, diaVencimento = 15, dataInicio = Dia(inicio), jaPago = true })).DeveSerSucesso();

        var primeira = (await api.LancamentosDaLojaNoBancoAsync(loja.Id)).OrderBy(l => l.Vencimento).First();
        Assert.Equal("pago", primeira.Status);
        PertoDeAgora(primeira.PagoEm);
    }
}
