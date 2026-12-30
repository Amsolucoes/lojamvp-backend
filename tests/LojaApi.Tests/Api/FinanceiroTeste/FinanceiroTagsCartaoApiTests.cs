using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Tags (opcionais) também nas compras do cartão: avulsa, parcelada e fixa (com as compras geradas), edição, fatura, balanço detalhado e a lista "já usadas".
[Collection(ColecaoApi.Nome)]
public class FinanceiroTagsCartaoApiTests(ApiFixture api)
{
    private static string[] Tags(JsonElement item) => item.GetProperty("tags").EnumerateArray().Select(t => t.GetString()!).ToArray();

    private static async Task<(int, string)> Erro(Task<Resposta> r) { var x = await r; return (x.Codigo, x.Erro); }

    private async Task<(LojaTeste Loja, Guid Conta, Guid Cartao)> CenarioAsync()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        return (loja, conta, await loja.CartaoPelaApiAsync(conta, diaFechamento: 10, diaVencimento: 15));
    }

    private static object Compra(string descricao = "Mercado", string dataCompra = "2032-03-05", string[]? tags = null, bool incluirTags = true)
    {
        var corpo = new Dictionary<string, object?> { ["descricao"] = descricao, ["valor"] = 50m, ["dataCompra"] = dataCompra };
        if (incluirTags && tags is not null) corpo["tags"] = tags;
        return corpo;
    }

    private static object Edicao(string descricao = "Mercado editado", string dataCompra = "2032-03-05", string[]? tags = null, bool incluirTags = true)
    {
        var corpo = new Dictionary<string, object?> { ["descricao"] = descricao, ["valor"] = 60m, ["dataCompra"] = dataCompra, ["categoriaId"] = null };
        if (incluirTags) corpo["tags"] = tags;
        return corpo;
    }

    private static JsonElement Item(JsonElement fatura, string descricao) =>
        fatura.GetProperty("itens").EnumerateArray().First(i => i.GetProperty("descricao").GetString() == descricao);

    private static async Task<JsonElement> FaturaAsync(LojaTeste loja, Guid cartao, int ano = 2032, int mes = 3) =>
        (await loja.Painel.Get($"{Rota}/cartoes/{cartao}/fatura?ano={ano}&mes={mes}")).Json;

    // ── Criar ────────────────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Compra_avulsa_grava_as_tags_normalizadas_e_a_fatura_devolve()
    {
        var (loja, _, cartao) = await CenarioAsync();

        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos", Compra(tags: [" #Casa ", "MERCADO", "casa", ""]))).DeveSerSucesso();

        var compra = Assert.Single(await api.ComprasDoCartaoNoBancoAsync(cartao));
        Assert.Equal(["casa", "mercado"], compra.Tags);
        Assert.Equal(["casa", "mercado"], Tags(Item(await FaturaAsync(loja, cartao), "Mercado")));
    }

    [FatoIntegracao]
    public async Task Compra_sem_tags_devolve_lista_vazia_e_nunca_nulo_na_fatura()
    {
        var (loja, _, cartao) = await CenarioAsync();
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos", Compra(incluirTags: false))).DeveSerSucesso();

        Assert.Empty(Tags(Item(await FaturaAsync(loja, cartao), "Mercado")));
    }

    [FatoIntegracao]
    public async Task Compra_parcelada_grava_as_tags_em_todas_as_parcelas()
    {
        var (loja, _, cartao) = await CenarioAsync();

        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos/parcelado", new { descricao = "TV", valorParcela = 100m, totalParcelas = 3, dataCompra = "2032-01-05", tags = new[] { "Casa", "eletrônicos" } })).DeveSerSucesso();

        var parcelas = await api.ComprasDoCartaoNoBancoAsync(cartao);
        Assert.Equal(3, parcelas.Count);
        Assert.All(parcelas, p => Assert.Equal(["casa", "eletrônicos"], p.Tags));
    }

    [FatoIntegracao]
    public async Task Fixo_do_cartao_guarda_as_tags_e_as_compras_geradas_herdam()
    {
        var (loja, _, cartao) = await CenarioAsync();

        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fixos", new { descricao = "Netflix", valor = 40m, diaCompra = 5, tags = new[] { "Lazer", "assinatura" } })).DeveSerSucesso();

        var fixo = Assert.Single(await api.FixosDoCartaoNoBancoAsync(cartao));
        Assert.Equal(["lazer", "assinatura"], fixo.Tags);
        var geradas = (await api.ComprasDoCartaoNoBancoAsync(cartao)).Where(c => c.CartaoFixoId == fixo.Id).ToList();
        Assert.NotEmpty(geradas);
        Assert.All(geradas, c => Assert.Equal(["lazer", "assinatura"], c.Tags));
    }

    [FatoIntegracao]
    public async Task Tags_demais_ou_longas_devolvem_400_e_nada_e_gravado()
    {
        var (loja, _, cartao) = await CenarioAsync();
        var onze = Enumerable.Range(1, 11).Select(i => $"t{i}").ToArray();
        var longa = new[] { new string('x', 31) };

        Assert.Equal((400, "Use no máximo 10 tags por lançamento."), await Erro(loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos", Compra(tags: onze))));
        Assert.Equal((400, "Cada tag pode ter até 30 caracteres."), await Erro(loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos", Compra(tags: longa))));
        Assert.Equal((400, "Use no máximo 10 tags por lançamento."), await Erro(loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos/parcelado", new { descricao = "x", valorParcela = 10m, totalParcelas = 3, dataCompra = "2032-01-05", tags = onze })));
        Assert.Equal((400, "Cada tag pode ter até 30 caracteres."), await Erro(loja.Painel.Post($"{Rota}/cartoes/{cartao}/fixos", new { descricao = "x", valor = 10m, diaCompra = 5, tags = longa })));

        Assert.Empty(await api.ComprasDoCartaoNoBancoAsync(cartao));
        Assert.Empty(await api.FixosDoCartaoNoBancoAsync(cartao));
    }

    // ── Editar (PUT cartoes/lancamentos/{id}?modo=unica|todas) ───────────────

    [FatoIntegracao]
    public async Task Editar_unica_ausente_mantem_vazio_limpa_e_valor_grava_normalizado()
    {
        var (loja, _, cartao) = await CenarioAsync();
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos", Compra(tags: ["casa"]))).DeveSerSucesso();
        var id = Assert.Single(await api.ComprasDoCartaoNoBancoAsync(cartao)).Id;

        async Task<string[]> TagsAsync() => Assert.Single(await api.ComprasDoCartaoNoBancoAsync(cartao)).Tags;

        (await loja.Painel.Put($"{Rota}/cartoes/lancamentos/{id}?modo=unica", Edicao(incluirTags: false))).DeveSerSucesso();
        Assert.Equal(["casa"], await TagsAsync());                                         // ausente: não mexe

        (await loja.Painel.Put($"{Rota}/cartoes/lancamentos/{id}?modo=unica", Edicao(tags: null))).DeveSerSucesso();
        Assert.Equal(["casa"], await TagsAsync());                                         // null: também é ausente

        (await loja.Painel.Put($"{Rota}/cartoes/lancamentos/{id}?modo=unica", Edicao(tags: [" #Lazer", "VIAGEM", "lazer"]))).DeveSerSucesso();
        Assert.Equal(["lazer", "viagem"], await TagsAsync());                              // valor: normaliza

        (await loja.Painel.Put($"{Rota}/cartoes/lancamentos/{id}?modo=unica", Edicao(tags: []))).DeveSerSucesso();
        Assert.Empty(await TagsAsync());                                                   // []: limpa
    }

    [FatoIntegracao]
    public async Task Editar_com_tags_invalidas_devolve_400_e_nao_altera_nada()
    {
        var (loja, _, cartao) = await CenarioAsync();
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos", Compra(tags: ["casa"]))).DeveSerSucesso();
        var id = Assert.Single(await api.ComprasDoCartaoNoBancoAsync(cartao)).Id;

        var r = await loja.Painel.Put($"{Rota}/cartoes/lancamentos/{id}?modo=unica", Edicao("Não deve gravar", tags: Enumerable.Range(1, 11).Select(i => $"t{i}").ToArray()));

        Assert.Equal((400, "Use no máximo 10 tags por lançamento."), (r.Codigo, r.Erro));
        var compra = Assert.Single(await api.ComprasDoCartaoNoBancoAsync(cartao));
        Assert.Equal(["casa"], compra.Tags);
        Assert.Equal("Mercado", compra.Descricao);
    }

    [FatoIntegracao]
    public async Task Editar_parcelada_em_todas_muda_as_tags_do_grupo_menos_das_faturas_ja_pagas()
    {
        var (loja, _, cartao) = await CenarioAsync();
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos/parcelado", new { descricao = "TV", valorParcela = 100m, totalParcelas = 3, dataCompra = "2032-01-05", tags = new[] { "casa" } })).DeveSerSucesso();
        var compras = await api.ComprasDoCartaoNoBancoAsync(cartao);
        await api.FaturaPagaDoMesNoBancoAsync(loja.Id, cartao, 2032, 1);        // a fatura da 1ª parcela já foi paga

        (await loja.Painel.Put($"{Rota}/cartoes/lancamentos/{compras[1].Id}?modo=todas", Edicao("TV", "2032-02-05", ["eletrônicos"]))).DeveSerSucesso();

        var depois = await api.ComprasDoCartaoNoBancoAsync(cartao);
        Assert.Equal(["casa"], depois[0].Tags);                                   // parcela de fatura paga: não mexe
        Assert.Equal(["eletrônicos"], depois[1].Tags);
        Assert.Equal(["eletrônicos"], depois[2].Tags);
    }

    [FatoIntegracao]
    public async Task Editar_compra_de_fixo_em_todas_muda_o_fixo_e_regera_as_futuras_e_ausente_nao_mexe()
    {
        var (loja, _, cartao) = await CenarioAsync();
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/fixos", new { descricao = "Netflix", valor = 40m, diaCompra = 5, tags = new[] { "lazer" } })).DeveSerSucesso();
        var fixo = Assert.Single(await api.FixosDoCartaoNoBancoAsync(cartao));
        // O "todas" apaga e regera as compras futuras do fixo (ids novos): a cada edição lê-se de novo uma compra do fixo
        async Task<(Guid Id, string Data)> UmaCompraAsync()
        {
            var c = (await api.ComprasDoCartaoNoBancoAsync(cartao)).First(x => x.CartaoFixoId == fixo.Id);
            return (c.Id, c.DataCompra.ToString("yyyy-MM-dd"));
        }

        var (id1, data1) = await UmaCompraAsync();
        (await loja.Painel.Put($"{Rota}/cartoes/lancamentos/{id1}?modo=todas", Edicao("Netflix", data1, incluirTags: false))).DeveSerSucesso();
        Assert.Equal(["lazer"], Assert.Single(await api.FixosDoCartaoNoBancoAsync(cartao)).Tags);                      // ausente: não mexe

        var (id2, data2) = await UmaCompraAsync();
        (await loja.Painel.Put($"{Rota}/cartoes/lancamentos/{id2}?modo=todas", Edicao("Netflix", data2, ["streaming"]))).DeveSerSucesso();

        Assert.Equal(["streaming"], Assert.Single(await api.FixosDoCartaoNoBancoAsync(cartao)).Tags);
        var futuras = (await api.ComprasDoCartaoNoBancoAsync(cartao)).Where(c => c.CartaoFixoId == fixo.Id && c.DataCompra >= DateTime.UtcNow.Date).ToList();
        Assert.NotEmpty(futuras);
        Assert.All(futuras, c => Assert.Equal(["streaming"], c.Tags));

        var (id3, data3) = await UmaCompraAsync();
        (await loja.Painel.Put($"{Rota}/cartoes/lancamentos/{id3}?modo=todas", Edicao("Netflix", data3, []))).DeveSerSucesso();
        Assert.Empty(Assert.Single(await api.FixosDoCartaoNoBancoAsync(cartao)).Tags);                                  // []: limpa o fixo
    }

    // ── Balanço detalhado ────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Balanco_detalhe_traz_tags_nos_itens_das_compras_do_cartao_e_dos_avulsos_e_lista_vazia_nos_demais()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        var categoria = (await loja.Painel.Post($"{Rota}/categorias", new { nome = "Casa", tipo = "pagar" })).Json.GetProperty("id").GetGuid();
        (await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos", new { descricao = "Feira", valor = 120m, dataCompra = "2024-03-03", categoriaId = categoria, tags = new[] { "Mercado" } })).DeveSerSucesso();
        (await loja.Painel.Post($"{Rota}/lancamentos/avulso", new { contaBancariaId = conta, tipo = "pagar", descricao = "Aluguel", categoriaId = categoria, valor = 500m, vencimento = "2024-03-10", jaPago = false, tags = new[] { "Casa" } })).DeveSerSucesso();

        var desmembrado = (await loja.Painel.Get($"{Rota}/balanco-detalhe?ano=2024&mes=3&categoria=Casa&desmembrar=true")).Json.GetProperty("itens").EnumerateArray().ToList();
        var fatura = (await loja.Painel.Get($"{Rota}/balanco-detalhe?ano=2024&mes=3&categoria=Cart%C3%A3o%20de%20Cr%C3%A9dito")).Json.GetProperty("itens").EnumerateArray().ToList();

        Assert.Equal(["casa"], Tags(desmembrado.Single(i => i.GetProperty("descricao").GetString() == "Aluguel")));
        Assert.Equal(["mercado"], Tags(desmembrado.Single(i => i.GetProperty("descricao").GetString() == "Feira")));
        Assert.All(fatura, i => Assert.Empty(Tags(i)));              // a linha agrupada da fatura não tem tags: lista vazia, nunca nulo
        Assert.NotEmpty(fatura);
    }

    // ── GET /api/financeiro/tags ─────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Tags_ja_usadas_contam_tambem_as_compras_do_cartao_e_so_da_propria_loja()
    {
        var (loja, conta, cartao) = await CenarioAsync();
        var (outra, _, cartaoDaOutra) = await CenarioAsync();
        await loja.Painel.Post($"{Rota}/lancamentos/avulso", new { contaBancariaId = conta, tipo = "pagar", descricao = "a", valor = 10m, vencimento = "2032-03-10", tags = new[] { "casa" } });
        await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos", Compra("b", tags: ["casa", "mercado"]));
        await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos", Compra("c", tags: ["mercado"]));
        await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos", Compra("d", tags: ["mercado"]));
        await loja.Painel.Post($"{Rota}/cartoes/{cartao}/lancamentos/parcelado", new { descricao = "e", valorParcela = 10m, totalParcelas = 2, dataCompra = "2032-01-05", tags = new[] { "lazer" } });
        await outra.Painel.Post($"{Rota}/cartoes/{cartaoDaOutra}/lancamentos", Compra("x", tags: ["segredo-da-outra"]));

        var r = await loja.Painel.Get($"{Rota}/tags");

        // mercado 3 (compras de cartão), casa 2 (avulso + compra), lazer 2 (duas parcelas): empate entre casa e lazer por ordem alfabética
        Assert.Equal(["mercado", "casa", "lazer"], r.Json.EnumerateArray().Select(x => x.GetString()));
        Assert.DoesNotContain("segredo-da-outra", r.Corpo);
    }

    [FatoIntegracao]
    public async Task Isolamento_entre_lojas_editar_compra_de_outra_loja_devolve_404_e_nao_muda()
    {
        var (a, _, cartaoA) = await CenarioAsync();
        var (b, _, _) = await CenarioAsync();
        (await a.Painel.Post($"{Rota}/cartoes/{cartaoA}/lancamentos", Compra(tags: ["da-a"]))).DeveSerSucesso();
        var id = Assert.Single(await api.ComprasDoCartaoNoBancoAsync(cartaoA)).Id;

        Assert.Equal(404, (await b.Painel.Put($"{Rota}/cartoes/lancamentos/{id}?modo=unica", Edicao(tags: ["invasor"]))).Codigo);

        Assert.Equal(["da-a"], Assert.Single(await api.ComprasDoCartaoNoBancoAsync(cartaoA)).Tags);
    }
}
