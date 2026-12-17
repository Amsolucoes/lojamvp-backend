using LojaApi.Models;
using Microsoft.EntityFrameworkCore;
using static LojaApi.Tests.Suporte.CenariosFotoProduto;
using static LojaApi.Tests.Suporte.CenariosProdutos;

namespace LojaApi.Tests.Api.ProdutosTeste;

// Foto do produto (1 por produto, no Cloudflare R2 — aqui trocado por um armazenamento em memória):
// enviar/trocar/remover, validação por bytes, isolamento entre lojas e leitura nas listas.
[Collection(ColecaoApi.Nome)]
public class FotoProdutoApiTests(ApiFixture api)
{
    private Task<LojaTeste> NovaAsync() => api.NovaLojaDeServicosAsync();

    private Task<Produto> ProdutoNoBancoAsync(Guid id) => api.NoBancoAsync(db => db.Produtos.AsNoTracking().FirstAsync(p => p.Id == id));

    [FatoIntegracao]
    public async Task Exige_login_e_so_admin_envia_ou_remove()
    {
        var loja = await NovaAsync();
        var operador = await api.OperadorAsync(loja);
        var id = await loja.ProdutoPelaApiAsync();

        Assert.Equal(401, (await loja.EnviarFotoAsync(loja.Site, id, Jpeg(), Jpeg())).Codigo);
        Assert.Equal(401, (await loja.Site.Delete($"{Rota}/{id}/foto")).Codigo);
        Assert.Equal(403, (await loja.EnviarFotoAsync(operador, id, Jpeg(), Jpeg())).Codigo);
        Assert.Equal(403, (await operador.Delete($"{Rota}/{id}/foto")).Codigo);
        Assert.Empty(api.Fotos.ChavesComPrefixo(PrefixoDaFoto(loja.Id, id)));
    }

    [FatoIntegracao]
    public async Task Upload_grava_as_duas_chaves_na_pasta_da_loja_e_devolve_as_urls()
    {
        var loja = await NovaAsync();
        var id = await loja.ProdutoPelaApiAsync();

        var r = await loja.EnviarFotoAsync(id, Webp(800), Png(200));

        r.DeveSerSucesso();
        var prefixo = PrefixoDaFoto(loja.Id, id);
        var chaves = api.Fotos.ChavesComPrefixo(prefixo).ToList();
        Assert.Equal(2, chaves.Count);
        var media = Assert.Single(chaves, c => c.EndsWith("-media.webp"));
        var mini = Assert.Single(chaves, c => c.EndsWith("-mini.webp"));
        Assert.Equal(("image/webp", 800), (api.Fotos.Objetos[media].ContentType, api.Fotos.Objetos[media].Conteudo.Length));
        Assert.Equal(("image/png", 200), (api.Fotos.Objetos[mini].ContentType, api.Fotos.Objetos[mini].Conteudo.Length));   // o tipo gravado vem dos bytes, não do que o cliente disse

        Assert.Equal($"https://fotos.teste/{media}", r.Json.GetProperty("fotoUrl").GetString());
        Assert.Equal($"https://fotos.teste/{mini}", r.Json.GetProperty("fotoMiniaturaUrl").GetString());

        var p = await ProdutoNoBancoAsync(id);
        Assert.Equal((media, mini), (p.FotoChave, p.FotoMiniaturaChave));
    }

    [FatoIntegracao]
    public async Task Trocar_a_foto_grava_chaves_novas_e_apaga_as_antigas()
    {
        var loja = await NovaAsync();
        var id = await loja.ProdutoPelaApiAsync();
        (await loja.EnviarFotoAsync(id, Jpeg(), Jpeg())).DeveSerSucesso();
        var antes = await ProdutoNoBancoAsync(id);

        (await loja.EnviarFotoAsync(id, Png(), Png())).DeveSerSucesso();

        var depois = await ProdutoNoBancoAsync(id);
        Assert.NotEqual(antes.FotoChave, depois.FotoChave);
        Assert.NotEqual(antes.FotoMiniaturaChave, depois.FotoMiniaturaChave);
        Assert.Equal(new[] { depois.FotoChave, depois.FotoMiniaturaChave }.Order(), api.Fotos.ChavesComPrefixo(PrefixoDaFoto(loja.Id, id)));
        Assert.DoesNotContain(antes.FotoChave!, api.Fotos.Objetos.Keys);
        Assert.DoesNotContain(antes.FotoMiniaturaChave!, api.Fotos.Objetos.Keys);
    }

    [FatoIntegracao]
    public async Task Delete_remove_do_armazenamento_limpa_as_colunas_e_e_idempotente()
    {
        var loja = await NovaAsync();
        var id = await loja.ProdutoPelaApiAsync();
        (await loja.EnviarFotoAsync(id, Jpeg(), Jpeg())).DeveSerSucesso();

        Assert.Equal(204, (await loja.Painel.Delete($"{Rota}/{id}/foto")).Codigo);

        var p = await ProdutoNoBancoAsync(id);
        Assert.Null(p.FotoChave);
        Assert.Null(p.FotoMiniaturaChave);
        Assert.Empty(api.Fotos.ChavesComPrefixo(PrefixoDaFoto(loja.Id, id)));

        Assert.Equal(204, (await loja.Painel.Delete($"{Rota}/{id}/foto")).Codigo);   // de novo: continua tudo bem
        Assert.Equal(404, (await loja.Painel.Delete($"{Rota}/{Guid.NewGuid()}/foto")).Codigo);
    }

    // ── Validação ──

    [FatoIntegracao]
    public async Task Arquivo_acima_de_2_MB_devolve_400_e_nao_grava_nada()
    {
        var loja = await NovaAsync();
        var id = await loja.ProdutoPelaApiAsync();
        var grande = Jpeg(2 * 1024 * 1024 + 1);

        var r1 = await loja.EnviarFotoAsync(id, grande, Jpeg());
        var r2 = await loja.EnviarFotoAsync(id, Jpeg(), grande);
        var noLimite = await loja.EnviarFotoAsync(id, Jpeg(2 * 1024 * 1024), Jpeg(2 * 1024 * 1024));

        Assert.Equal(400, r1.Codigo);
        Assert.Contains("2 MB", r1.Erro);
        Assert.Equal(400, r2.Codigo);
        Assert.Contains("2 MB", r2.Erro);
        Assert.Equal(200, noLimite.Codigo);   // exatamente 2 MB passa
    }

    [FatoIntegracao]
    public async Task Tipo_invalido_devolve_400_mesmo_com_content_type_e_nome_de_imagem()
    {
        var loja = await NovaAsync();
        var id = await loja.ProdutoPelaApiAsync();

        foreach (var ruim in new[] { Gif(), Pdf(), ExecutavelRenomeado() })
        {
            var r = await loja.EnviarFotoAsync(loja.Painel, id, ruim, Jpeg(), "foto.jpg", "image/jpeg");
            Assert.Equal(400, r.Codigo);
            Assert.Contains("JPEG, PNG ou WebP", r.Erro);
            var rMini = await loja.EnviarFotoAsync(loja.Painel, id, Jpeg(), ruim);
            Assert.Equal(400, rMini.Codigo);
        }
        Assert.Empty(api.Fotos.ChavesComPrefixo(PrefixoDaFoto(loja.Id, id)));
        Assert.Null((await ProdutoNoBancoAsync(id)).FotoChave);
    }

    [FatoIntegracao]
    public async Task Sem_arquivo_ou_com_so_um_dos_dois_devolve_400()
    {
        var loja = await NovaAsync();
        var id = await loja.ProdutoPelaApiAsync();

        Assert.Equal(400, (await loja.EnviarFotoAsync(id, null, null)).Codigo);
        Assert.Equal(400, (await loja.EnviarFotoAsync(id, Jpeg(), null)).Codigo);
        Assert.Equal(400, (await loja.EnviarFotoAsync(id, null, Jpeg())).Codigo);
        Assert.Equal(400, (await loja.Painel.Put($"{Rota}/{id}/foto", new { })).Codigo);   // nem é multipart
        Assert.Empty(api.Fotos.ChavesComPrefixo(PrefixoDaFoto(loja.Id, id)));
    }

    [FatoIntegracao]
    public async Task Armazenamento_nao_configurado_devolve_erro_claro()
    {
        var loja = await NovaAsync();
        var id = await loja.ProdutoPelaApiAsync();
        api.Fotos.Disponivel = false;
        try
        {
            var r = await loja.EnviarFotoAsync(id, Jpeg(), Jpeg());

            Assert.Equal(503, r.Codigo);
            Assert.Equal("Armazenamento de fotos não configurado.", r.Erro);
            Assert.Null((await ProdutoNoBancoAsync(id)).FotoChave);
        }
        finally { api.Fotos.Reiniciar(); }
    }

    [FatoIntegracao]
    public async Task Falha_no_armazenamento_no_meio_do_envio_apaga_o_que_ja_subiu()
    {
        var loja = await NovaAsync();
        var id = await loja.ProdutoPelaApiAsync();
        (await loja.EnviarFotoAsync(id, Jpeg(), Jpeg())).DeveSerSucesso();
        var antes = await ProdutoNoBancoAsync(id);
        api.Fotos.FalharNoEnvioNumero = 2;   // a "media" sobe, a miniatura falha
        try
        {
            var r = await loja.EnviarFotoAsync(id, Png(), Png());

            Assert.Equal(500, r.Codigo);
            var p = await ProdutoNoBancoAsync(id);
            Assert.Equal((antes.FotoChave, antes.FotoMiniaturaChave), (p.FotoChave, p.FotoMiniaturaChave));   // a foto anterior continua valendo
            Assert.Equal(new[] { antes.FotoChave, antes.FotoMiniaturaChave }.Order(), api.Fotos.ChavesComPrefixo(PrefixoDaFoto(loja.Id, id)));   // sem órfão
        }
        finally { api.Fotos.Reiniciar(); }
    }

    // ── Isolamento entre lojas ──

    [FatoIntegracao]
    public async Task Loja_B_nao_envia_nem_remove_foto_de_produto_da_loja_A()
    {
        var a = await NovaAsync();
        var b = await NovaAsync();
        var produtoA = await a.ProdutoPelaApiAsync("Do A");
        (await a.EnviarFotoAsync(produtoA, Jpeg(), Jpeg())).DeveSerSucesso();
        var antes = await ProdutoNoBancoAsync(produtoA);

        Assert.Equal(404, (await b.EnviarFotoAsync(produtoA, Png(), Png())).Codigo);
        Assert.Equal(404, (await b.Painel.Delete($"{Rota}/{produtoA}/foto")).Codigo);

        var depois = await ProdutoNoBancoAsync(produtoA);
        Assert.Equal((antes.FotoChave, antes.FotoMiniaturaChave), (depois.FotoChave, depois.FotoMiniaturaChave));
        Assert.Equal(2, api.Fotos.ChavesComPrefixo(PrefixoDaFoto(a.Id, produtoA)).Count());
        Assert.Empty(api.Fotos.ChavesComPrefixo($"lojas/{b.Id}/"));
    }

    [FatoIntegracao]
    public async Task Chaves_gravadas_sempre_comecam_com_a_loja_logada_e_a_listagem_so_mostra_a_foto_do_proprio_produto()
    {
        var a = await NovaAsync();
        var b = await NovaAsync();
        var produtoA = await a.ProdutoPelaApiAsync("Com foto A");
        var semFoto = await a.ProdutoPelaApiAsync("Sem foto A");
        var produtoB = await b.ProdutoPelaApiAsync("Com foto B");
        (await a.EnviarFotoAsync(produtoA, Jpeg(), Jpeg())).DeveSerSucesso();
        (await b.EnviarFotoAsync(produtoB, Jpeg(), Jpeg())).DeveSerSucesso();

        Assert.All((await ProdutoNoBancoAsync(produtoA)).Chaves(), c => Assert.StartsWith($"lojas/{a.Id}/produtos/{produtoA}/", c));
        Assert.All((await ProdutoNoBancoAsync(produtoB)).Chaves(), c => Assert.StartsWith($"lojas/{b.Id}/produtos/{produtoB}/", c));

        var lista = (await a.Painel.Get(Rota)).Json.EnumerateArray().ToList();
        Assert.DoesNotContain(lista, p => p.GetProperty("id").GetGuid() == produtoB);
        var comFoto = lista.Single(p => p.GetProperty("id").GetGuid() == produtoA);
        Assert.StartsWith($"https://fotos.teste/lojas/{a.Id}/produtos/{produtoA}/", comFoto.GetProperty("fotoUrl").GetString());
        Assert.StartsWith($"https://fotos.teste/lojas/{a.Id}/produtos/{produtoA}/", comFoto.GetProperty("fotoMiniaturaUrl").GetString());
        var sem = lista.Single(p => p.GetProperty("id").GetGuid() == semFoto);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, sem.GetProperty("fotoUrl").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, sem.GetProperty("fotoMiniaturaUrl").ValueKind);

        var detalhe = (await a.Painel.Get($"{Rota}/{produtoA}")).Json;
        Assert.Equal(comFoto.GetProperty("fotoUrl").GetString(), detalhe.GetProperty("fotoUrl").GetString());
        var busca = (await a.Painel.Get($"{Rota}?busca=Com foto")).Json.EnumerateArray().Single();   // a busca que o caixa usa
        Assert.Equal(comFoto.GetProperty("fotoMiniaturaUrl").GetString(), busca.GetProperty("fotoMiniaturaUrl").GetString());
    }

    [FatoIntegracao]
    public async Task Excluir_o_produto_apaga_a_foto_do_armazenamento()
    {
        var loja = await NovaAsync();
        var id = await loja.ProdutoPelaApiAsync();
        (await loja.EnviarFotoAsync(id, Jpeg(), Jpeg())).DeveSerSucesso();

        (await loja.Painel.Delete($"{Rota}/{id}")).DeveSerSucesso();

        Assert.Empty(api.Fotos.ChavesComPrefixo(PrefixoDaFoto(loja.Id, id)));
    }

    // ── Configuração da loja ──

    [FatoIntegracao]
    public async Task Situacao_traz_exibirFotoNoCaixa_ligado_por_padrao_e_se_o_armazenamento_esta_disponivel()
    {
        var loja = await NovaAsync();

        var s = (await loja.Painel.Get("/api/loja/situacao")).Json;
        Assert.True(s.GetProperty("exibirFotoNoCaixa").GetBoolean());
        Assert.True(s.GetProperty("fotosProdutoDisponivel").GetBoolean());

        api.Fotos.Disponivel = false;
        try { Assert.False((await loja.Painel.Get("/api/loja/situacao")).Json.GetProperty("fotosProdutoDisponivel").GetBoolean()); }
        finally { api.Fotos.Reiniciar(); }
    }

    [FatoIntegracao]
    public async Task Admin_liga_e_desliga_a_foto_no_caixa_e_operador_nao()
    {
        var loja = await NovaAsync();
        var operador = await api.OperadorAsync(loja);

        var r = await loja.Painel.Patch("/api/loja/exibir-foto-caixa", new { exibir = false });

        r.DeveSerSucesso();
        Assert.False(r.Json.GetProperty("exibirFotoNoCaixa").GetBoolean());
        Assert.False((await loja.Painel.Get("/api/loja/situacao")).Json.GetProperty("exibirFotoNoCaixa").GetBoolean());
        Assert.False(await api.NoBancoAsync(db => db.Lojas.Where(l => l.Id == loja.Id).Select(l => l.ExibirFotoNoCaixa).SingleAsync()));

        (await loja.Painel.Patch("/api/loja/exibir-foto-caixa", new { exibir = true })).DeveSerSucesso();
        Assert.True((await loja.Painel.Get("/api/loja/situacao")).Json.GetProperty("exibirFotoNoCaixa").GetBoolean());

        Assert.Equal(403, (await operador.Patch("/api/loja/exibir-foto-caixa", new { exibir = false })).Codigo);
        Assert.Equal(401, (await loja.Site.Patch("/api/loja/exibir-foto-caixa", new { exibir = false })).Codigo);
    }

    [FatoIntegracao]
    public async Task Desligar_a_foto_no_caixa_de_uma_loja_nao_mexe_na_outra()
    {
        var a = await NovaAsync();
        var b = await NovaAsync();

        (await a.Painel.Patch("/api/loja/exibir-foto-caixa", new { exibir = false })).DeveSerSucesso();

        Assert.True((await b.Painel.Get("/api/loja/situacao")).Json.GetProperty("exibirFotoNoCaixa").GetBoolean());
    }
}

internal static class ProdutoFotoExtensoes
{
    public static IEnumerable<string> Chaves(this Produto p) => new[] { p.FotoChave, p.FotoMiniaturaChave }.Where(c => c is not null).Select(c => c!);
}
