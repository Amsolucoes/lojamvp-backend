using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using static LojaApi.Tests.Suporte.CenariosProdutos;

namespace LojaApi.Tests.Api.VendasTeste;

// Venda de kit no caixa: preço fixo do kit, baixa no estoque de cada componente (com movimento), bloqueio por falta de item e estorno ao excluir a venda.
[Collection(ColecaoApi.Nome)]
public class VendasKitApiTests(ApiFixture api)
{
    private const string Rota = "/api/produtos";

    private Task<LojaTeste> NovaAsync() => api.NovaLojaDeServicosAsync();

    private static decimal Num(JsonElement e, string campo) => e.GetProperty(campo).GetDecimal();

    private async Task<decimal> EstoqueAsync(Guid produto) => (await api.ProdutoDaLojaNoBancoAsync(produto)).Estoque;

    private static async Task<(int, string)> Erro(Task<Resposta> r) { var x = await r; return (x.Codigo, x.Erro); }

    [FatoIntegracao]
    public async Task Vender_kit_cobra_o_preco_do_kit_baixa_cada_componente_e_registra_um_movimento_por_item()
    {
        var loja = await NovaAsync();
        var brinco = await api.ProdutoAsync(loja.Id, "Brinco", estoque: 10m, preco: 30m, custo: 4m);
        var colar = await api.ProdutoAsync(loja.Id, "Colar", estoque: 6m, preco: 60m, custo: 10m);
        var kit = await loja.KitPelaApiAsync("Kit Verão", 100m, (brinco, 2m), (colar, 1m));

        var r = await loja.Painel.Post("/api/vendas", CenariosVendas.CorpoVenda([CenariosVendas.ItemProduto(kit, 3, 100m)]));

        Assert.Equal(201, r.Codigo);
        var venda = r.Json.GetProperty("id").GetGuid();
        Assert.Equal((300m, 300m), (Num(r.Json, "total"), Num(r.Json, "totalFinal")));
        var item = Assert.Single(r.Json.GetProperty("itens").EnumerateArray());
        Assert.Equal((kit, "Kit Verão", 3m, 100m, 300m), (item.GetProperty("produtoId").GetGuid(), item.GetProperty("nomeProduto").GetString(), Num(item, "quantidade"), Num(item, "precoUnitario"), Num(item, "subtotal")));

        Assert.Equal((4m, 3m, 0m), (await EstoqueAsync(brinco), await EstoqueAsync(colar), await EstoqueAsync(kit)));    // 10 − 3×2, 6 − 3×1; o kit não tem estoque
        var prefixo = venda.ToString()[..8];
        var movBrinco = Assert.Single(await api.MovimentosDoProdutoAsync(brinco));
        var movColar = Assert.Single(await api.MovimentosDoProdutoAsync(colar));
        Assert.Equal(("saida", 6m, $"Venda #{prefixo} - Kit Kit Verão (item Brinco)"), (movBrinco.Tipo, movBrinco.Quantidade, movBrinco.Observacao));
        Assert.Equal(("saida", 3m, $"Venda #{prefixo} - Kit Kit Verão (item Colar)"), (movColar.Tipo, movColar.Quantidade, movColar.Observacao));
        Assert.Empty(await api.MovimentosDoProdutoAsync(kit));

        var baixados = await api.NoBancoAsync(db => db.ItensVendaKitComponentes.AsNoTracking().Where(c => c.ItemVenda.VendaId == venda).OrderBy(c => c.NomeProduto).ToListAsync());
        Assert.Equal([("Brinco", 6m, brinco), ("Colar", 3m, colar)], baixados.Select(c => (c.NomeProduto, c.Quantidade, c.ProdutoId)));
    }

    [FatoIntegracao]
    public async Task Estoque_exibido_do_kit_cai_depois_da_venda()
    {
        var loja = await NovaAsync();
        var brinco = await api.ProdutoAsync(loja.Id, "Brinco", estoque: 10m);
        var colar = await api.ProdutoAsync(loja.Id, "Colar", estoque: 6m);
        var kit = await loja.KitPelaApiAsync("Kit", 100m, (brinco, 2m), (colar, 1m));
        Assert.Equal(5m, Num((await loja.Painel.Get($"{Rota}/{kit}")).Json, "estoque"));

        await loja.VenderAsync([CenariosVendas.ItemProduto(kit, 2, 100m)]);                  // brinco 6, colar 4

        Assert.Equal(3m, Num((await loja.Painel.Get($"{Rota}/{kit}")).Json, "estoque"));
    }

    [FatoIntegracao]
    public async Task Vender_kit_sem_estoque_de_um_componente_diz_qual_e_nao_baixa_nada()
    {
        var loja = await NovaAsync();
        var brinco = await api.ProdutoAsync(loja.Id, "Brinco", estoque: 10m);
        var colar = await api.ProdutoAsync(loja.Id, "Colar", estoque: 1m);
        var kit = await loja.KitPelaApiAsync("Kit Verão", 100m, (brinco, 2m), (colar, 1m));
        var comum = await api.ProdutoAsync(loja.Id, "Comum", estoque: 5m);

        var r = await Erro(loja.Painel.Post("/api/vendas", CenariosVendas.CorpoVenda([CenariosVendas.ItemProduto(comum, 1), CenariosVendas.ItemProduto(kit, 2, 100m)])));

        Assert.Equal((400, "Estoque insuficiente para o kit 'Kit Verão': o item 'Colar' tem 1 em estoque e a venda precisa de 2."), r);
        Assert.Equal((10m, 1m, 5m), (await EstoqueAsync(brinco), await EstoqueAsync(colar), await EstoqueAsync(comum)));
        Assert.Empty((await loja.Painel.Get("/api/vendas")).Json.EnumerateArray());
        Assert.Empty(await api.MovimentosDoProdutoAsync(brinco));
    }

    [FatoIntegracao]
    public async Task Vender_o_ultimo_kit_montavel_funciona_e_o_seguinte_e_bloqueado()
    {
        var loja = await NovaAsync();
        var a = await api.ProdutoAsync(loja.Id, "A", estoque: 4m);
        var b = await api.ProdutoAsync(loja.Id, "B", estoque: 9m);
        var kit = await loja.KitPelaApiAsync("Kit", 50m, (a, 2m), (b, 1m));

        Assert.Equal(201, (await loja.Painel.Post("/api/vendas", CenariosVendas.CorpoVenda([CenariosVendas.ItemProduto(kit, 2, 50m)]))).Codigo);
        var depois = await Erro(loja.Painel.Post("/api/vendas", CenariosVendas.CorpoVenda([CenariosVendas.ItemProduto(kit, 1, 50m)])));

        Assert.Equal((400, "Estoque insuficiente para o kit 'Kit': o item 'A' tem 0 em estoque e a venda precisa de 2."), depois);
        Assert.Equal((0m, 7m), (await EstoqueAsync(a), await EstoqueAsync(b)));
    }

    [FatoIntegracao]
    public async Task Kit_e_item_solto_na_mesma_venda_disputam_o_mesmo_estoque()
    {
        var loja = await NovaAsync();
        var brinco = await api.ProdutoAsync(loja.Id, "Brinco", estoque: 3m);
        var colar = await api.ProdutoAsync(loja.Id, "Colar", estoque: 9m);
        var kit = await loja.KitPelaApiAsync("Kit", 50m, (brinco, 2m), (colar, 1m));

        // 2 do kit + 2 soltos = 4 brincos para 3 em estoque
        var recusada = await Erro(loja.Painel.Post("/api/vendas", CenariosVendas.CorpoVenda([CenariosVendas.ItemProduto(kit, 1, 50m), CenariosVendas.ItemProduto(brinco, 2, 30m)])));
        Assert.Equal((400, "Estoque insuficiente para o kit 'Kit': o item 'Brinco' tem 3 em estoque e a venda precisa de 4."), recusada);
        var soltoRecusado = await Erro(loja.Painel.Post("/api/vendas", CenariosVendas.CorpoVenda([CenariosVendas.ItemProduto(brinco, 2, 30m), CenariosVendas.ItemProduto(kit, 1, 50m)])));
        Assert.Equal((400, "Estoque insuficiente para o kit 'Kit': o item 'Brinco' tem 3 em estoque e a venda precisa de 4."), soltoRecusado);
        Assert.Equal(3m, await EstoqueAsync(brinco));

        var ok = await loja.Painel.Post("/api/vendas", CenariosVendas.CorpoVenda([CenariosVendas.ItemProduto(kit, 1, 50m), CenariosVendas.ItemProduto(brinco, 1, 30m)]));
        Assert.Equal(201, ok.Codigo);
        Assert.Equal(0m, await EstoqueAsync(brinco));
    }

    [FatoIntegracao]
    public async Task Dois_itens_do_mesmo_kit_na_venda_somam_o_consumo()
    {
        var loja = await NovaAsync();
        var a = await api.ProdutoAsync(loja.Id, "A", estoque: 3m);
        var b = await api.ProdutoAsync(loja.Id, "B", estoque: 3m);
        var kit = await loja.KitPelaApiAsync("Kit", 50m, (a, 2m), (b, 1m));

        var r = await Erro(loja.Painel.Post("/api/vendas", CenariosVendas.CorpoVenda([CenariosVendas.ItemProduto(kit, 1, 50m), CenariosVendas.ItemProduto(kit, 1, 50m)])));

        Assert.Equal((400, "Estoque insuficiente para o kit 'Kit': o item 'A' tem 3 em estoque e a venda precisa de 4."), r);
        Assert.Equal((3m, 3m), (await EstoqueAsync(a), await EstoqueAsync(b)));
    }

    [FatoIntegracao]
    public async Task Kit_com_o_mesmo_produto_em_duas_linhas_baixa_a_soma()
    {
        var loja = await NovaAsync();
        var brinco = await api.ProdutoAsync(loja.Id, "Brinco", estoque: 10m);
        var anel = await api.ProdutoAsync(loja.Id, "Anel", estoque: 10m);
        var kit = await loja.KitPelaApiAsync("Kit", 50m, (brinco, 2m), (anel, 1m), (brinco, 1m));

        await loja.VenderAsync([CenariosVendas.ItemProduto(kit, 2, 50m)]);

        Assert.Equal((4m, 8m), (await EstoqueAsync(brinco), await EstoqueAsync(anel)));
        var mov = Assert.Single(await api.MovimentosDoProdutoAsync(brinco));              // um movimento por produto, não por linha
        Assert.Equal(6m, mov.Quantidade);
    }

    [FatoIntegracao]
    public async Task Venda_de_kit_valida_inativo_quantidade_variacao_bonificacao_e_componente_inativo()
    {
        var loja = await NovaAsync();
        var a = await api.ProdutoAsync(loja.Id, "A", estoque: 10m);
        var b = await api.ProdutoAsync(loja.Id, "B", estoque: 10m);
        var kit = await loja.KitPelaApiAsync("Kit", 50m, (a, 1m), (b, 1m));
        var kitInativo = await loja.KitPelaApiAsync("Kit Velho", 50m, (a, 1m), (b, 1m));
        (await loja.Painel.Put($"{Rota}/{kitInativo}", CorpoKit("Kit Velho", 50m, [ComponenteKit(a), ComponenteKit(b)], ativo: false))).DeveSerSucesso();
        Task<(int, string)> Tenta(object item) => Erro(loja.Painel.Post("/api/vendas", CenariosVendas.CorpoVenda([item])));

        Assert.Equal((400, "Produto 'Kit Velho' está inativo."), await Tenta(CenariosVendas.ItemProduto(kitInativo, 1, 50m)));
        Assert.Equal((400, "A quantidade de kits deve ser um número inteiro maior que zero."), await Tenta(CenariosVendas.ItemProduto(kit, 1.5m, 50m)));
        Assert.Equal((400, "O kit não tem variações."), await Tenta(CenariosVendas.ItemProduto(kit, 1, 50m, variacao: Guid.NewGuid())));
        Assert.Equal((400, "Bonificação não vale para kit."), await Tenta(CenariosVendas.ItemBrinde(kit, 1)));

        // item do kit inativado por fora (pelo banco): a venda diz qual item
        await api.NoBancoAsync(db => db.Produtos.Where(p => p.Id == b).ExecuteUpdateAsync(s => s.SetProperty(p => p.Ativo, false)));
        Assert.Equal((400, "O item 'B' do kit 'Kit' está inativo."), await Tenta(CenariosVendas.ItemProduto(kit, 1, 50m)));
        Assert.Equal(10m, await EstoqueAsync(a));
    }

    [FatoIntegracao]
    public async Task Excluir_venda_de_kit_devolve_os_componentes_mesmo_se_o_kit_mudou_depois()
    {
        var loja = await NovaAsync();
        var brinco = await api.ProdutoAsync(loja.Id, "Brinco", estoque: 10m);
        var colar = await api.ProdutoAsync(loja.Id, "Colar", estoque: 10m);
        var anel = await api.ProdutoAsync(loja.Id, "Anel", estoque: 10m);
        var kit = await loja.KitPelaApiAsync("Kit", 100m, (brinco, 2m), (colar, 1m));
        var venda = await loja.VenderAsync([CenariosVendas.ItemProduto(kit, 3, 100m)]);
        Assert.Equal((4m, 7m), (await EstoqueAsync(brinco), await EstoqueAsync(colar)));

        // a composição do kit muda depois da venda
        (await loja.Painel.Put($"{Rota}/{kit}", CorpoKit("Kit", 100m, [ComponenteKit(colar, 5m), ComponenteKit(anel)]))).DeveSerSucesso();
        Assert.Equal(400, (await loja.Painel.Delete($"{Rota}/{brinco}")).Codigo);          // saiu do kit, mas já foi vendido dentro dele: só inativar
        var r = await loja.Painel.Delete($"/api/vendas/{venda}");

        Assert.Equal(200, r.Codigo);
        Assert.Equal((10m, 10m, 10m, 0m), (await EstoqueAsync(brinco), await EstoqueAsync(colar), await EstoqueAsync(anel), await EstoqueAsync(kit)));
        var estornoBrinco = (await api.MovimentosDoProdutoAsync(brinco)).Last();
        Assert.Equal(("entrada", 6m, $"Estorno da venda #{venda.ToString()[..8]} (excluída) - Kit Kit (item Brinco)"), (estornoBrinco.Tipo, estornoBrinco.Quantidade, estornoBrinco.Observacao));
        Assert.Empty(await api.MovimentosDoProdutoAsync(kit));
        // a venda excluída continua guardada (para restaurar) com o que o kit baixou; as consultas normais não a enxergam
        Assert.Equal(0, await api.NoBancoAsync(db => db.ItensVendaKitComponentes.CountAsync(c => c.ItemVenda.VendaId == venda)));
        Assert.Equal(2, await api.NoBancoAsync(db => db.ItensVendaKitComponentes.IgnoreQueryFilters().CountAsync(c => c.ItemVenda.VendaId == venda)));
    }

    [FatoIntegracao]
    public async Task Excluir_venda_com_kit_e_item_solto_estorna_os_dois()
    {
        var loja = await NovaAsync();
        var brinco = await api.ProdutoAsync(loja.Id, "Brinco", estoque: 10m);
        var colar = await api.ProdutoAsync(loja.Id, "Colar", estoque: 10m);
        var kit = await loja.KitPelaApiAsync("Kit", 100m, (brinco, 2m), (colar, 1m));
        var venda = await loja.VenderAsync([CenariosVendas.ItemProduto(kit, 1, 100m), CenariosVendas.ItemProduto(brinco, 3, 30m)]);
        Assert.Equal(5m, await EstoqueAsync(brinco));

        (await loja.Painel.Delete($"/api/vendas/{venda}")).DeveSerSucesso();

        Assert.Equal((10m, 10m), (await EstoqueAsync(brinco), await EstoqueAsync(colar)));
    }

    [FatoIntegracao]
    public async Task Troca_com_kit_e_recusada_com_orientacao()
    {
        var loja = await NovaAsync();
        var cliente = await loja.ClienteIdAsync("Trocadora");
        var a = await api.ProdutoAsync(loja.Id, "A", estoque: 5m);
        var b = await api.ProdutoAsync(loja.Id, "B", estoque: 5m);
        var kit = await loja.KitPelaApiAsync("Kit", 100m, (a, 1m), (b, 1m));
        static object Item(Guid produto, string nome, bool volta = true) => new { produtoId = produto, nomeProduto = nome, variacaoId = (Guid?)null, quantidade = 1, precoUnitario = 50m, voltaEstoque = volta };
        Task<(int, string)> Tenta(object[] devolvidos, object[] novos) => Erro(loja.Painel.Post("/api/trocas", new { clienteId = cliente, devolvidos, novos, formaPagamento = (string?)null }));

        Assert.Equal((400, "Kit não pode ser trocado: faça a troca dos itens do kit."), await Tenta([Item(a, "A")], [Item(kit, "Kit")]));
        Assert.Equal((400, "Kit não pode ser trocado: faça a troca dos itens do kit."), await Tenta([Item(kit, "Kit")], [Item(a, "A")]));
        Assert.Equal((5m, 5m, 0m), (await EstoqueAsync(a), await EstoqueAsync(b), await EstoqueAsync(kit)));
    }

    [FatoIntegracao]
    public async Task Kit_de_outra_loja_nao_pode_ser_vendido()
    {
        var loja = await NovaAsync();
        var outra = await NovaAsync();
        var a = await api.ProdutoAsync(outra.Id, "A", estoque: 5m);
        var b = await api.ProdutoAsync(outra.Id, "B", estoque: 5m);
        var kit = await outra.KitPelaApiAsync("Kit", 100m, (a, 1m), (b, 1m));

        var r = await Erro(loja.Painel.Post("/api/vendas", CenariosVendas.CorpoVenda([CenariosVendas.ItemProduto(kit, 1, 100m)])));

        Assert.Equal((400, $"Produto {kit} não encontrado."), r);
        Assert.Equal(5m, await EstoqueAsync(a));
    }

    [FatoIntegracao]
    public async Task Ranking_calcula_o_lucro_do_kit_com_o_custo_dos_itens()
    {
        var loja = await NovaAsync();
        var a = await api.ProdutoAsync(loja.Id, "A", estoque: 10m, preco: 30m, custo: 4m);
        var b = await api.ProdutoAsync(loja.Id, "B", estoque: 10m, preco: 60m, custo: 10m);
        var kit = await loja.KitPelaApiAsync("Kit", 70m, (a, 2m), (b, 1m));         // custo 18
        await loja.VenderAsync([CenariosVendas.ItemProduto(kit, 2, 70m)]);

        var ranking = (await loja.Painel.Get("/api/relatorios/produtos-ranking")).Json.EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == kit);

        Assert.Equal((2m, 140m, 104m), (Num(ranking, "qtdVendida"), Num(ranking, "receita"), Num(ranking, "lucroEstimado")));   // 140 − 2×18
    }
}
