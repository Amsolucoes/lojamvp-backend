using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Tags (opcionais) nos lançamentos: avulso, parcelado e fixo (com as ocorrências geradas), edição nos 3 modos, leitura e a lista "já usadas".
[Collection(ColecaoApi.Nome)]
public class FinanceiroTagsApiTests(ApiFixture api)
{
    private static string[] Tags(JsonElement linha) => linha.GetProperty("tags").EnumerateArray().Select(t => t.GetString()!).ToArray();

    private static async Task<(int, string)> Erro(Task<Resposta> r) { var x = await r; return (x.Codigo, x.Erro); }

    // Corpo do avulso; "tags" só vai quando informado (incluirTags: false = o campo nem é enviado)
    private static object Avulso(Guid conta, string tipo = "pagar", string[]? tags = null, bool incluirTags = true, string vencimento = "2032-03-10", string descricao = "Luz")
    {
        var corpo = new Dictionary<string, object?> { ["contaBancariaId"] = conta, ["tipo"] = tipo, ["descricao"] = descricao, ["valor"] = 80m, ["vencimento"] = vencimento, ["jaPago"] = false };
        if (incluirTags && tags is not null) corpo["tags"] = tags;
        return corpo;
    }

    private async Task<string[]> TagsNoBancoAsync(Guid id) =>
        await api.NoBancoAsync(async db => (await db.LancamentosFinanceiros.AsNoTracking().FirstAsync(l => l.Id == id)).Tags);

    private static object Edicao(Guid conta, string descricao = "Luz editada", decimal valor = 90m, string vencimento = "2032-03-10", string[]? tags = null, bool incluirTags = true)
    {
        var corpo = new Dictionary<string, object?> { ["descricao"] = descricao, ["categoriaId"] = null, ["contaBancariaId"] = conta, ["valor"] = valor, ["vencimento"] = vencimento, ["observacao"] = null };
        if (incluirTags) corpo["tags"] = tags;
        return corpo;
    }

    private static JsonElement Linha(JsonElement lista, Guid id) => lista.EnumerateArray().First(x => x.GetProperty("id").GetGuid() == id);

    private static async Task<JsonElement> PagarDoMesAsync(LojaTeste loja, int ano = 2032, int mes = 3) =>
        (await loja.Painel.Get($"{Rota}/pagar-unificado?ano={ano}&mes={mes}")).Json;

    // ── Criar: avulso ────────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Avulso_grava_as_tags_normalizadas_e_pagar_unificado_devolve()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();

        var r = await loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, tags: [" #Casa ", "TRABALHO", "casa", ""]));

        r.DeveSerSucesso();
        var id = r.Json.GetProperty("id").GetGuid();
        Assert.Equal(["casa", "trabalho"], await TagsNoBancoAsync(id));
        Assert.Equal(["casa", "trabalho"], Tags(Linha(await PagarDoMesAsync(loja), id)));
    }

    [FatoIntegracao]
    public async Task Sem_tags_a_linha_devolve_lista_vazia_e_nunca_nulo_em_todas_as_leituras()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var pagar = (await loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, incluirTags: false))).Json.GetProperty("id").GetGuid();
        var receber = (await loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, "receber", incluirTags: false))).Json.GetProperty("id").GetGuid();

        Assert.Empty(Tags(Linha(await PagarDoMesAsync(loja), pagar)));
        Assert.Empty(Tags(Linha((await loja.Painel.Get($"{Rota}/receber-unificado")).Json, receber)));
        Assert.Empty(Tags(Linha((await loja.Painel.Get($"{Rota}/lancamentos?tipo=pagar&ano=2032&mes=3")).Json, pagar)));
    }

    [FatoIntegracao]
    public async Task Receita_com_tags_aparece_em_receber_unificado_e_na_lista_de_lancamentos()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var id = (await loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, "receber", ["Freela", "extra"]))).Json.GetProperty("id").GetGuid();

        Assert.Equal(["freela", "extra"], Tags(Linha((await loja.Painel.Get($"{Rota}/receber-unificado")).Json, id)));
        Assert.Equal(["freela", "extra"], Tags(Linha((await loja.Painel.Get($"{Rota}/lancamentos?tipo=receber&ano=2032&mes=3")).Json, id)));
    }

    // ── Criar: parcelado e fixo ──────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Parcelado_grava_as_tags_em_todas_as_parcelas()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();

        var r = await loja.Painel.Post($"{Rota}/lancamentos/parcelado", new { contaBancariaId = conta, tipo = "pagar", descricao = "Sofá", valorParcela = 100m, totalParcelas = 3, primeiroVencimento = "2032-01-15", tags = new[] { "Casa", "móveis" } });

        r.DeveSerSucesso();
        var parcelas = await api.GrupoNoBancoAsync(r.Json.GetProperty("grupoParcelamentoId").GetGuid());
        Assert.Equal(3, parcelas.Count);
        Assert.All(parcelas, p => Assert.Equal(["casa", "móveis"], p.Tags));
    }

    [FatoIntegracao]
    public async Task Fixo_guarda_as_tags_e_as_ocorrencias_geradas_herdam()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();

        (await loja.Painel.Post($"{Rota}/fixos", new { contaBancariaId = conta, tipo = "pagar", descricao = "Internet", valor = 100m, diaVencimento = 5, tags = new[] { "Casa", "contas" } })).DeveSerSucesso();

        var fixo = Assert.Single(await api.FixosNoBancoAsync(loja.Id));
        Assert.Equal(["casa", "contas"], fixo.Tags);
        var ocorrencias = (await api.LancamentosDaLojaNoBancoAsync(loja.Id)).Where(l => l.LancamentoFixoId == fixo.Id).ToList();
        Assert.NotEmpty(ocorrencias);
        Assert.All(ocorrencias, o => Assert.Equal(["casa", "contas"], o.Tags));
    }

    [FatoIntegracao]
    public async Task Atualizar_o_fixo_pelo_cadastro_do_fixo_muda_as_tags_das_ocorrencias_futuras_e_ausente_nao_mexe()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        (await loja.Painel.Post($"{Rota}/fixos", new { contaBancariaId = conta, tipo = "pagar", descricao = "Internet", valor = 100m, diaVencimento = 5, tags = new[] { "casa" } })).DeveSerSucesso();
        var fixo = Assert.Single(await api.FixosNoBancoAsync(loja.Id));

        (await loja.Painel.Put($"{Rota}/fixos/{fixo.Id}", new { contaBancariaId = conta, tipo = "pagar", descricao = "Internet", valor = 100m, diaVencimento = 5 })).DeveSerSucesso();   // sem o campo
        Assert.Equal(["casa"], Assert.Single(await api.FixosNoBancoAsync(loja.Id)).Tags);

        (await loja.Painel.Put($"{Rota}/fixos/{fixo.Id}", new { contaBancariaId = conta, tipo = "pagar", descricao = "Internet", valor = 100m, diaVencimento = 5, tags = new[] { "Trabalho" } })).DeveSerSucesso();
        Assert.Equal(["trabalho"], Assert.Single(await api.FixosNoBancoAsync(loja.Id)).Tags);
        var futuras = (await api.LancamentosDaLojaNoBancoAsync(loja.Id)).Where(l => l.LancamentoFixoId == fixo.Id && l.Status == "pendente" && l.Vencimento >= DateTime.UtcNow.Date).ToList();   // o PUT do fixo regera só as futuras
        Assert.NotEmpty(futuras);
        Assert.All(futuras, o => Assert.Equal(["trabalho"], o.Tags));
    }

    // ── Validação na criação ─────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Tags_demais_ou_longas_devolvem_400_e_nada_e_gravado()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var onze = Enumerable.Range(1, 11).Select(i => $"t{i}").ToArray();
        var longa = new[] { new string('x', 31) };

        Assert.Equal((400, "Use no máximo 10 tags por lançamento."), await Erro(loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, tags: onze))));
        Assert.Equal((400, "Cada tag pode ter até 30 caracteres."), await Erro(loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, tags: longa))));
        Assert.Equal((400, "Use no máximo 10 tags por lançamento."), await Erro(loja.Painel.Post($"{Rota}/lancamentos/parcelado", new { contaBancariaId = conta, tipo = "pagar", descricao = "x", valorParcela = 10m, totalParcelas = 3, primeiroVencimento = "2032-01-15", tags = onze })));
        Assert.Equal((400, "Cada tag pode ter até 30 caracteres."), await Erro(loja.Painel.Post($"{Rota}/fixos", new { contaBancariaId = conta, tipo = "pagar", descricao = "x", valor = 10m, diaVencimento = 5, tags = longa })));

        Assert.Empty(await api.LancamentosDaLojaNoBancoAsync(loja.Id));
        Assert.Empty(await api.FixosNoBancoAsync(loja.Id));
    }

    // ── Editar (PUT lancamentos/{id}?modo=...) ───────────────────────────────

    [FatoIntegracao]
    public async Task Editar_unica_ausente_mantem_vazio_limpa_e_valor_grava_normalizado()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var id = (await loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, tags: ["casa"]))).Json.GetProperty("id").GetGuid();

        (await loja.Painel.Put($"{Rota}/lancamentos/{id}?modo=unica", Edicao(conta, incluirTags: false))).DeveSerSucesso();
        Assert.Equal(["casa"], await TagsNoBancoAsync(id));                              // ausente: não mexe

        (await loja.Painel.Put($"{Rota}/lancamentos/{id}?modo=unica", Edicao(conta, tags: null))).DeveSerSucesso();
        Assert.Equal(["casa"], await TagsNoBancoAsync(id));                              // null: também é ausente

        (await loja.Painel.Put($"{Rota}/lancamentos/{id}?modo=unica", Edicao(conta, tags: [" #Lazer", "VIAGEM", "lazer"]))).DeveSerSucesso();
        Assert.Equal(["lazer", "viagem"], await TagsNoBancoAsync(id));                   // valor: grava normalizado

        (await loja.Painel.Put($"{Rota}/lancamentos/{id}?modo=unica", Edicao(conta, tags: []))).DeveSerSucesso();
        Assert.Empty(await TagsNoBancoAsync(id));                                        // []: limpa
    }

    [FatoIntegracao]
    public async Task Editar_com_tags_invalidas_devolve_400_e_nao_altera_nada()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var id = (await loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, tags: ["casa"]))).Json.GetProperty("id").GetGuid();

        var r = await loja.Painel.Put($"{Rota}/lancamentos/{id}?modo=unica", Edicao(conta, descricao: "Não deve gravar", tags: Enumerable.Range(1, 11).Select(i => $"t{i}").ToArray()));

        Assert.Equal((400, "Use no máximo 10 tags por lançamento."), (r.Codigo, r.Erro));
        Assert.Equal(["casa"], await TagsNoBancoAsync(id));
        Assert.Equal("Luz", (await api.LancamentoNoBancoPorIdAsync(id)).Descricao);
    }

    [FatoIntegracao]
    public async Task Editar_parcelada_em_futuras_e_todas_aplica_as_tags_nas_pendentes_e_na_linha_editada()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var grupo = (await loja.Painel.Post($"{Rota}/lancamentos/parcelado", new { contaBancariaId = conta, tipo = "pagar", descricao = "Sofá", valorParcela = 100m, totalParcelas = 4, primeiroVencimento = "2032-01-15", tags = new[] { "casa" } })).Json.GetProperty("grupoParcelamentoId").GetGuid();
        var parcelas = await api.GrupoNoBancoAsync(grupo);
        (await loja.Painel.Post($"{Rota}/lancamentos/pagar-lote", new { ids = new[] { parcelas[0].Id, parcelas[1].Id }, forma = "conta", contaBancariaId = conta })).DeveSerSucesso();

        (await loja.Painel.Put($"{Rota}/lancamentos/{parcelas[2].Id}?modo=futuras", Edicao(conta, "Sofá", 100m, "2032-03-15", ["móveis", "Casa"]))).DeveSerSucesso();

        var depois = await api.GrupoNoBancoAsync(grupo);
        Assert.Equal([["casa"], ["casa"], ["móveis", "casa"], ["móveis", "casa"]], depois.Select(p => p.Tags));   // as pagas anteriores ficam; a editada e a seguinte mudam

        (await loja.Painel.Put($"{Rota}/lancamentos/{parcelas[0].Id}?modo=todas", Edicao(conta, "Sofá", 100m, "2032-01-15", ["quitada"]))).DeveSerSucesso();

        var final = await api.GrupoNoBancoAsync(grupo);
        Assert.Equal(["quitada"], final[0].Tags);                       // a linha editada (paga) recebe as tags
        Assert.Equal(["quitada"], final[2].Tags);                       // as pendentes também
        Assert.Equal(["quitada"], final[3].Tags);
        Assert.Equal(["casa"], final[1].Tags);                          // a outra paga não é tocada
    }

    [FatoIntegracao]
    public async Task Editar_ocorrencia_de_fixo_em_todas_muda_o_fixo_e_regera_as_futuras_com_as_novas_tags_e_ausente_nao_mexe()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        (await loja.Painel.Post($"{Rota}/fixos", new { contaBancariaId = conta, tipo = "pagar", descricao = "Internet", valor = 100m, diaVencimento = 5, tags = new[] { "casa" } })).DeveSerSucesso();
        var fixo = Assert.Single(await api.FixosNoBancoAsync(loja.Id));
        // "todas" apaga e regera as ocorrências futuras (ids novos): a ocorrência é lida de novo antes de cada edição (nos primeiros dias do mês a do dia 5 ainda é futura)
        async Task<LojaApi.Models.LancamentoFinanceiro> Ocorrencia() => (await api.LancamentosDaLojaNoBancoAsync(loja.Id)).OrderBy(l => l.Vencimento).First(l => l.LancamentoFixoId == fixo.Id);
        var ocorrencia = await Ocorrencia();
        var vencimento = ocorrencia.Vencimento.ToString("yyyy-MM-dd");

        (await loja.Painel.Put($"{Rota}/lancamentos/{ocorrencia.Id}?modo=todas", Edicao(conta, "Internet", 100m, vencimento, incluirTags: false))).DeveSerSucesso();
        Assert.Equal(["casa"], Assert.Single(await api.FixosNoBancoAsync(loja.Id)).Tags);                        // ausente: não mexe

        (await loja.Painel.Put($"{Rota}/lancamentos/{(await Ocorrencia()).Id}?modo=todas", Edicao(conta, "Internet", 100m, vencimento, ["Trabalho"]))).DeveSerSucesso();

        Assert.Equal(["trabalho"], Assert.Single(await api.FixosNoBancoAsync(loja.Id)).Tags);
        var todas = (await api.LancamentosDaLojaNoBancoAsync(loja.Id)).Where(l => l.LancamentoFixoId == fixo.Id).ToList();
        Assert.NotEmpty(todas);
        Assert.All(todas, o => Assert.Equal(["trabalho"], o.Tags));

        var primeira = todas.OrderBy(l => l.Vencimento).First();
        (await loja.Painel.Put($"{Rota}/lancamentos/{primeira.Id}?modo=futuras", Edicao(conta, "Internet", 100m, primeira.Vencimento.ToString("yyyy-MM-dd"), []))).DeveSerSucesso();
        Assert.Empty(Assert.Single(await api.FixosNoBancoAsync(loja.Id)).Tags);                                  // []: limpa o fixo e as pendentes
        Assert.All((await api.LancamentosDaLojaNoBancoAsync(loja.Id)).Where(l => l.LancamentoFixoId == fixo.Id && l.Status == "pendente"), o => Assert.Empty(o.Tags));
    }

    [FatoIntegracao]
    public async Task Aumentar_o_total_de_parcelas_herda_as_tags_da_ultima()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var grupo = (await loja.Painel.Post($"{Rota}/lancamentos/parcelado", new { contaBancariaId = conta, tipo = "pagar", descricao = "Sofá", valorParcela = 100m, totalParcelas = 2, primeiroVencimento = "2032-01-15", tags = new[] { "casa" } })).Json.GetProperty("grupoParcelamentoId").GetGuid();
        var primeira = (await api.GrupoNoBancoAsync(grupo))[0];

        (await loja.Painel.Post($"{Rota}/lancamentos/{primeira.Id}/parcelas/total", new { total = 4 })).DeveSerSucesso();

        var parcelas = await api.GrupoNoBancoAsync(grupo);
        Assert.Equal(4, parcelas.Count);
        Assert.All(parcelas, p => Assert.Equal(["casa"], p.Tags));
    }

    // ── GET /api/financeiro/tags ─────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Tags_ja_usadas_vem_distintas_com_as_mais_usadas_primeiro()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        await loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, tags: ["casa", "trabalho"], descricao: "a"));
        await loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, tags: ["casa"], descricao: "b"));
        await loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, "receber", ["casa", "freela"], descricao: "c"));
        await loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, tags: ["trabalho"], descricao: "d"));
        await loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, tags: ["lazer"], descricao: "e"));

        var r = await loja.Painel.Get($"{Rota}/tags");

        Assert.Equal(200, r.Codigo);
        Assert.Equal(["casa", "trabalho", "freela", "lazer"], r.Json.EnumerateArray().Select(x => x.GetString()));   // casa 3, trabalho 2, empate por ordem alfabética
    }

    [FatoIntegracao]
    public async Task Tags_ja_usadas_sem_nenhuma_devolve_lista_vazia_e_limita_a_30()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        Assert.Empty((await loja.Painel.Get($"{Rota}/tags")).Json.EnumerateArray());

        for (var i = 0; i < 4; i++)
            await loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, tags: Enumerable.Range(i * 10, 10).Select(n => $"tag{n:00}").ToArray(), descricao: $"l{i}"));   // 40 tags distintas

        var tags = (await loja.Painel.Get($"{Rota}/tags")).Json.EnumerateArray().Select(x => x.GetString()).ToList();

        Assert.Equal(30, tags.Count);
        Assert.Equal(tags.Distinct().Count(), tags.Count);
    }

    [FatoIntegracao]
    public async Task Tags_isolamento_entre_lojas_na_lista_e_na_edicao()
    {
        var a = await api.NovaLojaAsync();
        var b = await api.NovaLojaAsync();
        var contaA = await a.ContaPelaApiAsync();
        var contaB = await b.ContaPelaApiAsync();
        var idA = (await a.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(contaA, tags: ["segredo-da-a"]))).Json.GetProperty("id").GetGuid();
        await b.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(contaB, tags: ["da-b"]));

        var tagsDeB = await b.Painel.Get($"{Rota}/tags");

        Assert.Equal(["da-b"], tagsDeB.Json.EnumerateArray().Select(x => x.GetString()));
        Assert.DoesNotContain("segredo-da-a", tagsDeB.Corpo);
        Assert.Equal(404, (await b.Painel.Put($"{Rota}/lancamentos/{idA}?modo=unica", Edicao(contaB, tags: ["invasor"]))).Codigo);
        Assert.Equal(["segredo-da-a"], await TagsNoBancoAsync(idA));
        var nova = (await b.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(contaB, descricao: "nova"))).Json.GetProperty("id").GetGuid();
        Assert.Empty(Tags(Linha(await PagarDoMesAsync(b), nova)));
    }

    [FatoIntegracao]
    public async Task Tags_exige_login()
    {
        var loja = await api.NovaLojaAsync();

        Assert.Equal(401, (await loja.Site.Get($"{Rota}/tags")).Codigo);
    }
}
