using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Categoria financeira nunca fica sem ícone: o padrão é a etiqueta, em toda criação, edição e leitura.
[Collection(ColecaoApi.Nome)]
public class FinanceiroCategoriaIconeApiTests(ApiFixture api)
{
    private const string Etiqueta = "\U0001F3F7\uFE0F";   // 🏷️
    private const string Longo = "O ícone da categoria é longo demais. Use um emoji ou até 4 caracteres.";

    private static string? Icone(JsonElement c) => c.GetProperty("icone").ValueKind == JsonValueKind.Null ? null : c.GetProperty("icone").GetString();

    private Task<string?> IconeNoBancoAsync(Guid id) => api.NoBancoAsync(async db => (await db.CategoriasFinanceiras.AsNoTracking().FirstAsync(c => c.Id == id)).Icone);

    private static async Task<(int, string)> Erro(Task<Resposta> r) { var x = await r; return (x.Codigo, x.Erro); }

    [FatoIntegracao]
    public async Task Criar_sem_icone_grava_e_devolve_a_etiqueta_seja_ausente_nulo_vazio_ou_espacos()
    {
        var loja = await api.NovaLojaAsync();
        var corpos = new object[]
        {
            new { nome = "Sem campo", tipo = "pagar" },
            new { nome = "Nulo", tipo = "pagar", icone = (string?)null },
            new { nome = "Vazio", tipo = "pagar", icone = "" },
            new { nome = "Espacos", tipo = "pagar", icone = "   " },
        };

        foreach (var corpo in corpos)
        {
            var r = await loja.Painel.Post($"{Rota}/categorias", corpo);
            r.DeveSerSucesso();
            Assert.Equal(Etiqueta, Icone(r.Json));
            Assert.Equal(Etiqueta, await IconeNoBancoAsync(r.Json.GetProperty("id").GetGuid()));
        }
    }

    [FatoIntegracao]
    public async Task Criar_com_icone_mantem_e_apara_os_espacos()
    {
        var loja = await api.NovaLojaAsync();

        var casa = await loja.Painel.Post($"{Rota}/categorias", new { nome = "Aluguel", tipo = "pagar", icone = "🏠" });
        var aparado = await loja.Painel.Post($"{Rota}/categorias", new { nome = "Água", tipo = "pagar", icone = "  💧 " });

        Assert.Equal("🏠", Icone(casa.Json));
        Assert.Equal("💧", Icone(aparado.Json));
        Assert.Equal("💧", await IconeNoBancoAsync(aparado.Json.GetProperty("id").GetGuid()));
    }

    [FatoIntegracao]
    public async Task Editar_com_icone_vazio_ou_nulo_volta_para_a_etiqueta_e_com_icone_troca()
    {
        var loja = await api.NovaLojaAsync();
        var id = (await loja.Painel.Post($"{Rota}/categorias", new { nome = "Luz", tipo = "pagar", icone = "💡" })).Json.GetProperty("id").GetGuid();

        var vazio = await loja.Painel.Put($"{Rota}/categorias/{id}", new { nome = "Luz", tipo = "pagar", icone = "" });
        Assert.Equal(Etiqueta, Icone(vazio.Json));
        Assert.Equal(Etiqueta, await IconeNoBancoAsync(id));

        var troca = await loja.Painel.Put($"{Rota}/categorias/{id}", new { nome = "Luz", tipo = "pagar", icone = "⚡" });
        Assert.Equal("⚡", Icone(troca.Json));

        var nulo = await loja.Painel.Put($"{Rota}/categorias/{id}", new { nome = "Luz", tipo = "pagar", icone = (string?)null });
        Assert.Equal(Etiqueta, Icone(nulo.Json));
        var semCampo = await loja.Painel.Put($"{Rota}/categorias/{id}", new { nome = "Luz", tipo = "pagar" });
        Assert.Equal(Etiqueta, await IconeNoBancoAsync(id));
        Assert.Equal(200, semCampo.Codigo);
    }

    [FatoIntegracao]
    public async Task Icone_longo_demais_devolve_400_na_criacao_e_na_edicao_sem_gravar()
    {
        var loja = await api.NovaLojaAsync();
        var id = (await loja.Painel.Post($"{Rota}/categorias", new { nome = "Luz", tipo = "pagar", icone = "💡" })).Json.GetProperty("id").GetGuid();
        var antes = (await api.CategoriasFinanceirasNoBancoAsync(loja.Id)).Count;

        Assert.Equal((400, Longo), await Erro(loja.Painel.Post($"{Rota}/categorias", new { nome = "Nova", tipo = "pagar", icone = "abcde" })));
        Assert.Equal((400, Longo), await Erro(loja.Painel.Post($"{Rota}/categorias", new { nome = "Familia", tipo = "pagar", icone = "👨‍👩‍👧" })));
        Assert.Equal((400, Longo), await Erro(loja.Painel.Put($"{Rota}/categorias/{id}", new { nome = "Luz", tipo = "pagar", icone = "abcdefghijklmnopq" })));

        Assert.Equal(antes, (await api.CategoriasFinanceirasNoBancoAsync(loja.Id)).Count);
        Assert.Equal("💡", await IconeNoBancoAsync(id));
        Assert.Equal(200, (await loja.Painel.Post($"{Rota}/categorias", new { nome = "No limite", tipo = "pagar", icone = "abcd" })).Codigo);   // 4 caracteres cabem
    }

    [FatoIntegracao]
    public async Task Seed_padrao_cria_todas_com_icone()
    {
        var loja = await api.NovaLojaAsync();

        (await loja.Painel.Post($"{Rota}/categorias/seed-padrao")).DeveSerSucesso();

        var categorias = await api.CategoriasFinanceirasNoBancoAsync(loja.Id);
        Assert.NotEmpty(categorias);
        Assert.All(categorias, c => Assert.False(string.IsNullOrWhiteSpace(c.Icone)));
        Assert.All((await loja.Painel.Get($"{Rota}/categorias")).Json.EnumerateArray(), c => Assert.False(string.IsNullOrWhiteSpace(Icone(c))));
    }

    [FatoIntegracao]
    public async Task Categoria_antiga_sem_icone_aparece_com_a_etiqueta_na_listagem_e_ao_repetir_a_criacao()
    {
        var loja = await api.NovaLojaAsync();
        var idNulo = Guid.NewGuid();
        var idVazio = Guid.NewGuid();
        await api.NoBancoAsync(async db =>
        {
            db.CategoriasFinanceiras.Add(new LojaApi.Models.CategoriaFinanceira { Id = idNulo, LojaId = loja.Id, Nome = "Antiga nula", Tipo = "pagar", Icone = null });
            db.CategoriasFinanceiras.Add(new LojaApi.Models.CategoriaFinanceira { Id = idVazio, LojaId = loja.Id, Nome = "Antiga vazia", Tipo = "pagar", Icone = "  " });
            await db.SaveChangesAsync();
        });

        var lista = (await loja.Painel.Get($"{Rota}/categorias")).Json.EnumerateArray().ToList();
        Assert.Equal([Etiqueta, Etiqueta], lista.Select(Icone));

        var repetida = await loja.Painel.Post($"{Rota}/categorias", new { nome = "antiga nula", tipo = "pagar" });   // devolve a existente
        Assert.Equal(idNulo, repetida.Json.GetProperty("id").GetGuid());
        Assert.Equal(Etiqueta, Icone(repetida.Json));
        Assert.Null(await IconeNoBancoAsync(idNulo));   // sem backfill: o dado antigo não é mexido
    }

    [FatoIntegracao]
    public async Task Isolamento_de_loja_continua_a_listagem_e_a_edicao_so_enxergam_as_proprias()
    {
        var loja = await api.NovaLojaAsync();
        var outra = await api.NovaLojaAsync();
        var daOutra = (await outra.Painel.Post($"{Rota}/categorias", new { nome = "Alheia", tipo = "pagar", icone = "🦓" })).Json.GetProperty("id").GetGuid();

        Assert.Empty((await loja.Painel.Get($"{Rota}/categorias")).Json.EnumerateArray());
        Assert.Equal(404, (await loja.Painel.Put($"{Rota}/categorias/{daOutra}", new { nome = "Alheia", tipo = "pagar", icone = "" })).Codigo);
        Assert.Equal("🦓", await IconeNoBancoAsync(daOutra));
    }
}
