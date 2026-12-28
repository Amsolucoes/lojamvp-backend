using System.Text.Json;
using LojaApi.Domain.Chacara;

namespace LojaApi.Tests.Api.ChacaraTeste;

// GET /api/publico/{slug}/chacara/avaliacoes: o que o cliente vê no site público (sem login), sem dados pessoais.
[Collection(ColecaoApi.Nome)]
public class AvaliacoesNoSiteApiTests(ApiFixture api)
{
    private static string Rota(LojaTeste loja, string consulta = "") => $"{loja.Publico}/avaliacoes{consulta}";

    private Task AvaliarAsync(int reservaId, int nota, string? comentario, DateTime? criadoEm = null) => api.NoBancoAsync(async db =>
    {
        var a = AvaliacaoChacara.Criar(reservaId, nota, comentario);
        if (criadoEm.HasValue) a.CriadoEm = criadoEm.Value;
        db.AvaliacoesChacara.Add(a);
        await db.SaveChangesAsync();
    });

    // Cria uma reserva (semana N) e já a avalia
    private async Task<int> ReservaAvaliadaAsync(LojaTeste loja, int semana, string nome, int nota, string? comentario, DateTime? criadoEm = null, string email = "cliente@x.com")
    {
        var id = (await loja.CriarReservaManualAsync(Datas.Sexta(semana), Datas.Sabado(semana), nome: nome, email: email)).Id;
        await AvaliarAsync(id, nota, comentario, criadoEm);
        return id;
    }

    [FatoIntegracao]
    public async Task Sem_avaliacoes_devolve_media_nula_total_zero_e_lista_vazia_sem_precisar_de_login()
    {
        var loja = await api.PrepararParaReservasAsync();

        var r = await loja.Site.Get(Rota(loja));

        Assert.Equal(200, r.Codigo);
        Assert.Equal(["media", "total", "itens"], r.Json.EnumerateObject().Select(x => x.Name));
        Assert.Equal(JsonValueKind.Null, r.Json.GetProperty("media").ValueKind);
        Assert.Equal(0, r.Json.GetProperty("total").GetInt32());
        Assert.Empty(r.Json.GetProperty("itens").EnumerateArray());
    }

    [FatoIntegracao]
    public async Task Media_e_total_contam_todas_as_avaliacoes_e_os_itens_so_as_com_comentario()
    {
        var loja = await api.PrepararParaReservasAsync();
        await ReservaAvaliadaAsync(loja, 0, "Maria Souza", 5, "Perfeito!");
        await ReservaAvaliadaAsync(loja, 1, "João Alves", 4, null);          // sem comentário: conta na média, não vira item
        await ReservaAvaliadaAsync(loja, 2, "Ana Lima", 4, "   ");             // só espaços: também não vira item
        await ReservaAvaliadaAsync(loja, 3, "Carla Dias", 3, "Regular");

        var j = (await loja.Site.Get(Rota(loja))).Json;

        Assert.Equal(4, j.GetProperty("total").GetInt32());
        Assert.Equal(4.0m, j.GetProperty("media").GetDecimal());              // (5+4+4+3)/4
        var itens = j.GetProperty("itens").EnumerateArray().ToList();
        Assert.Equal(2, itens.Count);
        Assert.All(itens, i => Assert.False(string.IsNullOrWhiteSpace(i.GetProperty("comentario").GetString())));
    }

    [FatoIntegracao]
    public async Task Media_tem_uma_casa_decimal()
    {
        var loja = await api.PrepararParaReservasAsync();
        await ReservaAvaliadaAsync(loja, 0, "A B", 5, null);
        await ReservaAvaliadaAsync(loja, 1, "C D", 4, null);
        await ReservaAvaliadaAsync(loja, 2, "E F", 4, null);                  // 13/3 = 4,333…

        var j = (await loja.Site.Get(Rota(loja))).Json;

        Assert.Equal(4.3m, j.GetProperty("media").GetDecimal());
    }

    [FatoIntegracao]
    public async Task Itens_vem_do_mais_recente_para_o_mais_antigo_com_nome_abreviado_nota_comentario_e_data()
    {
        var loja = await api.PrepararParaReservasAsync();
        var antiga = new DateTime(2032, 1, 10, 12, 0, 0, DateTimeKind.Utc);
        var nova = new DateTime(2032, 3, 5, 18, 30, 0, DateTimeKind.Utc);
        await ReservaAvaliadaAsync(loja, 0, "Maria Souza", 5, "Antiga", antiga);
        await ReservaAvaliadaAsync(loja, 1, "João Pedro Alves", 4, "Nova", nova);
        await ReservaAvaliadaAsync(loja, 2, "Beatriz", 3, "Do meio", antiga.AddDays(30));

        var itens = (await loja.Site.Get(Rota(loja))).Json.GetProperty("itens").EnumerateArray().ToList();

        Assert.Equal(["Nova", "Do meio", "Antiga"], itens.Select(i => i.GetProperty("comentario").GetString()));
        Assert.Equal(["João A.", "Beatriz", "Maria S."], itens.Select(i => i.GetProperty("nome").GetString()));
        Assert.Equal(["nome", "nota", "comentario", "data"], itens[0].EnumerateObject().Select(x => x.Name));
        Assert.Equal(4, itens[0].GetProperty("nota").GetInt32());
        Assert.Equal(nova, itens[0].GetProperty("data").GetDateTime().ToUniversalTime());
    }

    [FatoIntegracao]
    public async Task Itens_param_em_20_mas_a_media_e_o_total_contam_todas()
    {
        var loja = await api.PrepararParaReservasAsync();
        for (var i = 0; i < 22; i++)
            await ReservaAvaliadaAsync(loja, i, $"Cliente{i} Sobrenome", 5, $"Comentário {i}", new DateTime(2032, 1, 1, 12, 0, 0, DateTimeKind.Utc).AddDays(i));

        var j = (await loja.Site.Get(Rota(loja))).Json;

        Assert.Equal(22, j.GetProperty("total").GetInt32());
        Assert.Equal(5.0m, j.GetProperty("media").GetDecimal());
        var itens = j.GetProperty("itens").EnumerateArray().ToList();
        Assert.Equal(20, itens.Count);
        Assert.Equal("Comentário 21", itens[0].GetProperty("comentario").GetString());   // as 20 mais recentes
        Assert.Equal("Comentário 2", itens[19].GetProperty("comentario").GetString());

        var pagina2 = (await loja.Site.Get(Rota(loja, "?pagina=2"))).Json.GetProperty("itens").EnumerateArray().ToList();
        Assert.Equal(["Comentário 1", "Comentário 0"], pagina2.Select(i => i.GetProperty("comentario").GetString()));
        var pequena = (await loja.Site.Get(Rota(loja, "?porPagina=3"))).Json.GetProperty("itens");
        Assert.Equal(3, pequena.GetArrayLength());
        var grande = (await loja.Site.Get(Rota(loja, "?porPagina=500"))).Json.GetProperty("itens");
        Assert.Equal(20, grande.GetArrayLength());                                         // nunca passa de 20
    }

    [FatoIntegracao]
    public async Task Nao_vaza_email_telefone_documento_nem_id_da_reserva()
    {
        var loja = await api.PrepararParaReservasAsync();
        var criada = await loja.ReservarPeloSiteAsync(Datas.Sexta(), Datas.Sabado(), nome: "Fulano de Tal Segredo", email: "segredo.vaza@exemplo.com", documento: "111.222.333-44");
        Assert.Equal(200, criada.Codigo);
        var reservaId = criada.Json.TryGetProperty("id", out var idJson) ? idJson.GetInt32() : (await api.NoBancoAsync(db => Task.FromResult(db.Reservas.Single(r => r.LojaId == loja.Id).Id)));
        await AvaliarAsync(reservaId, 5, "Adoramos");

        var r = await loja.Site.Get(Rota(loja));

        Assert.Equal(200, r.Codigo);
        foreach (var proibido in new[] { "segredo.vaza", "exemplo.com", "98888", "7777", "111.222", "333-44", "Fulano de Tal", "Tal Segredo", "clienteEmail", "clienteTelefone", "clienteDocumento", "reservaId" })
            Assert.DoesNotContain(proibido, r.Corpo, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Fulano S.", r.Json.GetProperty("itens")[0].GetProperty("nome").GetString());
    }

    [FatoIntegracao]
    public async Task Duas_lojas_nao_se_misturam()
    {
        var a = await api.PrepararParaReservasAsync();
        var b = await api.PrepararParaReservasAsync();
        await ReservaAvaliadaAsync(a, 0, "Cliente Da A", 1, "Ruim na A");
        await ReservaAvaliadaAsync(b, 0, "Cliente Da B", 5, "Ótima na B");
        await ReservaAvaliadaAsync(b, 1, "Outro Da B", 5, null);

        var ja = (await a.Site.Get(Rota(a))).Json;
        var jb = (await b.Site.Get(Rota(b))).Json;

        Assert.Equal((1, 1.0m), (ja.GetProperty("total").GetInt32(), ja.GetProperty("media").GetDecimal()));
        Assert.Equal(["Ruim na A"], ja.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("comentario").GetString()));
        Assert.Equal((2, 5.0m), (jb.GetProperty("total").GetInt32(), jb.GetProperty("media").GetDecimal()));
        Assert.Equal(["Ótima na B"], jb.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("comentario").GetString()));
    }

    [FatoIntegracao]
    public async Task Slug_inexistente_devolve_404_como_os_outros_endpoints_publicos()
    {
        var loja = await api.PrepararParaReservasAsync();

        var r = await loja.Site.Get("/api/publico/slug-que-nao-existe/chacara/avaliacoes");
        var outro = await loja.Site.Get("/api/publico/slug-que-nao-existe/chacara/dados");

        Assert.Equal(404, r.Codigo);
        Assert.Equal(outro.Codigo, r.Codigo);
        Assert.Equal(outro.Erro, r.Erro);
    }
}
