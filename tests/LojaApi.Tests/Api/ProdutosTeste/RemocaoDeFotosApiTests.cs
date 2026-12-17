using Microsoft.EntityFrameworkCore;
using static LojaApi.Tests.Suporte.CenariosFotoProduto;
using static LojaApi.Tests.Suporte.CenariosProdutos;

namespace LojaApi.Tests.Api.ProdutosTeste;

// Apagar fotos de produtos: endpoint em lote e os fluxos que removem produto (a foto sai do R2 junto).
[Collection(ColecaoApi.Nome)]
public class RemocaoDeFotosApiTests(ApiFixture api)
{
    private const string RotaRemover = "/api/produtos/fotos/remover";

    private Task<LojaTeste> NovaAsync() => api.NovaLojaDeServicosAsync();

    private async Task<Guid> ProdutoComFotoAsync(LojaTeste loja, string nome = "Com foto")
    {
        var id = await loja.ProdutoPelaApiAsync(nome);
        (await loja.EnviarFotoAsync(id, Jpeg(), Jpeg())).DeveSerSucesso();
        return id;
    }

    private IEnumerable<string> Chaves(LojaTeste loja, Guid produto) => api.Fotos.ChavesComPrefixo(PrefixoDaFoto(loja.Id, produto));

    private async Task<(string?, string?)> ColunasAsync(Guid produto) =>
        await api.NoBancoAsync(async db => { var p = await db.Produtos.AsNoTracking().FirstAsync(x => x.Id == produto); return (p.FotoChave, p.FotoMiniaturaChave); });

    // ── Endpoint ──

    [FatoIntegracao]
    public async Task Exige_login_e_so_admin()
    {
        var loja = await NovaAsync();
        var operador = await api.OperadorAsync(loja);
        var id = await ProdutoComFotoAsync(loja);

        Assert.Equal(401, (await loja.Site.Post(RotaRemover, new { produtoId = id })).Codigo);
        Assert.Equal(403, (await operador.Post(RotaRemover, new { produtoId = id })).Codigo);
        Assert.Equal(2, Chaves(loja, id).Count());
    }

    [FatoIntegracao]
    public async Task Aceita_so_produtoId_so_produtoIds_ou_os_dois_juntando_sem_repetir()
    {
        var loja = await NovaAsync();
        var a = await ProdutoComFotoAsync(loja, "A");
        var b = await ProdutoComFotoAsync(loja, "B");
        var c = await ProdutoComFotoAsync(loja, "C");

        var um = await loja.Painel.Post(RotaRemover, new { produtoId = a });
        Assert.Equal((200, 1, 0), (um.Codigo, um.Json.GetProperty("removidas").GetInt32(), um.Json.GetProperty("ignoradas").GetInt32()));
        Assert.Empty(Chaves(loja, a));

        var varios = await loja.Painel.Post(RotaRemover, new { produtoIds = new[] { b } });
        Assert.Equal((200, 1), (varios.Codigo, varios.Json.GetProperty("removidas").GetInt32()));

        var d = await ProdutoComFotoAsync(loja, "D");
        var ambos = await loja.Painel.Post(RotaRemover, new { produtoId = c, produtoIds = new[] { c, d, d } });   // c e d aparecem repetidos
        Assert.Equal((200, 2, 0), (ambos.Codigo, ambos.Json.GetProperty("removidas").GetInt32(), ambos.Json.GetProperty("ignoradas").GetInt32()));
        Assert.Empty(Chaves(loja, c));
        Assert.Empty(Chaves(loja, d));
        Assert.Equal((null, null), await ColunasAsync(c));
    }

    [FatoIntegracao]
    public async Task Ids_de_outra_loja_inexistentes_ou_sem_foto_sao_ignorados_e_nada_de_outra_loja_e_apagado()
    {
        var a = await NovaAsync();
        var b = await NovaAsync();
        var meu = await ProdutoComFotoAsync(a, "Meu");
        var semFoto = await a.ProdutoPelaApiAsync("Sem foto");
        var deB = await ProdutoComFotoAsync(b, "De B");

        var r = await a.Painel.Post(RotaRemover, new { produtoIds = new[] { meu, semFoto, deB, Guid.NewGuid() } });

        Assert.Equal((200, 1, 3), (r.Codigo, r.Json.GetProperty("removidas").GetInt32(), r.Json.GetProperty("ignoradas").GetInt32()));
        Assert.Empty(Chaves(a, meu));
        Assert.Equal(2, Chaves(b, deB).Count());
        Assert.NotNull((await ColunasAsync(deB)).Item1);

        var repetida = await a.Painel.Post(RotaRemover, new { produtoId = meu });   // idempotente
        Assert.Equal((200, 0, 1), (repetida.Codigo, repetida.Json.GetProperty("removidas").GetInt32(), repetida.Json.GetProperty("ignoradas").GetInt32()));
    }

    [FatoIntegracao]
    public async Task Corpo_vazio_sem_id_valido_ou_acima_do_limite_devolve_400()
    {
        var loja = await NovaAsync();

        Assert.Equal(400, (await loja.Painel.Post(RotaRemover, new { })).Codigo);
        Assert.Equal(400, (await loja.Painel.Post(RotaRemover, new { produtoId = (Guid?)null, produtoIds = Array.Empty<Guid>() })).Codigo);
        Assert.Equal(400, (await loja.Painel.Post(RotaRemover, new { produtoId = Guid.Empty })).Codigo);
        Assert.Equal(400, (await loja.Painel.Post(RotaRemover)).Codigo);

        var demais = Enumerable.Range(0, 501).Select(_ => Guid.NewGuid()).ToArray();
        var r = await loja.Painel.Post(RotaRemover, new { produtoIds = demais });
        Assert.Equal(400, r.Codigo);
        Assert.Contains("500", r.Erro);
        var noLimite = Enumerable.Range(0, 500).Select(_ => Guid.NewGuid()).ToArray();
        Assert.Equal(200, (await loja.Painel.Post(RotaRemover, new { produtoIds = noLimite })).Codigo);
    }

    [FatoIntegracao]
    public async Task Armazenamento_desligado_devolve_503()
    {
        var loja = await NovaAsync();
        var id = await ProdutoComFotoAsync(loja);
        api.Fotos.Disponivel = false;
        try
        {
            var r = await loja.Painel.Post(RotaRemover, new { produtoId = id });
            Assert.Equal(503, r.Codigo);
            Assert.Equal("Armazenamento de fotos não configurado.", r.Erro);
        }
        finally { api.Fotos.Reiniciar(); }
        Assert.NotNull((await ColunasAsync(id)).Item1);
    }

    [FatoIntegracao]
    public async Task Falha_no_armazenamento_conta_em_falhas_e_nao_derruba_os_outros()
    {
        var loja = await NovaAsync();
        var ruim = await ProdutoComFotoAsync(loja, "Ruim");
        var bom = await ProdutoComFotoAsync(loja, "Bom");
        foreach (var chave in Chaves(loja, ruim)) api.Fotos.ChavesQueFalhamAoExcluir.Add(chave);
        try
        {
            var r = await loja.Painel.Post(RotaRemover, new { produtoIds = new[] { ruim, bom } });

            Assert.Equal((200, 1, 1, 0), (r.Codigo, r.Json.GetProperty("removidas").GetInt32(), r.Json.GetProperty("falhas").GetInt32(), r.Json.GetProperty("ignoradas").GetInt32()));
            Assert.Empty(Chaves(loja, bom));
            Assert.Equal(2, Chaves(loja, ruim).Count());
        }
        finally { api.Fotos.Reiniciar(); }
    }

    // ── Fluxos que removem produto ──

    [FatoIntegracao]
    public async Task Excluir_o_produto_apaga_os_dois_arquivos_e_so_dele()
    {
        var loja = await NovaAsync();
        var vai = await ProdutoComFotoAsync(loja, "Vai");
        var fica = await ProdutoComFotoAsync(loja, "Fica");

        (await loja.Painel.Delete($"{Rota}/{vai}")).DeveSerSucesso();

        Assert.Empty(Chaves(loja, vai));
        Assert.Equal(2, Chaves(loja, fica).Count());
        Assert.NotNull((await ColunasAsync(fica)).Item1);
    }

    [FatoIntegracao]
    public async Task Excluir_o_produto_funciona_mesmo_com_o_armazenamento_falhando_ou_desligado()
    {
        var loja = await NovaAsync();
        var falhando = await ProdutoComFotoAsync(loja, "Falhando");
        var desligado = await ProdutoComFotoAsync(loja, "Desligado");

        api.Fotos.FalharAoExcluir = true;
        try { (await loja.Painel.Delete($"{Rota}/{falhando}")).DeveSerSucesso(); }
        finally { api.Fotos.Reiniciar(); }
        Assert.Equal(404, (await loja.Painel.Get($"{Rota}/{falhando}")).Codigo);   // o produto saiu mesmo assim

        api.Fotos.Disponivel = false;
        try { (await loja.Painel.Delete($"{Rota}/{desligado}")).DeveSerSucesso(); }
        finally { api.Fotos.Reiniciar(); }
        Assert.Equal(404, (await loja.Painel.Get($"{Rota}/{desligado}")).Codigo);
    }

    [FatoIntegracao]
    public async Task Produto_com_vendas_nao_e_excluido_e_mantem_a_foto()
    {
        var loja = await NovaAsync();
        var id = await ProdutoComFotoAsync(loja, "Vendido");
        await api.NoBancoAsync(db => db.Produtos.Where(x => x.Id == id).ExecuteUpdateAsync(u => u.SetProperty(x => x.Estoque, 5m)));
        await loja.VenderAsync([CenariosVendas.ItemProduto(id)]);

        Assert.Equal(400, (await loja.Painel.Delete($"{Rota}/{id}")).Codigo);

        Assert.Equal(2, Chaves(loja, id).Count());   // inativar/recusar a exclusão não mexe na foto
    }

    [FatoIntegracao]
    public async Task Excluir_produtos_e_vendas_do_admin_apaga_as_fotos_da_loja_e_so_dela()
    {
        var super = await api.SuperadminAsync(await NovaAsync());
        var a = await NovaAsync();
        var b = await NovaAsync();
        var p1 = await ProdutoComFotoAsync(a, "A1");
        var p2 = await ProdutoComFotoAsync(a, "A2");
        var deB = await ProdutoComFotoAsync(b, "B1");

        (await super.Delete($"/api/admin/lojas/{a.Id}/produtos-e-vendas")).DeveSerSucesso();

        Assert.Empty(api.Fotos.ChavesComPrefixo($"lojas/{a.Id}/"));
        Assert.Equal(2, Chaves(b, deB).Count());
        Assert.Empty(await api.NoBancoAsync(db => db.Produtos.Where(p => p.Id == p1 || p.Id == p2).ToListAsync()));
    }

    [FatoIntegracao]
    public async Task Excluir_a_loja_inteira_apaga_as_fotos_dela()
    {
        var super = await api.SuperadminAsync(await NovaAsync());
        var a = await NovaAsync();
        await ProdutoComFotoAsync(a);

        (await super.Delete($"/api/admin/lojas/{a.Id}")).DeveSerSucesso();

        Assert.Empty(api.Fotos.ChavesComPrefixo($"lojas/{a.Id}/"));
    }

    [FatoIntegracao]
    public async Task Excluir_produtos_e_vendas_funciona_com_o_armazenamento_falhando()
    {
        var super = await api.SuperadminAsync(await NovaAsync());
        var a = await NovaAsync();
        var p = await ProdutoComFotoAsync(a);
        api.Fotos.FalharAoExcluir = true;
        try { (await super.Delete($"/api/admin/lojas/{a.Id}/produtos-e-vendas")).DeveSerSucesso(); }
        finally { api.Fotos.Reiniciar(); }

        Assert.Empty(await api.NoBancoAsync(db => db.Produtos.Where(x => x.Id == p).ToListAsync()));
    }

    [FatoIntegracao]
    public async Task Desfazer_a_importacao_apaga_a_foto_dos_produtos_que_a_nota_criou_e_mantem_a_dos_outros()
    {
        var loja = await NovaAsync();
        var fornecedor = await loja.FornecedorIdAsync("Alfa");
        var existente = await ProdutoComFotoAsync(loja, "Existente");
        var nf = await loja.NfManualAsync(fornecedor, "777", CenariosNfImportacao.ItemManual(existente, 2m), CenariosNfImportacao.ItemManual(null, 2m, 5m, acao: "novo", nomeBase: "Criado pela nota", categoria: "Cat"));
        var criado = (await api.ProdutosPorNomeNoBancoAsync(loja.Id, "Criado pela nota")).Single().Id;
        (await loja.EnviarFotoAsync(criado, Jpeg(), Jpeg())).DeveSerSucesso();
        Assert.Equal(2, Chaves(loja, criado).Count());

        (await loja.Painel.Post($"{CenariosNfImportacao.Rota}/{nf}/desfazer")).DeveSerSucesso();

        Assert.Empty(Chaves(loja, criado));
        Assert.Empty(await api.ProdutosPorNomeNoBancoAsync(loja.Id, "Criado pela nota"));
        Assert.Equal(2, Chaves(loja, existente).Count());   // o produto que já existia continua com a foto
    }

    [FatoIntegracao]
    public async Task Inativar_o_produto_nao_apaga_a_foto()
    {
        var loja = await NovaAsync();
        var id = await ProdutoComFotoAsync(loja);

        (await loja.Painel.Put($"{Rota}/status-em-lote", new { ids = new[] { id }, ativo = false })).DeveSerSucesso();

        Assert.Equal(2, Chaves(loja, id).Count());
    }
}
