using System.Text.Json;
using LojaApi.Domain.Carteira;
using LojaApi.Models;
using LojaApi.src.Models.Fiscal;
using Microsoft.EntityFrameworkCore;
using static LojaApi.Tests.Suporte.CenariosProdutos;

namespace LojaApi.Tests.Api.VendasTeste;

// Excluir venda (exclusão lógica), restaurar, cancelar só um item, desfazer, "Vendas excluídas" e resolver as vendas de um produto para poder excluí-lo.
[Collection(ColecaoApi.Nome)]
public class VendasGestaoApiTests(ApiFixture api)
{
    private Task<LojaTeste> NovaAsync() => api.NovaLojaDeServicosAsync();

    private static decimal Num(JsonElement e, string campo) => e.GetProperty(campo).GetDecimal();
    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private Task<Venda> VendaCruaAsync(Guid id) => api.NoBancoAsync(db => db.Vendas.IgnoreQueryFilters().Include(v => v.Itens).AsNoTracking().FirstAsync(v => v.Id == id));
    private async Task<decimal> EstoqueAsync(Guid produto) => (await api.ProdutoDaLojaNoBancoAsync(produto)).Estoque;
    private Task<List<MovimentoCarteira>> CarteiraDaVendaAsync(Guid venda) => api.NoBancoAsync(db => db.MovimentosCarteira.AsNoTracking().Where(m => m.VendaId == venda).ToListAsync());

    private static Guid ItemDo(Venda v, string nome) => v.Itens.First(i => i.NomeProduto == nome).Id;

    private static string Formas(params (string forma, decimal valor)[] f) =>
        "[" + string.Join(",", f.Select(x => $"{{\"forma\":\"{x.forma}\",\"valor\":{x.valor.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}")) + "]";

    private async Task<Guid> VenderComFormasAsync(LojaTeste loja, object[] itens, string formas, Guid? cliente = null, decimal desconto = 0m, decimal? credito = null, Guid? funcionario = null)
    {
        var r = await loja.Painel.Post("/api/vendas", CenariosVendas.CorpoVenda(itens, cliente, desconto, "pix", formas, credito: credito, funcionario: funcionario));
        r.DeveSerSucesso();
        return Id(r.Json);
    }

    // ═══ Excluir: exclusão lógica ═══════════════════════════════════════════

    [FatoIntegracao]
    public async Task Excluir_e_logico_a_venda_some_de_tudo_mas_fica_guardada_com_quem_e_quando()
    {
        var loja = await NovaAsync();
        var cliente = await loja.ClienteIdAsync("Maria Excluída");
        var produto = await api.ProdutoAsync(loja.Id, "Bolsa", estoque: 10m);
        var venda = await loja.VenderAsync([CenariosVendas.ItemProduto(produto, 2, 50m)], cliente);

        (await loja.Painel.Delete($"/api/vendas/{venda}")).DeveSerSucesso();

        Assert.Equal(404, (await loja.Painel.Get($"/api/vendas/{venda}")).Codigo);
        Assert.Empty((await loja.Painel.Get("/api/vendas")).Json.EnumerateArray());
        var resumo = (await loja.Painel.Get("/api/relatorios/resumo")).Json;
        Assert.Equal((0m, 0), (Num(resumo, "totalVendido"), resumo.GetProperty("totalVendas").GetInt32()));
        Assert.Empty((await loja.Painel.Get("/api/relatorios/produtos-ranking")).Json.EnumerateArray());
        Assert.Equal(404, (await loja.Painel.Delete($"/api/vendas/{venda}")).Codigo);   // já excluída
        Assert.Equal(10m, await EstoqueAsync(produto));

        var guardada = await VendaCruaAsync(venda);
        Assert.True(guardada.Excluida);
        Assert.NotNull(guardada.ExcluidaEm);
        Assert.NotNull(guardada.ExcluidaPorUsuarioId);
        Assert.False(string.IsNullOrWhiteSpace(guardada.ExcluidaPorNome));
        Assert.Equal("Maria Excluída", guardada.NomeClienteSnapshot);
        var item = Assert.Single(guardada.Itens);
        Assert.Equal(("Bolsa", 2m, 50m), (item.NomeProduto, item.Quantidade, item.PrecoUnitario));
    }

    [FatoIntegracao]
    public async Task Excluir_so_o_admin_e_a_regra_do_mes_continua_na_exclusao_simples()
    {
        var loja = await NovaAsync();
        var produto = await api.ProdutoAsync(loja.Id, estoque: 10m);
        var velha = await loja.VenderAsync([CenariosVendas.ItemProduto(produto)], data: DateTime.UtcNow.Date.AddMonths(-1).AddDays(-2));

        Assert.Equal((400, "Só é possível excluir vendas do mês atual."), await Erro(loja.Painel.Delete($"/api/vendas/{velha}")));
        Assert.False((await VendaCruaAsync(velha)).Excluida);
    }

    private static async Task<Resposta> Ok(Task<Resposta> t) { var r = await t; r.DeveSerSucesso(); return r; }

    private static async Task<(int, string)> Erro(Task<Resposta> r) { var x = await r; return (x.Codigo, x.Erro); }

    // ═══ Vendas excluídas ═══════════════════════════════════════════════════

    [FatoIntegracao]
    public async Task Vendas_excluidas_lista_com_o_que_era_filtra_por_periodo_pesquisa_e_so_da_propria_loja()
    {
        var loja = await NovaAsync();
        var outra = await NovaAsync();
        var camisa = await api.ProdutoAsync(loja.Id, "Camisa Polo", estoque: 10m);
        await api.NoBancoAsync(db => db.Produtos.Where(p => p.Id == camisa).ExecuteUpdateAsync(s => s.SetProperty(p => p.CodigoBarras, "7890001").SetProperty(p => p.Descricao, "algodão egípcio")));
        var bone = await api.ProdutoAsync(loja.Id, "Boné", estoque: 10m);
        var daOutra = await api.ProdutoAsync(outra.Id, "Camisa Polo", estoque: 10m);

        var v1 = await loja.VenderAsync([CenariosVendas.ItemProduto(camisa, 1, 80m)]);
        var v2 = await loja.VenderAsync([CenariosVendas.ItemProduto(bone, 1, 30m)]);
        var v3 = await loja.VenderAsync([CenariosVendas.ItemProduto(camisa, 1, 80m)]);   // não excluída
        var vOutra = await outra.VenderAsync([CenariosVendas.ItemProduto(daOutra, 1, 80m)]);
        foreach (var id in new[] { v1, v2 }) (await loja.Painel.Delete($"/api/vendas/{id}")).DeveSerSucesso();
        // Só se exclui venda do mês atual, então a venda "de 2 dias atrás" é recuada depois de excluída (nos dias 1 e 2 do mês não haveria como vendê-la no mês)
        await api.NoBancoAsync(db => db.Vendas.IgnoreQueryFilters().Where(x => x.Id == v2).ExecuteUpdateAsync(s => s.SetProperty(x => x.CriadaEm, DateTime.UtcNow.Date.AddDays(-2).AddHours(12))));
        (await outra.Painel.Delete($"/api/vendas/{vOutra}")).DeveSerSucesso();

        async Task<List<JsonElement>> Lista(string q = "")
        {
            var resposta = await loja.Painel.Get("/api/vendas/excluidas" + q);
            resposta.DeveSerSucesso();
            return resposta.Json.GetProperty("itens").EnumerateArray().ToList();
        }
        string D(int dias) => DateTime.UtcNow.Date.AddDays(dias).ToString("yyyy-MM-dd");

        var todas = await Lista();
        Assert.Equal(new[] { v1, v2 }.Order(), todas.Select(Id).Order());
        Assert.DoesNotContain(v3, todas.Select(Id));
        Assert.DoesNotContain(vOutra, todas.Select(Id));
        var l1 = todas.Single(x => Id(x) == v1);
        Assert.Equal(("excluida", 80m, true), (l1.GetProperty("situacao").GetString(), Num(l1, "totalFinal"), l1.GetProperty("podeRestaurar").GetBoolean()));
        Assert.False(string.IsNullOrWhiteSpace(l1.GetProperty("excluidaPorNome").GetString()));
        var item = l1.GetProperty("itens").EnumerateArray().Single();
        Assert.Equal(("Camisa Polo", 1m, 80m), (item.GetProperty("nomeProduto").GetString(), Num(item, "quantidade"), Num(item, "precoUnitario")));

        Assert.Equal([v1], (await Lista($"?busca=polo")).Select(Id));                // nome
        Assert.Equal([v1], (await Lista($"?busca=7890001")).Select(Id));             // código de barras
        Assert.Equal([v1], (await Lista($"?busca=EGÍPCIO".Replace("Í", "í"))).Select(Id));   // descrição
        Assert.Equal([v1], (await Lista($"?busca={v1.ToString()[..8]}")).Select(Id));   // começo do código da venda
        Assert.Empty(await Lista("?busca=inexistente"));
        Assert.Equal([v2], (await Lista($"?de={D(-3)}&ate={D(-1)}")).Select(Id));    // período (data da venda)
        Assert.Equal([v1], (await Lista($"?de={D(0)}&ate={D(0)}")).Select(Id));

        var pagina = (await loja.Painel.Get("/api/vendas/excluidas?pagina=2&tamanho=1")).Json;
        Assert.Equal((2, 1, 2, 1), (pagina.GetProperty("total").GetInt32(), pagina.GetProperty("itens").GetArrayLength(), pagina.GetProperty("pagina").GetInt32(), pagina.GetProperty("tamanho").GetInt32()));
    }

    [FatoIntegracao]
    public async Task Vendas_excluidas_exige_admin_e_rotas_novas_exigem_login()
    {
        var loja = await NovaAsync();
        var operador = await api.OperadorAsync(loja);
        var qualquer = Guid.NewGuid();

        foreach (var rota in new[] { "/api/vendas/excluidas", $"/api/vendas/por-produto/{qualquer}" })
        {
            Assert.Equal(401, (await loja.Site.Get(rota)).Codigo);
            Assert.Equal(403, (await operador.Get(rota)).Codigo);
        }
        foreach (var rota in new[] { $"/api/vendas/{qualquer}/restaurar", $"/api/vendas/{qualquer}/itens/{qualquer}/cancelar", $"/api/vendas/{qualquer}/itens/{qualquer}/restaurar", "/api/vendas/lote/excluir", "/api/vendas/lote/cancelar-item" })
        {
            Assert.Equal(401, (await loja.Site.Post(rota, new { vendaIds = new Guid[0] })).Codigo);
            Assert.Equal(403, (await operador.Post(rota, new { vendaIds = new Guid[0] })).Codigo);
        }
    }

    // ═══ Restaurar a venda ══════════════════════════════════════════════════

    [FatoIntegracao]
    public async Task Restaurar_refaz_estoque_total_formas_de_pagamento_carteira_credito_e_comissao()
    {
        var loja = await NovaAsync();
        var cliente = await loja.ClienteIdAsync("Fiado Restaura");
        var produto = await api.ProdutoAsync(loja.Id, "Bolsa", estoque: 10m);
        var vendedor = (await loja.NovoFuncionarioAsync("Vendedor", 10m, comissaoVendas: true, percentualVendas: 10m)).Json.GetProperty("id").GetGuid();
        await api.DarCreditoAsync(cliente, 40m);
        var formas = Formas(("pix", 20m), ("carteira", 40m));
        var venda = await VenderComFormasAsync(loja, [CenariosVendas.ItemProduto(produto, 3, 30m)], formas, cliente, credito: 30m, funcionario: vendedor);   // 90 − 30 de crédito = 60 (20 pix + 40 carteira)
        var antes = await VendaCruaAsync(venda);
        Assert.Equal((7m, 10m), (await EstoqueAsync(produto), await api.CreditoDoClienteAsync(cliente)));

        (await loja.Painel.Delete($"/api/vendas/{venda}")).DeveSerSucesso();
        Assert.Equal((10m, 40m), (await EstoqueAsync(produto), await api.CreditoDoClienteAsync(cliente)));
        Assert.Empty(await CarteiraDaVendaAsync(venda));

        var r = await loja.Painel.Post($"/api/vendas/{venda}/restaurar");

        Assert.Equal((200, "Venda restaurada. O estoque e o caixa foram refeitos como estavam."), (r.Codigo, r.Json.GetProperty("mensagem").GetString()));
        var depois = await VendaCruaAsync(venda);
        Assert.False(depois.Excluida);
        Assert.Null(depois.ExcluidaEm);
        Assert.Equal((antes.Total, antes.TotalFinal, antes.FormasPagamento, antes.ValorCarteira, antes.CreditoUsado), (depois.Total, depois.TotalFinal, depois.FormasPagamento, depois.ValorCarteira, depois.CreditoUsado));
        Assert.Equal((7m, 10m), (await EstoqueAsync(produto), await api.CreditoDoClienteAsync(cliente)));
        var compra = Assert.Single(await CarteiraDaVendaAsync(venda));
        Assert.Equal(40m, compra.Valor);
        var comissao = await api.NoBancoAsync(db => db.ComissoesFuncionario.AsNoTracking().SingleAsync(c => c.OrigemId == venda));
        Assert.Equal((90m, 9m, "pendente"), (comissao.ValorServico, comissao.ValorComissao, comissao.Status));
        var ultimo = (await api.MovimentosDoProdutoAsync(produto)).Last();
        Assert.Equal(("saida", 3m), (ultimo.Tipo, ultimo.Quantidade));
        Assert.Equal(200, (await loja.Painel.Get($"/api/vendas/{venda}")).Codigo);
        Assert.Equal(90m, Num((await loja.Painel.Get("/api/relatorios/resumo")).Json, "totalVendido") + 0m);
        Assert.Empty((await loja.Painel.Get("/api/vendas/excluidas")).Json.GetProperty("itens").EnumerateArray());
        Assert.Equal((400, "Esta venda não está excluída."), await Erro(loja.Painel.Post($"/api/vendas/{venda}/restaurar")));
    }

    [FatoIntegracao]
    public async Task Restaurar_recusa_se_o_produto_foi_excluido_e_aceita_depois_que_ele_e_recriado_com_o_mesmo_codigo()
    {
        var loja = await NovaAsync();
        var produto = await loja.ProdutoPelaApiAsync("Pulseira", estoque: 10m, codigo: "ABC-1");
        var venda = await loja.VenderAsync([CenariosVendas.ItemProduto(produto, 2, 25m)]);
        (await loja.Painel.Delete($"/api/vendas/{venda}")).DeveSerSucesso();
        (await loja.Painel.Delete($"{Rota}/{produto}")).DeveSerSucesso();   // sem venda ativa: pode excluir

        var lista = (await loja.Painel.Get("/api/vendas/excluidas")).Json.GetProperty("itens").EnumerateArray().Single();
        Assert.False(lista.GetProperty("podeRestaurar").GetBoolean());
        Assert.Equal("O produto \"Pulseira\" não existe mais. Recrie o produto para restaurar.", lista.GetProperty("motivoNaoRestaura").GetString());
        var item = lista.GetProperty("itens").EnumerateArray().Single();
        Assert.Equal(("Pulseira", "ABC-1", 25m, false), (item.GetProperty("nomeProduto").GetString(), item.GetProperty("codigoBarras").GetString(), Num(item, "precoUnitario"), item.GetProperty("produtoExiste").GetBoolean()));
        Assert.Equal((400, "O produto \"Pulseira\" não existe mais. Recrie o produto para restaurar."), await Erro(loja.Painel.Post($"/api/vendas/{venda}/restaurar")));
        Assert.True((await VendaCruaAsync(venda)).Excluida);

        var recriado = await loja.ProdutoPelaApiAsync("Pulseira Nova", estoque: 5m, codigo: "ABC-1");   // mesmo código, nome diferente
        Assert.True((await loja.Painel.Get("/api/vendas/excluidas")).Json.GetProperty("itens").EnumerateArray().Single().GetProperty("podeRestaurar").GetBoolean());
        (await loja.Painel.Post($"/api/vendas/{venda}/restaurar")).DeveSerSucesso();

        Assert.Equal(3m, await EstoqueAsync(recriado));
        Assert.Equal(recriado, (await VendaCruaAsync(venda)).Itens.Single().ProdutoId);
    }

    [FatoIntegracao]
    public async Task Restaurar_recusa_sem_estoque_sem_baixar_nada_e_venda_que_pagava_agendamento()
    {
        var loja = await NovaAsync();
        var produto = await api.ProdutoAsync(loja.Id, "Bolsa", estoque: 5m);
        var venda = await loja.VenderAsync([CenariosVendas.ItemProduto(produto, 4, 50m)]);
        (await loja.Painel.Delete($"/api/vendas/{venda}")).DeveSerSucesso();
        await api.NoBancoAsync(db => db.Produtos.Where(p => p.Id == produto).ExecuteUpdateAsync(s => s.SetProperty(p => p.Estoque, 1m)));   // alguém vendeu o estoque depois

        Assert.Equal((400, "Estoque insuficiente para refazer a baixa de \"Bolsa\": tem 1 e precisa de 4."), await Erro(loja.Painel.Post($"/api/vendas/{venda}/restaurar")));
        Assert.Equal(1m, await EstoqueAsync(produto));
        Assert.True((await VendaCruaAsync(venda)).Excluida);

        var servico = await loja.ServicoIdAsync("Banho", 80);
        var agendamento = (await loja.AgendarAsync(servico, Datas.Segunda().Hora(9), nomeCliente: "Pet", preco: 80)).Json.GetProperty("id").GetGuid();
        var comAgenda = await loja.VenderAsync([CenariosVendas.ItemServico(servico, 1, 80m, agendamento: agendamento)]);
        (await loja.Painel.Delete($"/api/vendas/{comAgenda}")).DeveSerSucesso();

        var r = await loja.Painel.Post($"/api/vendas/{comAgenda}/restaurar");
        Assert.Equal(400, r.Codigo);
        Assert.Contains("pagava um agendamento", r.Erro);
        var linha = (await loja.Painel.Get("/api/vendas/excluidas")).Json.GetProperty("itens").EnumerateArray().Single(x => Id(x) == comAgenda);
        Assert.False(linha.GetProperty("podeRestaurar").GetBoolean());
    }

    [FatoIntegracao]
    public async Task Restaurar_so_da_propria_loja()
    {
        var loja = await NovaAsync();
        var outra = await NovaAsync();
        var produto = await api.ProdutoAsync(loja.Id, estoque: 5m);
        var venda = await loja.VenderAsync([CenariosVendas.ItemProduto(produto)]);
        (await loja.Painel.Delete($"/api/vendas/{venda}")).DeveSerSucesso();

        Assert.Equal(404, (await outra.Painel.Post($"/api/vendas/{venda}/restaurar")).Codigo);
        Assert.True((await VendaCruaAsync(venda)).Excluida);
    }

    // ═══ Cancelar item ══════════════════════════════════════════════════════

    [FatoIntegracao]
    public async Task Cancelar_item_reduz_o_total_e_o_caixa_devolve_o_estoque_e_grava_dia_e_quem()
    {
        var loja = await NovaAsync();
        var bolsa = await api.ProdutoAsync(loja.Id, "Bolsa", estoque: 10m);
        var colar = await api.ProdutoAsync(loja.Id, "Colar", estoque: 10m);
        var venda = await loja.VenderAsync([CenariosVendas.ItemProduto(bolsa, 2, 50m), CenariosVendas.ItemProduto(colar, 1, 40m)]);   // 140
        var crua = await VendaCruaAsync(venda);

        var r = await loja.Painel.Post($"/api/vendas/{venda}/itens/{ItemDo(crua, "Bolsa")}/cancelar");

        Assert.Equal((200, "Item cancelado. O valor saiu da venda e do caixa, e o estoque voltou."), (r.Codigo, r.Json.GetProperty("mensagem").GetString()));
        Assert.Equal(10m, await EstoqueAsync(bolsa));
        var mov = (await api.MovimentosDoProdutoAsync(bolsa)).Last();
        Assert.Equal(("entrada", 2m, $"Estorno do item cancelado da venda #{venda.ToString()[..8]} - Bolsa"), (mov.Tipo, mov.Quantidade, mov.Observacao));
        Assert.Equal(9m, await EstoqueAsync(colar));   // o outro item segue vendido

        var json = (await loja.Painel.Get($"/api/vendas/{venda}")).Json;
        Assert.Equal((40m, 40m), (Num(json, "total"), Num(json, "totalFinal")));
        var itens = json.GetProperty("itens").EnumerateArray().ToList();
        Assert.Equal(2, itens.Count);   // o cancelado continua na venda
        var cancelado = itens.Single(i => i.GetProperty("cancelado").GetBoolean());
        Assert.Equal(("Bolsa", 100m), (cancelado.GetProperty("nomeProduto").GetString(), Num(cancelado, "subtotal")));
        Assert.False(string.IsNullOrWhiteSpace(cancelado.GetProperty("canceladoPorNome").GetString()));
        Assert.True((DateTime.UtcNow - cancelado.GetProperty("canceladoEm").GetDateTime().ToUniversalTime()).TotalMinutes < 5);

        var nome = await api.NoBancoAsync(db => db.Usuarios.Where(u => u.Id == db.ItensVenda.Where(i => i.VendaId == venda && i.Cancelado).Select(i => i.CanceladoPorUsuarioId!.Value).First()).Select(u => u.Nome).FirstAsync());
        Assert.Equal(nome, cancelado.GetProperty("canceladoPorNome").GetString());

        // relatórios: só o item que valeu
        var resumo = (await loja.Painel.Get("/api/relatorios/resumo")).Json;
        Assert.Equal((40m, 1m, 1), (Num(resumo, "totalVendido"), Num(resumo, "totalItensVendidos"), resumo.GetProperty("totalVendas").GetInt32()));
        var ranking = (await loja.Painel.Get("/api/relatorios/produtos-ranking")).Json.EnumerateArray().Select(x => x.GetProperty("nome").GetString()).ToList();
        Assert.Equal(["Colar"], ranking);
        var hoje = DateTime.UtcNow;
        var dia = (await loja.Painel.Get($"/api/relatorios/fluxo-diario?mes={hoje.Month}&ano={hoje.Year}")).Json.EnumerateArray().Single(d => Num(d, "entradas") > 0);
        Assert.Equal(40m, Num(dia, "entradas"));
    }

    [FatoIntegracao]
    public async Task Cancelar_item_tira_primeiro_da_carteira_depois_das_formas_do_ultimo_para_o_primeiro_e_o_desconto_e_proporcional()
    {
        var loja = await NovaAsync();
        var cliente = await loja.ClienteIdAsync("Fiado");
        var a = await api.ProdutoAsync(loja.Id, "Item A", estoque: 10m);
        var b = await api.ProdutoAsync(loja.Id, "Item B", estoque: 10m);
        // total 100 (A 60 + B 40), desconto 10 → 90 a pagar: dinheiro 20 + pix 30 + carteira 40
        var venda = await VenderComFormasAsync(loja, [CenariosVendas.ItemProduto(a, 1, 60m), CenariosVendas.ItemProduto(b, 1, 40m)],
            Formas(("dinheiro", 20m), ("pix", 30m), ("carteira", 40m)), cliente, desconto: 10m);
        var crua = await VendaCruaAsync(venda);

        // cancelar B (40): desconto proporcional 4, abate 36 → tudo da carteira (40 → 4)
        (await loja.Painel.Post($"/api/vendas/{venda}/itens/{ItemDo(crua, "Item B")}/cancelar")).DeveSerSucesso();
        var v = await VendaCruaAsync(venda);
        Assert.Equal((60m, 6m, 54m), (v.Total, v.Desconto, v.TotalFinal));
        Assert.Equal(Formas(("dinheiro", 20m), ("pix", 30m), ("carteira", 4m)).Replace(" ", ""), v.FormasPagamento);
        Assert.Equal(4m, v.ValorCarteira);
        Assert.Equal(4m, Assert.Single(await CarteiraDaVendaAsync(venda)).Valor);
        var itemB = v.Itens.Single(i => i.NomeProduto == "Item B");
        Assert.Equal((36m, 4m), (itemB.CanceladoValor, itemB.CanceladoDesconto));
    }

    [FatoIntegracao]
    public async Task Cancelar_item_alem_da_carteira_tira_das_formas_do_ultimo_para_o_primeiro_e_zera_a_carteira()
    {
        var loja = await NovaAsync();
        var cliente = await loja.ClienteIdAsync("Fiado 2");
        var a = await api.ProdutoAsync(loja.Id, "Item A", estoque: 10m);
        var b = await api.ProdutoAsync(loja.Id, "Item B", estoque: 10m);
        // 100 + 50 = 150: dinheiro 40 + pix 60 + carteira 50
        var venda = await VenderComFormasAsync(loja, [CenariosVendas.ItemProduto(a, 1, 100m), CenariosVendas.ItemProduto(b, 1, 50m)],
            Formas(("dinheiro", 40m), ("pix", 60m), ("carteira", 50m)), cliente);
        var crua = await VendaCruaAsync(venda);

        // cancelar A (100): carteira 50 + pix 50 (dos 60)
        (await loja.Painel.Post($"/api/vendas/{venda}/itens/{ItemDo(crua, "Item A")}/cancelar")).DeveSerSucesso();

        var v = await VendaCruaAsync(venda);
        Assert.Equal(50m, v.TotalFinal);
        Assert.Equal(Formas(("dinheiro", 40m), ("pix", 10m)), v.FormasPagamento);
        Assert.Null(v.ValorCarteira);
        Assert.Empty(await CarteiraDaVendaAsync(venda));   // a compra zerou e saiu do fiado
    }

    [FatoIntegracao]
    public async Task Cancelar_item_nao_abate_da_carteira_o_que_o_cliente_ja_pagou_o_resto_sai_dos_outros_pagamentos()
    {
        var loja = await NovaAsync();
        var cliente = await loja.ClienteIdAsync("Pagou parte");
        var a = await api.ProdutoAsync(loja.Id, "Item A", estoque: 10m);
        var b = await api.ProdutoAsync(loja.Id, "Item B", estoque: 10m);
        var venda = await VenderComFormasAsync(loja, [CenariosVendas.ItemProduto(a, 1, 80m), CenariosVendas.ItemProduto(b, 1, 20m)],
            Formas(("pix", 40m), ("carteira", 60m)), cliente);
        (await loja.Painel.Post($"/api/clientes/{cliente}/carteira/pagamentos", new { valor = 50m, formaPagamento = "pix", data = DateTime.UtcNow.Date, observacao = "parte", contaBancariaId = (Guid?)null })).DeveSerSucesso();   // saldo 60 → 10
        var crua = await VendaCruaAsync(venda);

        (await loja.Painel.Post($"/api/vendas/{venda}/itens/{ItemDo(crua, "Item A")}/cancelar")).DeveSerSucesso();   // abate 80: carteira só aguenta 10; pix 40; sobra 30 sem onde tirar

        var v = await VendaCruaAsync(venda);
        Assert.Equal(20m, v.TotalFinal);
        Assert.Equal(Formas(("carteira", 50m)), v.FormasPagamento);
        Assert.Equal(50m, Assert.Single(await CarteiraDaVendaAsync(venda)).Valor);   // saldo do cliente não ficou negativo
    }

    [FatoIntegracao]
    public async Task Cancelar_item_devolve_o_credito_de_loja_por_ultimo_e_recalcula_a_comissao()
    {
        var loja = await NovaAsync();
        var cliente = await loja.ClienteIdAsync("Com crédito");
        var a = await api.ProdutoAsync(loja.Id, "Item A", estoque: 10m);
        var b = await api.ProdutoAsync(loja.Id, "Item B", estoque: 10m);
        var vendedor = (await loja.NovoFuncionarioAsync("Vendedor", 10m, comissaoVendas: true, percentualVendas: 10m)).Json.GetProperty("id").GetGuid();
        await api.DarCreditoAsync(cliente, 50m);
        var venda = await VenderComFormasAsync(loja, [CenariosVendas.ItemProduto(a, 1, 100m), CenariosVendas.ItemProduto(b, 1, 20m)], Formas(("pix", 70m)), cliente, credito: 50m, funcionario: vendedor);   // 120: crédito 50 + pix 70
        var crua = await VendaCruaAsync(venda);
        Assert.Equal(0m, await api.CreditoDoClienteAsync(cliente));

        (await loja.Painel.Post($"/api/vendas/{venda}/itens/{ItemDo(crua, "Item A")}/cancelar")).DeveSerSucesso();   // abate 100: pix 70 + crédito 30

        var v = await VendaCruaAsync(venda);
        Assert.Equal((20m, 20m), (v.Total, v.TotalFinal));
        Assert.Equal("[]", v.FormasPagamento);   // o pix zerou: continua com o JSON, vazio
        Assert.Equal(20m, v.CreditoUsado);
        Assert.Equal(30m, await api.CreditoDoClienteAsync(cliente));
        var comissao = await api.NoBancoAsync(db => db.ComissoesFuncionario.AsNoTracking().SingleAsync(c => c.OrigemId == venda));
        Assert.Equal((20m, 2m), (comissao.ValorServico, comissao.ValorComissao));
    }

    [FatoIntegracao]
    public async Task Cancelar_item_recusa_o_unico_o_ja_cancelado_servico_nota_autorizada_comissao_paga_outra_loja_e_operador()
    {
        var loja = await NovaAsync();
        var outra = await NovaAsync();
        var operador = await api.OperadorAsync(loja);
        var a = await api.ProdutoAsync(loja.Id, "Item A", estoque: 10m);
        var b = await api.ProdutoAsync(loja.Id, "Item B", estoque: 10m);
        var servico = await loja.ServicoIdAsync("Banho", 80);

        var unico = await loja.VenderAsync([CenariosVendas.ItemProduto(a, 1, 50m)]);
        var cUnico = await VendaCruaAsync(unico);
        Assert.Equal((400, "Este é o único item da venda. Exclua a venda inteira."), await Erro(loja.Painel.Post($"/api/vendas/{unico}/itens/{cUnico.Itens.Single().Id}/cancelar")));

        var dupla = await loja.VenderAsync([CenariosVendas.ItemProduto(a, 1, 50m), CenariosVendas.ItemProduto(b, 1, 30m), CenariosVendas.ItemServico(servico, 1, 80m)]);
        var cDupla = await VendaCruaAsync(dupla);
        var itemA = ItemDo(cDupla, "Item A");
        Assert.Equal(403, (await operador.Post($"/api/vendas/{dupla}/itens/{itemA}/cancelar")).Codigo);
        Assert.Equal(404, (await outra.Painel.Post($"/api/vendas/{dupla}/itens/{itemA}/cancelar")).Codigo);
        Assert.Equal(404, (await loja.Painel.Post($"/api/vendas/{dupla}/itens/{Guid.NewGuid()}/cancelar")).Codigo);
        Assert.Equal((400, "Só dá para cancelar item de produto."), await Erro(loja.Painel.Post($"/api/vendas/{dupla}/itens/{ItemDo(cDupla, "Banho")}/cancelar")));

        (await loja.Painel.Post($"/api/vendas/{dupla}/itens/{itemA}/cancelar")).DeveSerSucesso();
        Assert.Equal((400, "Este item já está cancelado."), await Erro(loja.Painel.Post($"/api/vendas/{dupla}/itens/{itemA}/cancelar")));

        // nota autorizada
        var comNota = await loja.VenderAsync([CenariosVendas.ItemProduto(a, 1, 50m), CenariosVendas.ItemProduto(b, 1, 30m)]);
        await api.NoBancoAsync(async db => { db.EmissoesFiscais.Add(new EmissaoFiscal { LojaId = loja.Id, VendaId = comNota, Status = "autorizada" }); await db.SaveChangesAsync(); });
        var cNota = await VendaCruaAsync(comNota);
        Assert.Equal((400, "Não é possível cancelar o item: já existe uma nota fiscal autorizada para esta venda. Cancele a nota antes."), await Erro(loja.Painel.Post($"/api/vendas/{comNota}/itens/{ItemDo(cNota, "Item A")}/cancelar")));

        // comissão já paga
        var vendedor = (await loja.NovoFuncionarioAsync("Vendedor", 10m, comissaoVendas: true, percentualVendas: 10m)).Json.GetProperty("id").GetGuid();
        var comComissao = await loja.VenderAsync([CenariosVendas.ItemProduto(a, 1, 50m), CenariosVendas.ItemProduto(b, 1, 30m)], funcionario: vendedor);
        await api.NoBancoAsync(db => db.ComissoesFuncionario.Where(c => c.OrigemId == comComissao).ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, "pago")));
        var cCom = await VendaCruaAsync(comComissao);
        Assert.Equal((400, "Não é possível cancelar o item: a comissão desta venda já foi paga."), await Erro(loja.Painel.Post($"/api/vendas/{comComissao}/itens/{ItemDo(cCom, "Item A")}/cancelar")));
        Assert.All((await VendaCruaAsync(comComissao)).Itens, i => Assert.False(i.Cancelado));
    }

    [FatoIntegracao]
    public async Task Cancelar_item_de_variacao_devolve_para_a_variacao_do_item()
    {
        var loja = await NovaAsync();
        var camisa = await api.ProdutoAsync(loja.Id, "Camisa", estoque: 0m);
        var azul = await api.VariacaoAsync(camisa, "M", "Azul", estoque: 5);
        var verde = await api.VariacaoAsync(camisa, "G", "Verde", estoque: 5);
        var outro = await api.ProdutoAsync(loja.Id, "Meia", estoque: 5m);
        var venda = await loja.VenderAsync([CenariosVendas.ItemProduto(camisa, 2, 60m, azul), CenariosVendas.ItemProduto(outro, 1, 10m)]);
        Assert.Equal(3, (await api.VariacaoNoBancoAsync(azul)).Estoque);

        (await loja.Painel.Post($"/api/vendas/{venda}/itens/{ItemDo(await VendaCruaAsync(venda), "Camisa (M / Azul)")}/cancelar")).DeveSerSucesso();

        Assert.Equal((5, 5), ((await api.VariacaoNoBancoAsync(azul)).Estoque, (await api.VariacaoNoBancoAsync(verde)).Estoque));
        Assert.Equal(0m, await EstoqueAsync(camisa));   // o produto pai não recebeu nada

        var desfazer = await loja.Painel.Post($"/api/vendas/{venda}/itens/{ItemDo(await VendaCruaAsync(venda), "Camisa (M / Azul)")}/restaurar");
        desfazer.DeveSerSucesso();
        Assert.Equal(3, (await api.VariacaoNoBancoAsync(azul)).Estoque);
    }

    [FatoIntegracao]
    public async Task Cancelar_item_de_kit_devolve_os_componentes_e_o_brinde_perde_o_registro_no_cliente()
    {
        var loja = await NovaAsync();
        var brinco = await api.ProdutoAsync(loja.Id, "Brinco", estoque: 10m);
        var colar = await api.ProdutoAsync(loja.Id, "Colar", estoque: 6m);
        var kit = await loja.KitPelaApiAsync("Kit Verão", 100m, (brinco, 2m), (colar, 1m));
        var cliente = await loja.ClienteIdAsync("Brinde");
        var mimo = await api.ProdutoAsync(loja.Id, "Mimo", estoque: 5m);
        var venda = await loja.VenderAsync([CenariosVendas.ItemProduto(kit, 3, 100m), CenariosVendas.ItemBrinde(mimo, 1)], cliente);
        Assert.Equal((4m, 3m, 4m), (await EstoqueAsync(brinco), await EstoqueAsync(colar), await EstoqueAsync(mimo)));
        var crua = await VendaCruaAsync(venda);

        (await loja.Painel.Post($"/api/vendas/{venda}/itens/{ItemDo(crua, "Kit Verão")}/cancelar")).DeveSerSucesso();
        Assert.Equal((10m, 6m), (await EstoqueAsync(brinco), await EstoqueAsync(colar)));
        Assert.Equal(1, await api.NoBancoAsync(db => db.Bonificacoes.CountAsync(b => b.VendaId == venda)));

        // cancelar o brinde (a venda ainda tem item ativo? não: só o brinde) → o único ativo é recusado
        Assert.Equal((400, "Este é o único item da venda. Exclua a venda inteira."), await Erro(loja.Painel.Post($"/api/vendas/{venda}/itens/{ItemDo(crua, "Mimo")}/cancelar")));

        // desfazer o kit: baixa de novo cada componente
        (await loja.Painel.Post($"/api/vendas/{venda}/itens/{ItemDo(crua, "Kit Verão")}/restaurar")).DeveSerSucesso();
        Assert.Equal((4m, 3m), (await EstoqueAsync(brinco), await EstoqueAsync(colar)));
        Assert.Equal(300m, (await VendaCruaAsync(venda)).TotalFinal);

        // com o kit de volta, o brinde pode ser cancelado: some o registro no cliente e o estoque volta
        (await loja.Painel.Post($"/api/vendas/{venda}/itens/{ItemDo(crua, "Mimo")}/cancelar")).DeveSerSucesso();
        Assert.Equal(5m, await EstoqueAsync(mimo));
        Assert.Equal(0, await api.NoBancoAsync(db => db.Bonificacoes.CountAsync(b => b.VendaId == venda)));
        (await loja.Painel.Post($"/api/vendas/{venda}/itens/{ItemDo(crua, "Mimo")}/restaurar")).DeveSerSucesso();
        Assert.Equal(4m, await EstoqueAsync(mimo));
        Assert.Equal(1, await api.NoBancoAsync(db => db.Bonificacoes.CountAsync(b => b.VendaId == venda)));
    }

    [FatoIntegracao]
    public async Task Excluir_venda_com_item_ja_cancelado_nao_devolve_o_estoque_dele_duas_vezes_e_restaurar_so_baixa_o_que_vale()
    {
        var loja = await NovaAsync();
        var a = await api.ProdutoAsync(loja.Id, "Item A", estoque: 10m);
        var b = await api.ProdutoAsync(loja.Id, "Item B", estoque: 10m);
        var venda = await loja.VenderAsync([CenariosVendas.ItemProduto(a, 3, 10m), CenariosVendas.ItemProduto(b, 2, 10m)]);
        (await loja.Painel.Post($"/api/vendas/{venda}/itens/{ItemDo(await VendaCruaAsync(venda), "Item A")}/cancelar")).DeveSerSucesso();
        Assert.Equal((10m, 8m), (await EstoqueAsync(a), await EstoqueAsync(b)));

        (await loja.Painel.Delete($"/api/vendas/{venda}")).DeveSerSucesso();
        Assert.Equal((10m, 10m), (await EstoqueAsync(a), await EstoqueAsync(b)));   // A não voltou de novo

        (await loja.Painel.Post($"/api/vendas/{venda}/restaurar")).DeveSerSucesso();
        Assert.Equal((10m, 8m), (await EstoqueAsync(a), await EstoqueAsync(b)));    // o item cancelado segue cancelado
        Assert.True((await VendaCruaAsync(venda)).Itens.Single(i => i.NomeProduto == "Item A").Cancelado);
    }

    // ═══ Desfazer o cancelamento ════════════════════════════════════════════

    [FatoIntegracao]
    public async Task Desfazer_cancelamento_repoe_total_formas_carteira_credito_comissao_e_estoque_exatamente_como_estavam()
    {
        var loja = await NovaAsync();
        var cliente = await loja.ClienteIdAsync("Desfaz");
        var a = await api.ProdutoAsync(loja.Id, "Item A", estoque: 10m);
        var b = await api.ProdutoAsync(loja.Id, "Item B", estoque: 10m);
        var vendedor = (await loja.NovoFuncionarioAsync("Vendedor", 10m, comissaoVendas: true, percentualVendas: 10m)).Json.GetProperty("id").GetGuid();
        await api.DarCreditoAsync(cliente, 30m);
        var venda = await VenderComFormasAsync(loja, [CenariosVendas.ItemProduto(a, 2, 60m), CenariosVendas.ItemProduto(b, 1, 40m)],
            Formas(("dinheiro", 20m), ("pix", 30m), ("carteira", 40m)), cliente, desconto: 20m, credito: 30m, funcionario: vendedor);   // 160 − 20 = 140; − 30 crédito = 110 (20+30+40=90?) ver abaixo
        var antes = await VendaCruaAsync(venda);
        var comissaoAntes = await api.NoBancoAsync(db => db.ComissoesFuncionario.AsNoTracking().SingleAsync(c => c.OrigemId == venda));
        var itemA = ItemDo(antes, "Item A");

        (await loja.Painel.Post($"/api/vendas/{venda}/itens/{itemA}/cancelar")).DeveSerSucesso();
        var meio = await VendaCruaAsync(venda);
        Assert.NotEqual(antes.TotalFinal, meio.TotalFinal);

        var r = await loja.Painel.Post($"/api/vendas/{venda}/itens/{itemA}/restaurar");

        Assert.Equal((200, "Item restaurado. O valor voltou para a venda e para o caixa, e o estoque foi baixado de novo."), (r.Codigo, r.Json.GetProperty("mensagem").GetString()));
        var depois = await VendaCruaAsync(venda);
        Assert.Equal((antes.Total, antes.Desconto, antes.TotalFinal, antes.ValorCarteira, antes.CreditoUsado),
                     (depois.Total, depois.Desconto, depois.TotalFinal, depois.ValorCarteira, depois.CreditoUsado));
        Assert.Equal(Normaliza(antes.FormasPagamento), Normaliza(depois.FormasPagamento));
        var itemDepois = depois.Itens.Single(i => i.Id == itemA);
        Assert.False(itemDepois.Cancelado);
        Assert.Null(itemDepois.CanceladoEm);
        Assert.Null(itemDepois.CanceladoPorNome);
        Assert.Equal((8m, 9m), (await EstoqueAsync(a), await EstoqueAsync(b)));
        Assert.Equal(0m, await api.CreditoDoClienteAsync(cliente));
        Assert.Equal(antes.ValorCarteira, Assert.Single(await CarteiraDaVendaAsync(venda)).Valor);
        var comissaoDepois = await api.NoBancoAsync(db => db.ComissoesFuncionario.AsNoTracking().SingleAsync(c => c.OrigemId == venda));
        Assert.Equal((comissaoAntes.ValorServico, comissaoAntes.ValorComissao), (comissaoDepois.ValorServico, comissaoDepois.ValorComissao));
        Assert.Equal((400, "Este item não está cancelado."), await Erro(loja.Painel.Post($"/api/vendas/{venda}/itens/{itemA}/restaurar")));
    }

    private static string? Normaliza(string? json) => json is null ? null : string.Join("|", JsonDocument.Parse(json).RootElement.EnumerateArray().Select(e => $"{e.GetProperty("forma").GetString()}={e.GetProperty("valor").GetDecimal()}").Order());

    [FatoIntegracao]
    public async Task Desfazer_cancelamento_recusa_sem_estoque_nota_autorizada_e_produto_que_nao_existe_mais()
    {
        var loja = await NovaAsync();
        var a = await api.ProdutoAsync(loja.Id, "Item A", estoque: 5m);
        var b = await api.ProdutoAsync(loja.Id, "Item B", estoque: 5m);
        var venda = await loja.VenderAsync([CenariosVendas.ItemProduto(a, 4, 10m), CenariosVendas.ItemProduto(b, 1, 10m)]);
        var itemA = ItemDo(await VendaCruaAsync(venda), "Item A");
        (await loja.Painel.Post($"/api/vendas/{venda}/itens/{itemA}/cancelar")).DeveSerSucesso();

        await api.NoBancoAsync(db => db.Produtos.Where(p => p.Id == a).ExecuteUpdateAsync(s => s.SetProperty(p => p.Estoque, 1m)));
        Assert.Equal((400, "Estoque insuficiente para refazer a baixa de \"Item A\": tem 1 e precisa de 4."), await Erro(loja.Painel.Post($"/api/vendas/{venda}/itens/{itemA}/restaurar")));
        Assert.True((await VendaCruaAsync(venda)).Itens.Single(i => i.Id == itemA).Cancelado);

        // produto excluído do cadastro (o item cancelado não conta como venda)
        (await loja.Painel.Delete($"{Rota}/{a}")).DeveSerSucesso();
        var lista = (await loja.Painel.Get("/api/vendas/excluidas")).Json.GetProperty("itens").EnumerateArray().Single();
        Assert.Equal("item_cancelado", lista.GetProperty("situacao").GetString());
        var item = lista.GetProperty("itens").EnumerateArray().Single(i => i.GetProperty("cancelado").GetBoolean());
        Assert.Equal((false, false), (item.GetProperty("produtoExiste").GetBoolean(), item.GetProperty("podeRestaurar").GetBoolean()));
        Assert.Equal("O produto \"Item A\" não existe mais. Recrie o produto para restaurar.", item.GetProperty("motivoNaoRestaura").GetString());
        Assert.Equal((400, "O produto \"Item A\" não existe mais. Recrie o produto para restaurar."), await Erro(loja.Painel.Post($"/api/vendas/{venda}/itens/{itemA}/restaurar")));

        // nota autorizada depois do cancelamento
        var comNota = await loja.VenderAsync([CenariosVendas.ItemProduto(b, 1, 10m), CenariosVendas.ItemProduto(b, 1, 10m)]);
        var itemNota = (await VendaCruaAsync(comNota)).Itens.First().Id;
        (await loja.Painel.Post($"/api/vendas/{comNota}/itens/{itemNota}/cancelar")).DeveSerSucesso();
        await api.NoBancoAsync(async db => { db.EmissoesFiscais.Add(new EmissaoFiscal { LojaId = loja.Id, VendaId = comNota, Status = "autorizada" }); await db.SaveChangesAsync(); });
        Assert.Equal((400, "Não é possível restaurar o item: já existe uma nota fiscal autorizada para esta venda. Cancele a nota antes."), await Erro(loja.Painel.Post($"/api/vendas/{comNota}/itens/{itemNota}/restaurar")));
    }

    // ═══ Vendas do produto e resolver em lote ═══════════════════════════════

    [FatoIntegracao]
    public async Task Excluir_produto_com_venda_continua_recusado_e_as_vendas_do_produto_sao_listadas_paginadas()
    {
        var loja = await NovaAsync();
        var outra = await NovaAsync();
        var produto = await api.ProdutoAsync(loja.Id, "Bolsa", estoque: 50m);
        var outroProduto = await api.ProdutoAsync(loja.Id, "Colar", estoque: 50m);
        var cliente = await loja.ClienteIdAsync("Ana");
        var vendas = new List<Guid>();
        for (var i = 0; i < 5; i++) vendas.Add(await loja.VenderAsync([CenariosVendas.ItemProduto(produto, 1, 10m + i), CenariosVendas.ItemProduto(outroProduto, 1, 5m)], i == 0 ? cliente : null,
            data: DateTime.UtcNow.Date.AddDays(-i)));
        await loja.VenderAsync([CenariosVendas.ItemProduto(outroProduto, 1, 5m)]);   // sem o produto

        Assert.Equal(400, (await loja.Painel.Delete($"{Rota}/{produto}")).Codigo);

        var p1 = (await Ok(loja.Painel.Get($"/api/vendas/por-produto/{produto}?pagina=1&tamanho=2"))).Json;
        Assert.Equal((5, 2, 1, 2), (p1.GetProperty("total").GetInt32(), p1.GetProperty("itens").GetArrayLength(), p1.GetProperty("pagina").GetInt32(), p1.GetProperty("tamanho").GetInt32()));
        var primeira = p1.GetProperty("itens").EnumerateArray().First();
        Assert.Equal((vendas[0], "Ana", "Bolsa", 10m, 1m, 2, true), (primeira.GetProperty("vendaId").GetGuid(), primeira.GetProperty("nomeCliente").GetString(), primeira.GetProperty("nomeProduto").GetString(),
            Num(primeira, "precoUnitario"), Num(primeira, "quantidade"), primeira.GetProperty("itensAtivos").GetInt32(), primeira.GetProperty("podeCancelarItem").GetBoolean()));
        var ultima = (await Ok(loja.Painel.Get($"/api/vendas/por-produto/{produto}?pagina=3&tamanho=2"))).Json;
        Assert.Equal(1, ultima.GetProperty("itens").GetArrayLength());

        Assert.Equal(404, (await outra.Painel.Get($"/api/vendas/por-produto/{produto}")).Codigo);   // produto de outra loja
        Assert.Equal(0, (await loja.Painel.Get($"/api/vendas/por-produto/{Guid.NewGuid()}")).Codigo - 404);
    }

    [FatoIntegracao]
    public async Task Cancelar_o_item_em_lote_libera_o_produto_para_excluir_e_as_vendas_continuam_com_os_outros_itens()
    {
        var loja = await NovaAsync();
        var produto = await api.ProdutoAsync(loja.Id, "Bolsa", estoque: 20m);
        var colar = await api.ProdutoAsync(loja.Id, "Colar", estoque: 20m);
        var v1 = await loja.VenderAsync([CenariosVendas.ItemProduto(produto, 2, 50m), CenariosVendas.ItemProduto(colar, 1, 5m)], data: DateTime.UtcNow.Date.AddMonths(-1));   // do mês passado
        var v2 = await loja.VenderAsync([CenariosVendas.ItemProduto(produto, 1, 50m), CenariosVendas.ItemProduto(colar, 1, 5m)]);
        Assert.Equal(400, (await loja.Painel.Delete($"{Rota}/{produto}")).Codigo);

        var r = await loja.Painel.Post("/api/vendas/lote/cancelar-item", new { produtoId = produto, vendaIds = new[] { v1, v2 } });

        Assert.Equal(200, r.Codigo);
        Assert.Equal((2, 0), (r.Json.GetProperty("feitas").GetInt32(), r.Json.GetProperty("falhas").GetInt32()));
        Assert.Equal(20m, await EstoqueAsync(produto));
        Assert.Equal((5m, 5m), ((await VendaCruaAsync(v1)).TotalFinal, (await VendaCruaAsync(v2)).TotalFinal));
        Assert.Equal(0, (await Ok(loja.Painel.Get($"/api/vendas/por-produto/{produto}"))).Json.GetProperty("total").GetInt32());

        (await loja.Painel.Delete($"{Rota}/{produto}")).DeveSerSucesso();

        // as vendas seguem com o item riscado (o produto não existe mais) e aparecem em "vendas excluídas" como item cancelado
        var lista = (await loja.Painel.Get("/api/vendas/excluidas")).Json.GetProperty("itens").EnumerateArray().ToList();
        Assert.Equal(new[] { v1, v2 }.Order(), lista.Select(Id).Order());
        Assert.All(lista, l => Assert.Equal("item_cancelado", l.GetProperty("situacao").GetString()));
        var venda = (await loja.Painel.Get($"/api/vendas/{v1}")).Json;
        Assert.Contains(venda.GetProperty("itens").EnumerateArray(), i => i.GetProperty("cancelado").GetBoolean() && i.GetProperty("nomeProduto").GetString() == "Bolsa");
    }

    [FatoIntegracao]
    public async Task Excluir_vendas_em_lote_vale_para_qualquer_mes_trata_cada_venda_sozinha_e_informa_as_que_falharam()
    {
        var loja = await NovaAsync();
        var outra = await NovaAsync();
        var produto = await api.ProdutoAsync(loja.Id, "Bolsa", estoque: 20m);
        var daOutra = await api.ProdutoAsync(outra.Id, "Bolsa", estoque: 20m);
        var antiga = await loja.VenderAsync([CenariosVendas.ItemProduto(produto, 1, 50m)], data: DateTime.UtcNow.Date.AddMonths(-2));
        var normal = await loja.VenderAsync([CenariosVendas.ItemProduto(produto, 1, 50m)]);
        var comNota = await loja.VenderAsync([CenariosVendas.ItemProduto(produto, 1, 50m)]);
        var alheia = await outra.VenderAsync([CenariosVendas.ItemProduto(daOutra, 1, 50m)]);
        await api.NoBancoAsync(async db => { db.EmissoesFiscais.Add(new EmissaoFiscal { LojaId = loja.Id, VendaId = comNota, Status = "autorizada" }); await db.SaveChangesAsync(); });

        var r = await loja.Painel.Post("/api/vendas/lote/excluir", new { vendaIds = new[] { antiga, normal, comNota, alheia, Guid.NewGuid() } });

        Assert.Equal(200, r.Codigo);
        Assert.Equal((2, 3), (r.Json.GetProperty("feitas").GetInt32(), r.Json.GetProperty("falhas").GetInt32()));
        var res = r.Json.GetProperty("resultados").EnumerateArray().ToDictionary(x => x.GetProperty("vendaId").GetGuid());
        Assert.True(res[antiga].GetProperty("sucesso").GetBoolean());
        Assert.True(res[normal].GetProperty("sucesso").GetBoolean());
        Assert.StartsWith("Não é possível excluir: já existe uma nota fiscal autorizada", res[comNota].GetProperty("mensagem").GetString());
        Assert.Equal("Venda não encontrada.", res[alheia].GetProperty("mensagem").GetString());
        Assert.True((await VendaCruaAsync(antiga)).Excluida);
        Assert.False((await VendaCruaAsync(comNota)).Excluida);
        Assert.False((await VendaCruaAsync(alheia)).Excluida);
        Assert.Equal(19m, await EstoqueAsync(produto));   // 20 − 3 vendas + 2 devolvidas (a da nota e a alheia não foram excluídas)
    }

    [FatoIntegracao]
    public async Task Lote_cancelar_item_que_falha_numa_venda_nao_deixa_nada_alterado_nela_e_avisa_quando_a_venda_nao_tem_o_produto()
    {
        var loja = await NovaAsync();
        var bolsa = await api.ProdutoAsync(loja.Id, "Bolsa", estoque: 20m);
        var colar = await api.ProdutoAsync(loja.Id, "Colar", estoque: 20m);
        var duasLinhas = await loja.VenderAsync([CenariosVendas.ItemProduto(bolsa, 1, 50m), CenariosVendas.ItemProduto(bolsa, 1, 50m)]);   // só Bolsa: cancelar tudo deixaria a venda vazia
        var normal = await loja.VenderAsync([CenariosVendas.ItemProduto(bolsa, 1, 50m), CenariosVendas.ItemProduto(colar, 1, 5m)]);
        var semBolsa = await loja.VenderAsync([CenariosVendas.ItemProduto(colar, 1, 5m)]);
        Assert.Equal(17m, await EstoqueAsync(bolsa));

        var r = await loja.Painel.Post("/api/vendas/lote/cancelar-item", new { produtoId = bolsa, vendaIds = new[] { duasLinhas, normal, semBolsa } });

        Assert.Equal((1, 2), (r.Json.GetProperty("feitas").GetInt32(), r.Json.GetProperty("falhas").GetInt32()));
        var res = r.Json.GetProperty("resultados").EnumerateArray().ToDictionary(x => x.GetProperty("vendaId").GetGuid());
        Assert.Equal("Este é o único item da venda. Exclua a venda inteira.", res[duasLinhas].GetProperty("mensagem").GetString());
        Assert.Equal("Esta venda não tem mais esse produto.", res[semBolsa].GetProperty("mensagem").GetString());
        var intacta = await VendaCruaAsync(duasLinhas);
        Assert.Equal(100m, intacta.TotalFinal);
        Assert.All(intacta.Itens, i => Assert.False(i.Cancelado));
        Assert.Equal(18m, await EstoqueAsync(bolsa));   // só a venda "normal" devolveu 1
    }

    [FatoIntegracao]
    public async Task Restaurar_recusa_se_o_cliente_gastou_o_credito_e_item_de_venda_excluida_ou_de_outra_loja()
    {
        var loja = await NovaAsync();
        var outra = await NovaAsync();
        var cliente = await loja.ClienteIdAsync("Credito");
        var a = await api.ProdutoAsync(loja.Id, "Item A", estoque: 10m);
        var b = await api.ProdutoAsync(loja.Id, "Item B", estoque: 10m);
        await api.DarCreditoAsync(cliente, 30m);
        var venda = await VenderComFormasAsync(loja, [CenariosVendas.ItemProduto(a, 1, 50m), CenariosVendas.ItemProduto(b, 1, 20m)], Formas(("pix", 40m)), cliente, credito: 30m);
        var itemA = ItemDo(await VendaCruaAsync(venda), "Item A");

        (await loja.Painel.Post($"/api/vendas/{venda}/itens/{itemA}/cancelar")).DeveSerSucesso();   // abate 50: pix 40 + 10 de crédito devolvido
        Assert.Equal(404, (await outra.Painel.Post($"/api/vendas/{venda}/itens/{itemA}/restaurar")).Codigo);
        await api.DarCreditoAsync(cliente, 0m);                                                      // cliente gastou o crédito
        Assert.Equal((400, "O cliente não tem mais crédito de loja suficiente para refazer este item."), await Erro(loja.Painel.Post($"/api/vendas/{venda}/itens/{itemA}/restaurar")));
        Assert.True((await VendaCruaAsync(venda)).Itens.Single(i => i.Id == itemA).Cancelado);

        await api.DarCreditoAsync(cliente, 10m);
        (await loja.Painel.Delete($"/api/vendas/{venda}")).DeveSerSucesso();
        Assert.Equal((400, "Esta venda está excluída. Restaure a venda inteira."), await Erro(loja.Painel.Post($"/api/vendas/{venda}/itens/{itemA}/restaurar")));
        await api.DarCreditoAsync(cliente, 0m);
        var r = await loja.Painel.Post($"/api/vendas/{venda}/restaurar");
        Assert.Equal(400, r.Codigo);
        Assert.StartsWith("O cliente só tem R$ 0,00 de crédito de loja", r.Erro.Replace("\u00a0", " "));
    }

    [FatoIntegracao]
    public async Task Lote_valida_o_pedido()
    {
        var loja = await NovaAsync();
        Assert.Equal((400, "Selecione ao menos uma venda."), await Erro(loja.Painel.Post("/api/vendas/lote/excluir", new { vendaIds = new Guid[0] })));
        Assert.Equal((400, "Informe o produto."), await Erro(loja.Painel.Post("/api/vendas/lote/cancelar-item", new { vendaIds = new[] { Guid.NewGuid() } })));
        Assert.Equal((400, "Selecione no máximo 200 vendas por vez."), await Erro(loja.Painel.Post("/api/vendas/lote/excluir", new { vendaIds = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToArray() })));
    }

    [FatoIntegracao]
    public async Task Excluir_a_venda_so_com_o_item_do_produto_e_o_produto_depois_sao_possiveis_no_mesmo_fluxo()
    {
        var loja = await NovaAsync();
        var produto = await api.ProdutoAsync(loja.Id, "Bolsa", estoque: 20m);
        var venda = await loja.VenderAsync([CenariosVendas.ItemProduto(produto, 1, 50m)], data: DateTime.UtcNow.Date.AddMonths(-1));
        Assert.Equal(400, (await loja.Painel.Delete($"{Rota}/{produto}")).Codigo);

        var r = await loja.Painel.Post("/api/vendas/lote/excluir", new { vendaIds = new[] { venda } });

        Assert.Equal(1, r.Json.GetProperty("feitas").GetInt32());
        (await loja.Painel.Delete($"{Rota}/{produto}")).DeveSerSucesso();
        Assert.Equal(404, (await loja.Painel.Get($"{Rota}/{produto}")).Codigo);
        // a venda excluída segue guardada, agora com o produto sem existir
        Assert.Null((await VendaCruaAsync(venda)).Itens.Single().ProdutoId);
    }
}
