using System.Text.Json;
using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Movimentos (pagar-unificado com pelaDataDoPagamento + incluirFaturasPagas): cada adiantamento de fatura vira uma linha "pago" no dia em que foi feito (origem "cartao_antecipado"),
// só nesse modo. Cartão: fecha dia 10 e vence dia 15 (a fatura de jan/2032 cobre as compras de 11/12/2031 a 10/01/2032). Os adiantamentos usam datas de 2025 (não podem ser futuras).
[Collection(ColecaoApi.Nome)]
public class FinanceiroMovimentosAntecipadosApiTests(ApiFixture api)
{
    private static DateTime Meio(int a, int m, int d) => new(a, m, d, 12, 0, 0, DateTimeKind.Utc);
    private const string Pela = "&pelaDataDoPagamento=true&incluirFaturasPagas=true";

    private async Task<(LojaTeste Loja, Guid Conta, Guid Cartao)> CenarioAsync(decimal compra = 459.04m)
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Santander", 5000m);
        var r = await loja.Painel.Post($"{Rota}/cartoes", new { nome = "Mercado Pago", limite = 9000m, diaFechamento = 10, diaVencimento = 15, contaBancariaId = conta, taxaJurosMensal = 0m });
        var cartao = r.Json.GetProperty("id").GetGuid();
        await loja.CompraNoCartaoAsync(cartao, compra, "2032-01-05", "Compras");
        return (loja, conta, cartao);
    }

    private static Task<Resposta> Adiantar(LojaTeste loja, Guid cartao, Guid conta, decimal valor, string data, string? obs = null) =>
        loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/antecipado?ano=2032&mes=1", new { valor, data, contaBancariaId = conta, observacao = obs });

    private static async Task<List<JsonElement>> LinhasAsync(LojaTeste loja, string consulta) =>
        (await loja.Painel.Get($"{Rota}/pagar-unificado?{consulta}")).Json.EnumerateArray().ToList();

    private static List<JsonElement> Antecipados(List<JsonElement> linhas) => linhas.Where(x => x.GetProperty("origem").GetString() == "cartao_antecipado").ToList();

    [FatoIntegracao]
    public async Task Adiantamento_aparece_como_linha_paga_no_dia_com_o_formato_das_linhas_de_fatura()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        (await Adiantar(loja, cartao, conta, 156.04m, "2025-01-15")).DeveSerSucesso();
        var antecipado = (await api.FaturasDoCartaoNoBancoAsync(cartao)).Single();
        var id = Assert.Single(await api.AntecipadosDaFaturaNoBancoAsync(antecipado.Id)).Id;

        var linha = Assert.Single(Antecipados(await LinhasAsync(loja, $"ano=2025&mes=1{Pela}")));

        Assert.Equal((id, "Adiantamento · Fatura Mercado Pago", 156.04m, "pago", conta, cartao, "Mercado Pago", "cartao_antecipado"),
            (linha.GetProperty("id").GetGuid(), linha.GetProperty("descricao").GetString(), linha.GetProperty("valor").GetDecimal(), linha.GetProperty("status").GetString(),
             linha.GetProperty("contaBancariaId").GetGuid(), linha.GetProperty("cartaoId").GetGuid(), linha.GetProperty("cartaoNome").GetString(), linha.GetProperty("origem").GetString()));
        Assert.Equal((Meio(2025, 1, 15), Meio(2025, 1, 15)), (linha.GetProperty("vencimento").GetDateTime().ToUniversalTime(), linha.GetProperty("pagoEm").GetDateTime().ToUniversalTime()));
        Assert.Empty(linha.GetProperty("tags").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, linha.GetProperty("categoriaNome").ValueKind);
        Assert.Equal(JsonValueKind.Null, linha.GetProperty("numeroParcela").ValueKind);
    }

    [FatoIntegracao]
    public async Task Sem_as_duas_opcoes_ou_no_modo_detalhado_o_adiantamento_nao_aparece()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        (await Adiantar(loja, cartao, conta, 100m, "2025-01-15")).DeveSerSucesso();

        Assert.Empty(Antecipados(await LinhasAsync(loja, "ano=2025&mes=1")));                                                   // como sempre
        Assert.Empty(Antecipados(await LinhasAsync(loja, "ano=2025&mes=1&incluirFaturasPagas=true")));                           // só com o incluir
        Assert.Empty(Antecipados(await LinhasAsync(loja, "ano=2025&mes=1&pelaDataDoPagamento=true")));                           // só com o pela
        Assert.Empty(Antecipados(await LinhasAsync(loja, $"ano=2025&mes=1&modo=detalhado{Pela}")));
    }

    [FatoIntegracao]
    public async Task So_entram_os_adiantamentos_do_periodo_pelo_dia_em_que_foram_feitos()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        (await Adiantar(loja, cartao, conta, 10m, "2025-01-31")).DeveSerSucesso();
        (await Adiantar(loja, cartao, conta, 20m, "2025-02-01")).DeveSerSucesso();
        (await Adiantar(loja, cartao, conta, 30m, "2024-12-31")).DeveSerSucesso();

        Assert.Equal([10m], Antecipados(await LinhasAsync(loja, $"ano=2025&mes=1{Pela}")).Select(x => x.GetProperty("valor").GetDecimal()));
        Assert.Equal([20m], Antecipados(await LinhasAsync(loja, $"ano=2025&mes=2{Pela}")).Select(x => x.GetProperty("valor").GetDecimal()));
        Assert.Equal([30m], Antecipados(await LinhasAsync(loja, $"ano=2024&mes=12{Pela}")).Select(x => x.GetProperty("valor").GetDecimal()));
        var intervalo = Antecipados(await LinhasAsync(loja, $"de=2025-01-01&ate=2025-02-28{Pela}"));
        Assert.Equal([10m, 20m], intervalo.Select(x => x.GetProperty("valor").GetDecimal()));   // ordenadas pelo dia
    }

    [FatoIntegracao]
    public async Task Periodo_e_fechado_no_inicio_e_aberto_no_fim_mesmo_para_adiantamentos_gravados_a_meia_noite()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        (await Adiantar(loja, cartao, conta, 11m, "2025-01-15")).DeveSerSucesso();
        (await Adiantar(loja, cartao, conta, 22m, "2025-01-16")).DeveSerSucesso();
        var ids = (await api.AntecipadosDaFaturaNoBancoAsync((await api.FaturasDoCartaoNoBancoAsync(cartao)).Single().Id)).OrderBy(a => a.Valor).Select(a => a.Id).ToList();
        await api.NoBancoAsync(async db =>
        {
            (await db.PagamentosAntecipadosFatura.FindAsync(ids[0]))!.Data = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);    // primeiro instante de janeiro
            (await db.PagamentosAntecipadosFatura.FindAsync(ids[1]))!.Data = new DateTime(2025, 2, 1, 0, 0, 0, DateTimeKind.Utc);    // primeiro instante de fevereiro
            await db.SaveChangesAsync();
        });

        Assert.Equal([11m], Antecipados(await LinhasAsync(loja, $"ano=2025&mes=1{Pela}")).Select(x => x.GetProperty("valor").GetDecimal()));
        Assert.Equal([22m], Antecipados(await LinhasAsync(loja, $"ano=2025&mes=2{Pela}")).Select(x => x.GetProperty("valor").GetDecimal()));
    }

    [FatoIntegracao]
    public async Task Adiantar_e_pagar_o_resto_nao_soma_em_dobro_as_saidas()
    {
        var (loja, conta, cartao) = await CenarioAsync(459.04m);
        (await Adiantar(loja, cartao, conta, 156.04m, "2025-01-15")).DeveSerSucesso();
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fatura/pagamento?ano=2032&mes=1", new { modo = "total", contaBancariaId = conta, dataPagamento = "2025-01-20" })).DeveSerSucesso();

        var linhas = (await LinhasAsync(loja, $"ano=2025&mes=1{Pela}")).Where(x => x.GetProperty("cartaoId").ValueKind != JsonValueKind.Null).ToList();

        Assert.Equal(2, linhas.Count);
        Assert.Equal([156.04m, 303.00m], linhas.OrderBy(x => x.GetProperty("pagoEm").GetDateTime()).Select(x => x.GetProperty("valor").GetDecimal()));
        Assert.Equal(459.04m, linhas.Sum(x => x.GetProperty("valor").GetDecimal()));   // o total da fatura, uma vez só
        Assert.Equal(["cartao_antecipado", "cartao_fatura"], linhas.OrderBy(x => x.GetProperty("pagoEm").GetDateTime()).Select(x => x.GetProperty("origem").GetString()));
    }

    [FatoIntegracao]
    public async Task Fatura_aberta_so_com_adiantamento_mostra_a_linha_do_adiantamento_e_nao_mexe_na_pendente()
    {
        var (loja, conta, cartao) = await CenarioAsync(200m);
        var pendenteAntes = Assert.Single((await LinhasAsync(loja, "ano=2032&mes=1")).Where(x => x.GetProperty("origem").GetString() == "cartao_fatura")).GetRawText();
        (await Adiantar(loja, cartao, conta, 50m, "2025-01-15")).DeveSerSucesso();
        var pendenteDepois = Assert.Single((await LinhasAsync(loja, "ano=2032&mes=1")).Where(x => x.GetProperty("origem").GetString() == "cartao_fatura"));
        var comOpcoes = Assert.Single((await LinhasAsync(loja, $"ano=2032&mes=1{Pela}")).Where(x => x.GetProperty("origem").GetString() == "cartao_fatura"));

        Assert.Equal(("pendente", 150m), (pendenteDepois.GetProperty("status").GetString(), pendenteDepois.GetProperty("valor").GetDecimal()));   // 200 − 50 adiantados, como já era
        Assert.Equal(pendenteDepois.GetRawText(), comOpcoes.GetRawText());                                                                          // as opções não mudam a pendente
        Assert.NotEqual(pendenteAntes, pendenteDepois.GetRawText());                                                                                // (só o adiantamento abateu)
        Assert.Equal([50m], Antecipados(await LinhasAsync(loja, $"ano=2025&mes=1{Pela}")).Select(x => x.GetProperty("valor").GetDecimal()));
    }

    [FatoIntegracao]
    public async Task Adiantamento_e_ordenado_junto_com_as_outras_linhas_pelo_dia()
    {
        var (loja, conta, cartao) = await CenarioAsync(200m);
        (await Adiantar(loja, cartao, conta, 50m, "2025-01-15")).DeveSerSucesso();
        await api.NoBancoAsync(async db =>
        {
            db.LancamentosFinanceiros.Add(new LojaApi.Models.LancamentoFinanceiro { LojaId = loja.Id, ContaBancariaId = conta, Tipo = "pagar", Modo = "avulsa", Descricao = "Antes", Valor = 1m, Vencimento = Meio(2025, 1, 10), Status = "pago", PagoEm = Meio(2025, 1, 10) });
            db.LancamentosFinanceiros.Add(new LojaApi.Models.LancamentoFinanceiro { LojaId = loja.Id, ContaBancariaId = conta, Tipo = "pagar", Modo = "avulsa", Descricao = "Depois", Valor = 1m, Vencimento = Meio(2025, 1, 20), Status = "pago", PagoEm = Meio(2025, 1, 20) });
            await db.SaveChangesAsync();
        });

        var ordem = (await LinhasAsync(loja, $"ano=2025&mes=1{Pela}")).Select(x => x.GetProperty("descricao").GetString());

        Assert.Equal(["Antes", "Adiantamento · Fatura Mercado Pago", "Depois"], ordem);
    }

    [FatoIntegracao]
    public async Task Adiantamento_de_outra_loja_nao_aparece()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        (await Adiantar(loja, cartao, conta, 50m, "2025-01-15")).DeveSerSucesso();
        var outra = await api.NovaLojaAsync();

        Assert.Empty(Antecipados(await LinhasAsync(outra, $"ano=2025&mes=1{Pela}")));
    }
}
