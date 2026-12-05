using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using static LojaApi.Tests.Suporte.CenariosProdutos;

namespace LojaApi.Tests.Api.ProdutosTeste;

// Kit promocional no cadastro: produto de tipo "kit" com componentes e quantidades, estoque virtual, preço fixo e proteção dos itens do kit.
[Collection(ColecaoApi.Nome)]
public class ProdutosKitApiTests(ApiFixture api)
{
    private Task<LojaTeste> NovaAsync() => api.NovaLojaDeServicosAsync();

    private static async Task<(int, string)> Erro(Task<Resposta> r) { var x = await r; return (x.Codigo, x.Erro); }

    private static decimal Num(JsonElement e, string campo) => e.GetProperty(campo).GetDecimal();

    // ── Criar ────────────────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Criar_kit_devolve_componentes_estoque_virtual_soma_dos_precos_e_custo_dos_itens()
    {
        var loja = await NovaAsync();
        var brinco = await loja.ProdutoPelaApiAsync("Brinco", estoque: 10m, custo: 4m, venda: 30m);
        var colar = await loja.ProdutoPelaApiAsync("Colar", estoque: 3m, custo: 10m, venda: 60m);

        // o estoque e o custo enviados para o kit são ignorados: o kit não tem estoque próprio e o custo vem dos itens
        var r = await loja.Painel.Post(Rota, CorpoKit("Kit Verão", 100m, [ComponenteKit(brinco, 2m), ComponenteKit(colar)], codigo: "KIT1", estoque: 50m));

        Assert.Equal(201, r.Codigo);
        var j = r.Json;
        var id = j.GetProperty("id").GetGuid();
        Assert.Equal(("Kit Verão", "kit", 100m, "KIT1"), (j.GetProperty("nome").GetString(), j.GetProperty("tipoVenda").GetString(), Num(j, "precoVenda"), j.GetProperty("codigoBarras").GetString()));
        Assert.Equal((3m, 18m, 120m), (Num(j, "estoque"), Num(j, "precoCusto"), Num(j, "somaPrecosComponentes")));   // colar limita: 3 kits
        var itens = j.GetProperty("componentes").EnumerateArray().ToList();
        Assert.Equal([brinco, colar], itens.Select(c => c.GetProperty("produtoId").GetGuid()));
        Assert.Equal(("Brinco", 2m, 30m, 10m), (itens[0].GetProperty("nome").GetString(), Num(itens[0], "quantidade"), Num(itens[0], "precoVenda"), Num(itens[0], "estoque")));
        Assert.Equal(("Colar", 1m, 60m, 3m), (itens[1].GetProperty("nome").GetString(), Num(itens[1], "quantidade"), Num(itens[1], "precoVenda"), Num(itens[1], "estoque")));

        var noBanco = await api.ProdutoDaLojaNoBancoAsync(id);
        Assert.Equal((0m, 18m, loja.Id), (noBanco.Estoque, noBanco.PrecoCusto, noBanco.LojaId));
        Assert.Empty(await api.MovimentosDoProdutoNoBancoAsync(id));                      // sem "Estoque inicial": o kit não tem estoque próprio
        Assert.Equal([(brinco, 2m), (colar, 1m)], (await api.ComponentesDoKitNoBancoAsync(id)).Select(k => (k.ComponenteId, k.Quantidade)));
    }

    [FatoIntegracao]
    public async Task Criar_kit_aceita_o_mesmo_produto_em_duas_linhas()
    {
        var loja = await NovaAsync();
        var brinco = await loja.ProdutoPelaApiAsync("Brinco", estoque: 9m, venda: 30m);
        var anel = await loja.ProdutoPelaApiAsync("Anel", estoque: 100m, venda: 20m);

        var r = await loja.Painel.Post(Rota, CorpoKit("Kit", 90m, [ComponenteKit(brinco, 2m), ComponenteKit(anel), ComponenteKit(brinco)]));

        Assert.Equal(201, r.Codigo);
        Assert.Equal(3, r.Json.GetProperty("componentes").GetArrayLength());
        Assert.Equal(3m, Num(r.Json, "estoque"));                                         // brinco: 9 ÷ (2+1) = 3
        Assert.Equal(110m, Num(r.Json, "somaPrecosComponentes"));                         // 3×30 + 20
    }

    [FatoIntegracao]
    public async Task Criar_kit_valida_a_composicao_sem_gravar_nada()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("A", estoque: 5m);
        var b = await loja.ProdutoPelaApiAsync("B", estoque: 5m);
        var comGrade = await loja.ProdutoPelaApiAsync("Camiseta", estoque: 0m);
        await loja.VariacaoPelaApiAsync(comGrade, estoque: 4);
        var inativo = await loja.ProdutoPelaApiAsync("Velho", estoque: 5m, ativo: false);
        var outroKit = await loja.KitPelaApiAsync("Combo", 50m, (a, 1m), (b, 1m));
        var outraLoja = await NovaAsync();
        var deOutraLoja = await outraLoja.ProdutoPelaApiAsync("Alheio", estoque: 5m);
        Task<(int, string)> Tenta(params object[]? componentes) => Erro(loja.Painel.Post(Rota, CorpoKit("Kit Novo", 80m, componentes)));

        Assert.Equal((400, "O kit precisa ter pelo menos 2 itens."), await Tenta());
        Assert.Equal((400, "O kit precisa ter pelo menos 2 itens."), await Tenta([]));
        Assert.Equal((400, "O kit precisa ter pelo menos 2 itens."), await Tenta(ComponenteKit(a, 5m)));
        Assert.Equal((400, "A quantidade de cada item do kit deve ser um número inteiro maior que zero."), await Tenta(ComponenteKit(a), ComponenteKit(b, 0m)));
        Assert.Equal((400, "A quantidade de cada item do kit deve ser um número inteiro maior que zero."), await Tenta(ComponenteKit(a), ComponenteKit(b, 1.5m)));
        Assert.Equal((400, "Produto do kit não encontrado."), await Tenta(ComponenteKit(a), ComponenteKit(Guid.NewGuid())));
        Assert.Equal((400, "Produto do kit não encontrado."), await Tenta(ComponenteKit(a), ComponenteKit(deOutraLoja)));       // só produtos desta loja
        Assert.Equal((400, "'Combo' é um kit e não pode ser item de outro kit."), await Tenta(ComponenteKit(a), ComponenteKit(outroKit)));
        Assert.Equal((400, "'Camiseta' tem variações (tamanho/cor) e não pode ser item de um kit."), await Tenta(ComponenteKit(a), ComponenteKit(comGrade)));
        Assert.Equal((400, "'Velho' está inativo e não pode ser item de um kit."), await Tenta(ComponenteKit(a), ComponenteKit(inativo)));

        Assert.Single(await api.NoBancoAsync(db => db.Produtos.Where(p => p.LojaId == loja.Id && p.Nome == "Combo").ToListAsync()));
        Assert.Empty(await api.NoBancoAsync(db => db.Produtos.Where(p => p.LojaId == loja.Id && p.Nome == "Kit Novo").ToListAsync()));
    }

    [FatoIntegracao]
    public async Task Produto_que_nao_e_kit_ignora_componentes_enviados()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("A", estoque: 5m);
        var b = await loja.ProdutoPelaApiAsync("B", estoque: 5m);
        var corpo = new { nome = "Comum", categoria = "outro", precoCusto = 1m, precoVenda = 2m, estoque = 4m, estoqueMinimo = 1m, ativo = true, tipoVenda = "unidade", unidadeMedida = "un",
            componentes = new[] { ComponenteKit(a), ComponenteKit(b) } };

        var r = await loja.Painel.Post(Rota, corpo);

        Assert.Equal(201, r.Codigo);
        Assert.Equal((4m, JsonValueKind.Null), (Num(r.Json, "estoque"), r.Json.GetProperty("componentes").ValueKind));
        Assert.Empty(await api.ComponentesDoKitNoBancoAsync(r.Json.GetProperty("id").GetGuid()));
    }

    // ── Estoque virtual ──────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Estoque_do_kit_acompanha_o_estoque_dos_componentes_na_lista_e_no_detalhe()
    {
        var loja = await NovaAsync();
        var brinco = await loja.ProdutoPelaApiAsync("Brinco", estoque: 10m);
        var colar = await loja.ProdutoPelaApiAsync("Colar", estoque: 10m);
        var kit = await loja.KitPelaApiAsync("Kit", 100m, (brinco, 3m), (colar, 1m));

        decimal EstoqueDaLista(JsonElement lista) => Num(lista.EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == kit), "estoque");
        Assert.Equal(3m, EstoqueDaLista((await loja.Painel.Get(Rota)).Json));                 // brinco: 10 ÷ 3 = 3 (arredonda para baixo)

        (await loja.Painel.Post("/api/estoque/ajuste", new { produtoId = brinco, tipo = "ajuste", quantidade = 5m })).DeveSerSucesso();

        Assert.Equal(1m, EstoqueDaLista((await loja.Painel.Get(Rota)).Json));
        var detalhe = (await loja.Painel.Get($"{Rota}/{kit}")).Json;
        Assert.Equal((1m, 0m), (Num(detalhe, "estoque"), (await api.ProdutoDaLojaNoBancoAsync(kit)).Estoque));

        (await loja.Painel.Post("/api/estoque/ajuste", new { produtoId = colar, tipo = "ajuste", quantidade = 0m })).DeveSerSucesso();
        Assert.Equal(0m, Num((await loja.Painel.Get($"{Rota}/{kit}")).Json, "estoque"));
    }

    [FatoIntegracao]
    public async Task Kit_nao_aparece_nos_alertas_de_estoque_baixo_mas_os_componentes_sim()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("A", estoque: 1m);
        var b = await loja.ProdutoPelaApiAsync("B", estoque: 1m);
        await loja.KitPelaApiAsync("Kit", 100m, (a, 1m), (b, 1m));

        var alertas = (await loja.Painel.Get("/api/estoque/alertas")).Json.EnumerateArray().Select(x => x.GetProperty("nome").GetString()).Order().ToList();

        Assert.Equal(["A", "B"], alertas);
    }

    [FatoIntegracao]
    public async Task Kit_nao_tem_estoque_proprio_ajuste_e_variacao_sao_recusados()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("A", estoque: 5m);
        var b = await loja.ProdutoPelaApiAsync("B", estoque: 5m);
        var kit = await loja.KitPelaApiAsync("Kit", 100m, (a, 1m), (b, 1m));

        Assert.Equal((400, "O kit não tem estoque próprio: ajuste o estoque dos itens que o compõem."),
            await Erro(loja.Painel.Post("/api/estoque/ajuste", new { produtoId = kit, tipo = "entrada", quantidade = 3m })));
        Assert.Equal((400, "Um kit não pode ter variações."), await Erro(loja.Painel.Post($"{Rota}/{kit}/variacoes", CorpoVariacao())));
        Assert.Equal(0m, (await api.ProdutoDaLojaNoBancoAsync(kit)).Estoque);
    }

    // ── Editar ───────────────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Editar_kit_troca_os_componentes_o_preco_e_recalcula_o_custo()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("A", estoque: 10m, custo: 2m, venda: 10m);
        var b = await loja.ProdutoPelaApiAsync("B", estoque: 10m, custo: 3m, venda: 20m);
        var c = await loja.ProdutoPelaApiAsync("C", estoque: 4m, custo: 5m, venda: 40m);
        var kit = await loja.KitPelaApiAsync("Kit", 25m, (a, 1m), (b, 1m));

        var r = await loja.Painel.Put($"{Rota}/{kit}", CorpoKit("Kit Novo Nome", 70m, [ComponenteKit(b, 2m), ComponenteKit(c)]));

        Assert.Equal(200, r.Codigo);
        Assert.Equal(("Kit Novo Nome", 70m, 11m, 80m, 4m), (r.Json.GetProperty("nome").GetString(), Num(r.Json, "precoVenda"), Num(r.Json, "precoCusto"), Num(r.Json, "somaPrecosComponentes"), Num(r.Json, "estoque")));   // b: 10÷2=5, c: 4÷1=4 → 4 kits
        Assert.Equal([(b, 2m), (c, 1m)], (await api.ComponentesDoKitNoBancoAsync(kit)).Select(k => (k.ComponenteId, k.Quantidade)));
        Assert.Equal(2, await api.NoBancoAsync(db => db.KitItens.CountAsync(k => k.KitId == kit)));
    }

    [FatoIntegracao]
    public async Task Editar_kit_valida_a_composicao_e_mantem_o_que_ja_estava_salvo()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("A", estoque: 5m);
        var b = await loja.ProdutoPelaApiAsync("B", estoque: 5m);
        var outro = await loja.KitPelaApiAsync("Outro", 50m, (a, 1m), (b, 1m));
        var kit = await loja.KitPelaApiAsync("Kit", 100m, (a, 1m), (b, 1m));
        Task<(int, string)> Tenta(params object[]? componentes) => Erro(loja.Painel.Put($"{Rota}/{kit}", CorpoKit("Kit", 100m, componentes)));

        Assert.Equal((400, "O kit não pode conter ele mesmo."), await Tenta(ComponenteKit(a), ComponenteKit(kit)));
        Assert.Equal((400, "'Outro' é um kit e não pode ser item de outro kit."), await Tenta(ComponenteKit(a), ComponenteKit(outro)));
        Assert.Equal((400, "O kit precisa ter pelo menos 2 itens."), await Tenta(ComponenteKit(a)));
        Assert.Equal((400, "O kit precisa ter pelo menos 2 itens."), await Tenta());

        Assert.Equal([(a, 1m), (b, 1m)], (await api.ComponentesDoKitNoBancoAsync(kit)).Select(k => (k.ComponenteId, k.Quantidade)));
    }

    [FatoIntegracao]
    public async Task Produto_que_e_item_de_kit_nao_pode_virar_kit()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("A", estoque: 5m);
        var b = await loja.ProdutoPelaApiAsync("B", estoque: 5m);
        var c = await loja.ProdutoPelaApiAsync("C", estoque: 5m);
        await loja.KitPelaApiAsync("Kit", 100m, (a, 1m), (b, 1m));

        var r = await Erro(loja.Painel.Put($"{Rota}/{a}", CorpoKit("A", 10m, [ComponenteKit(b), ComponenteKit(c)])));

        Assert.Equal((400, "'A' faz parte de kit: Kit. Tire-o do kit antes de transformá-lo em kit."), r);
    }

    [FatoIntegracao]
    public async Task Kit_vira_produto_comum_e_produto_comum_vira_kit()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("A", estoque: 5m);
        var b = await loja.ProdutoPelaApiAsync("B", estoque: 5m);
        var kit = await loja.KitPelaApiAsync("Kit", 100m, (a, 1m), (b, 1m));
        var comum = await loja.ProdutoPelaApiAsync("Comum", estoque: 7m);

        // kit → unidade: a composição sai
        var virouComum = await loja.Painel.Put($"{Rota}/{kit}", CorpoProduto("Kit", venda: 100m, tipo: "unidade"));
        Assert.Equal(200, virouComum.Codigo);
        Assert.Empty(await api.ComponentesDoKitNoBancoAsync(kit));

        // comum → kit sem composição é recusado; com composição, vira kit e o estoque próprio é zerado
        Assert.Equal((400, "O kit precisa ter pelo menos 2 itens."), await Erro(loja.Painel.Put($"{Rota}/{comum}", CorpoKit("Comum", 50m, []))));
        Assert.Equal(7m, (await api.ProdutoDaLojaNoBancoAsync(comum)).Estoque);
        var virouKit = await loja.Painel.Put($"{Rota}/{comum}", CorpoKit("Comum", 50m, [ComponenteKit(a), ComponenteKit(b)]));
        Assert.Equal(200, virouKit.Codigo);
        Assert.Equal((0m, 5m), ((await api.ProdutoDaLojaNoBancoAsync(comum)).Estoque, Num(virouKit.Json, "estoque")));
    }

    // ── Itens do kit: excluir e inativar ─────────────────────────────────────

    [FatoIntegracao]
    public async Task Excluir_item_de_kit_e_recusado_e_excluir_o_kit_leva_so_a_composicao()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("Brinco", estoque: 5m);
        var b = await loja.ProdutoPelaApiAsync("Colar", estoque: 5m);
        var kit = await loja.KitPelaApiAsync("Combo", 100m, (a, 1m), (b, 1m));

        var recusado = await Erro(loja.Painel.Delete($"{Rota}/{a}"));
        Assert.Equal((400, "Não é possível excluir: 'Brinco' faz parte de kit: Combo. Remova-o do kit (ou exclua o kit) antes."), recusado);
        Assert.NotNull(await api.NoBancoAsync(db => db.Produtos.FirstOrDefaultAsync(p => p.Id == a)));

        var kitExcluido = await loja.Painel.Delete($"{Rota}/{kit}");
        Assert.Equal(200, kitExcluido.Codigo);
        Assert.Empty(await api.ComponentesDoKitNoBancoAsync(kit));
        Assert.Equal(5m, (await api.ProdutoDaLojaNoBancoAsync(a)).Estoque);
        Assert.Equal(200, (await loja.Painel.Delete($"{Rota}/{a}")).Codigo);               // sem kit, o item volta a poder ser excluído
    }

    [FatoIntegracao]
    public async Task Item_de_kit_inativo_tambem_nao_pode_ser_excluido_pois_o_kit_ainda_o_referencia()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("Brinco", estoque: 5m);
        var b = await loja.ProdutoPelaApiAsync("Colar", estoque: 5m);
        var kit = await loja.KitPelaApiAsync("Combo", 100m, (a, 1m), (b, 1m));
        (await loja.Painel.Put($"{Rota}/{kit}", CorpoKit("Combo", 100m, [ComponenteKit(a), ComponenteKit(b)], ativo: false))).DeveSerSucesso();

        var r = await Erro(loja.Painel.Delete($"{Rota}/{a}"));

        Assert.Equal((400, "Não é possível excluir: 'Brinco' faz parte de kit: Combo. Remova-o do kit (ou exclua o kit) antes."), r);
    }

    [FatoIntegracao]
    public async Task Inativar_item_de_kit_ativo_e_recusado_pela_edicao_e_ignorado_no_lote()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("Brinco", estoque: 5m);
        var b = await loja.ProdutoPelaApiAsync("Colar", estoque: 5m);
        var livre = await loja.ProdutoPelaApiAsync("Livre", estoque: 5m);
        var kit = await loja.KitPelaApiAsync("Combo", 100m, (a, 1m), (b, 1m));

        Assert.Equal((400, "Não é possível inativar: 'Brinco' faz parte de kit ativo: Combo. Inative o kit antes."),
            await Erro(loja.Painel.Put($"{Rota}/{a}", CorpoProduto("Brinco", ativo: false))));
        Assert.True((await api.ProdutoDaLojaNoBancoAsync(a)).Ativo);

        var lote = await loja.Painel.Put($"{Rota}/status-em-lote", new { ids = new[] { a, livre }, ativo = false });
        Assert.Equal((200, 1, 1), (lote.Codigo, lote.Json.GetProperty("atualizados").GetInt32(), lote.Json.GetProperty("ignorados").GetInt32()));
        Assert.Equal((true, false), ((await api.ProdutoDaLojaNoBancoAsync(a)).Ativo, (await api.ProdutoDaLojaNoBancoAsync(livre)).Ativo));

        // inativando o kit primeiro, o item pode ser inativado; e editar o item ativo (sem inativar) segue livre
        (await loja.Painel.Put($"{Rota}/{kit}", CorpoKit("Combo", 100m, [ComponenteKit(a), ComponenteKit(b)], ativo: false))).DeveSerSucesso();
        Assert.Equal(200, (await loja.Painel.Put($"{Rota}/{a}", CorpoProduto("Brinco", ativo: false))).Codigo);
    }

    [FatoIntegracao]
    public async Task Editar_item_de_kit_sem_inativar_continua_permitido_e_a_soma_dos_precos_acompanha()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("Brinco", estoque: 5m, venda: 10m);
        var b = await loja.ProdutoPelaApiAsync("Colar", estoque: 5m, venda: 20m);
        var kit = await loja.KitPelaApiAsync("Combo", 25m, (a, 1m), (b, 1m));

        var r = await loja.Painel.Put($"{Rota}/{a}", CorpoProduto("Brinco", venda: 15m, estoque: 5m));

        Assert.Equal(200, r.Codigo);
        Assert.Equal(35m, Num((await loja.Painel.Get($"{Rota}/{kit}")).Json, "somaPrecosComponentes"));
    }

    // ── Busca ────────────────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Busca_por_codigo_de_barras_acha_o_kit_e_o_codigo_nao_repete_na_loja()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("A", estoque: 5m);
        var b = await loja.ProdutoPelaApiAsync("B", estoque: 5m);
        var r = await loja.Painel.Post(Rota, CorpoKit("Combo", 100m, [ComponenteKit(a), ComponenteKit(b)], codigo: "7890001"));
        r.DeveSerSucesso();

        var achado = Assert.Single((await loja.Painel.Get($"{Rota}?busca=7890001")).Json.EnumerateArray());

        Assert.Equal((r.Json.GetProperty("id").GetGuid(), "kit", 5m), (achado.GetProperty("id").GetGuid(), achado.GetProperty("tipoVenda").GetString(), Num(achado, "estoque")));
        Assert.Equal(409, (await loja.Painel.Post(Rota, CorpoKit("Outro", 10m, [ComponenteKit(a), ComponenteKit(b)], codigo: "7890001"))).Codigo);
    }

    [FatoIntegracao]
    public async Task Kit_de_outra_loja_nao_aparece_e_nao_pode_ser_usado()
    {
        var loja = await NovaAsync();
        var outra = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("A", estoque: 5m);
        var b = await loja.ProdutoPelaApiAsync("B", estoque: 5m);
        var kit = await loja.KitPelaApiAsync("Combo", 100m, (a, 1m), (b, 1m));

        Assert.Equal(404, (await outra.Painel.Get($"{Rota}/{kit}")).Codigo);
        Assert.Equal(404, (await outra.Painel.Put($"{Rota}/{kit}", CorpoKit("X", 1m, []))).Codigo);
        Assert.DoesNotContain(kit, (await outra.Painel.Get(Rota)).Json.EnumerateArray().Select(p => p.GetProperty("id").GetGuid()));
    }

    [FatoIntegracao]
    public async Task Produto_com_variacoes_ou_com_vendas_nao_vira_kit()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("A", estoque: 5m);
        var b = await loja.ProdutoPelaApiAsync("B", estoque: 5m);
        var comGrade = await loja.ProdutoPelaApiAsync("Camiseta", estoque: 0m);
        await loja.VariacaoPelaApiAsync(comGrade, estoque: 4);
        var vendido = await api.ProdutoAsync(loja.Id, "Vendido", estoque: 5m);
        await loja.VenderAsync([CenariosVendas.ItemProduto(vendido, 1, 10m)]);
        object Kit(string nome) => CorpoKit(nome, 50m, [ComponenteKit(a), ComponenteKit(b)]);

        Assert.Equal((400, "Produto com variações (tamanho/cor) não pode virar kit."), await Erro(loja.Painel.Put($"{Rota}/{comGrade}", Kit("Camiseta"))));
        Assert.Equal((400, "Produto que já foi vendido não pode virar kit: crie um kit novo."), await Erro(loja.Painel.Put($"{Rota}/{vendido}", Kit("Vendido"))));
        Assert.Equal(0, await api.NoBancoAsync(db => db.KitItens.CountAsync(k => k.KitId == comGrade || k.KitId == vendido)));
    }

    [FatoIntegracao]
    public async Task Nota_fiscal_nao_pode_dar_entrada_de_estoque_no_kit()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("A", estoque: 5m);
        var b = await loja.ProdutoPelaApiAsync("B", estoque: 5m);
        var kit = await loja.KitPelaApiAsync("Combo", 100m, (a, 1m), (b, 1m));

        var xml = await loja.Painel.Post("/api/nf-importacao/confirmar", new { cnpjFornecedor = "11222333000144", numeroNf = "9", chaveAcesso = new string('1', 44), nomeFornecedor = "Alfa",
            itens = new[] { new { codigoFornecedor = "X1", gtin = (string?)null, nomeBase = "Combo", cor = (string?)null, tamanho = (string?)null, quantidade = 3m, acao = "existente", produtoId = (Guid?)kit, precoCusto = (decimal?)null, precoVenda = (decimal?)null, categoriaNome = (string?)null } } });
        var manual = await loja.Painel.Post("/api/nf-importacao/manual", new { fornecedorId = await loja.FornecedorIdAsync(), numeroNf = "10", dataEmissao = (DateTime?)null, valorTotal = (decimal?)null,
            itens = new[] { CenariosNfImportacao.ItemManual(kit, 3m) } });

        Assert.Equal((400, "'Combo' é um kit e não recebe estoque: vincule o item da nota ao produto avulso."), (xml.Codigo, xml.Erro));
        Assert.Equal((400, "'Combo' é um kit e não recebe estoque: lance a nota nos itens que o compõem."), (manual.Codigo, manual.Erro));
        Assert.Equal(0m, (await api.ProdutoDaLojaNoBancoAsync(kit)).Estoque);
    }

    [FatoIntegracao]
    public async Task Bonificacao_avulsa_de_kit_e_recusada()
    {
        var loja = await NovaAsync();
        var cliente = await loja.ClienteIdAsync("Maria");
        var a = await loja.ProdutoPelaApiAsync("A", estoque: 5m);
        var b = await loja.ProdutoPelaApiAsync("B", estoque: 5m);
        var kit = await loja.KitPelaApiAsync("Combo", 100m, (a, 1m), (b, 1m));

        var r = await Erro(loja.Painel.Post("/api/bonificacoes", new { clienteId = cliente, produtoId = kit, quantidade = 1m }));

        Assert.Equal((400, "Bonificação não vale para kit."), r);
        Assert.Equal((5m, 5m), ((await api.ProdutoDaLojaNoBancoAsync(a)).Estoque, (await api.ProdutoDaLojaNoBancoAsync(b)).Estoque));
    }

    [FatoIntegracao]
    public async Task Inativar_o_kit_e_os_itens_no_mesmo_lote_funciona_e_ativar_nao_tem_restricao()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("A", estoque: 5m);
        var b = await loja.ProdutoPelaApiAsync("B", estoque: 5m);
        var kit = await loja.KitPelaApiAsync("Combo", 100m, (a, 1m), (b, 1m));

        var inativa = await loja.Painel.Put($"{Rota}/status-em-lote", new { ids = new[] { kit, a, b }, ativo = false });

        Assert.Equal((200, 3, 0), (inativa.Codigo, inativa.Json.GetProperty("atualizados").GetInt32(), inativa.Json.GetProperty("ignorados").GetInt32()));
        Assert.Equal([false, false, false], await api.NoBancoAsync(db => db.Produtos.Where(p => p.Id == kit || p.Id == a || p.Id == b).Select(p => p.Ativo).ToListAsync()));

        var ativa = await loja.Painel.Put($"{Rota}/status-em-lote", new { ids = new[] { a }, ativo = true });
        Assert.Equal((1, 0), (ativa.Json.GetProperty("atualizados").GetInt32(), ativa.Json.GetProperty("ignorados").GetInt32()));
    }

    [FatoIntegracao]
    public async Task Ativar_em_lote_um_item_de_kit_ativo_nao_e_bloqueado()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("A", estoque: 5m);
        var b = await loja.ProdutoPelaApiAsync("B", estoque: 5m);
        await loja.KitPelaApiAsync("Combo", 100m, (a, 1m), (b, 1m));

        var r = await loja.Painel.Put($"{Rota}/status-em-lote", new { ids = new[] { a, b }, ativo = true });

        Assert.Equal((200, 2, 0), (r.Codigo, r.Json.GetProperty("atualizados").GetInt32(), r.Json.GetProperty("ignorados").GetInt32()));
    }

    [FatoIntegracao]
    public async Task Custo_do_kit_acompanha_a_edicao_do_custo_de_um_item()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("A", estoque: 5m, custo: 4m, venda: 10m);
        var b = await loja.ProdutoPelaApiAsync("B", estoque: 5m, custo: 3m, venda: 20m);
        var kit = await loja.KitPelaApiAsync("Combo", 25m, (a, 2m), (b, 1m));
        Assert.Equal(11m, (await api.ProdutoDaLojaNoBancoAsync(kit)).PrecoCusto);

        (await loja.Painel.Put($"{Rota}/{a}", CorpoProduto("A", custo: 6m, venda: 10m, estoque: 5m))).DeveSerSucesso();

        Assert.Equal(15m, (await api.ProdutoDaLojaNoBancoAsync(kit)).PrecoCusto);         // 2×6 + 3
        Assert.Equal(15m, Num((await loja.Painel.Get($"{Rota}/{kit}")).Json, "precoCusto"));
    }

    [FatoIntegracao]
    public async Task Precos_em_lote_recalculam_o_custo_do_kit_e_nao_deixam_editar_o_custo_do_proprio_kit()
    {
        var loja = await NovaAsync();
        var a = await loja.ProdutoPelaApiAsync("A", estoque: 5m, custo: 4m, venda: 10m);
        var b = await loja.ProdutoPelaApiAsync("B", estoque: 5m, custo: 3m, venda: 20m);
        var kit = await loja.KitPelaApiAsync("Combo", 25m, (a, 1m), (b, 1m));

        var r = await loja.Painel.Put($"{Rota}/precos-em-lote", new { produtos = new object[]
        {
            new { id = a, precoCusto = 10m, precoVenda = 12m },
            new { id = kit, precoCusto = 999m, precoVenda = 30m },       // o custo do kit vem dos itens; o preço dele pode mudar
        } });

        Assert.Equal(200, r.Codigo);
        var k = await api.ProdutoDaLojaNoBancoAsync(kit);
        Assert.Equal((13m, 30m), (k.PrecoCusto, k.PrecoVenda));                            // 10 + 3
        Assert.Equal((10m, 12m), ((await api.ProdutoDaLojaNoBancoAsync(a)).PrecoCusto, (await api.ProdutoDaLojaNoBancoAsync(a)).PrecoVenda));

        // só o kit no lote: o custo enviado é ignorado (continua a soma dos itens) e o preço muda
        (await loja.Painel.Put($"{Rota}/precos-em-lote", new { produtos = new object[] { new { id = kit, precoCusto = 999m, precoVenda = 35m } } })).DeveSerSucesso();
        var depois = await api.ProdutoDaLojaNoBancoAsync(kit);
        Assert.Equal((13m, 35m), (depois.PrecoCusto, depois.PrecoVenda));
    }

    [FatoIntegracao]
    public async Task Ordem_de_servico_nao_aceita_kit_como_peca()
    {
        var loja = await NovaAsync();
        var cliente = await loja.ClienteIdAsync("Cliente");
        var a = await loja.ProdutoPelaApiAsync("A", estoque: 5m);
        var b = await loja.ProdutoPelaApiAsync("B", estoque: 5m);
        var kit = await loja.KitPelaApiAsync("Combo", 100m, (a, 1m), (b, 1m));
        var existente = await loja.OrcamentoAsync(cliente, [CenariosOrdemServico.Peca(a)]);

        var criar = await Erro(loja.Painel.Post($"{CenariosOrdemServico.Rota}/orcamentos", CenariosOrdemServico.CorpoOrcamento(cliente, [CenariosOrdemServico.Peca(kit, "Combo")])));
        var editar = await Erro(loja.Painel.Put($"{CenariosOrdemServico.Rota}/orcamentos/{existente}", CenariosOrdemServico.CorpoOrcamento(cliente, [CenariosOrdemServico.Peca(kit, "Combo")])));

        const string msg = "Kit não pode ser usado como peça: lance as peças do kit separadamente.";
        Assert.Equal(((400, msg), (400, msg)), (criar, editar));
    }
}
