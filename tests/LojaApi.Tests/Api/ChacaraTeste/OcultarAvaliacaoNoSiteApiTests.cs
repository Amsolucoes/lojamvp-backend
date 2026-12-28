using System.Text.Json;
using LojaApi.Domain.Chacara;
using Microsoft.EntityFrameworkCore;

namespace LojaApi.Tests.Api.ChacaraTeste;

// O dono pode OCULTAR uma avaliação do site público sem apagá-la: some dos comentários, mas continua na média e no total.
[Collection(ColecaoApi.Nome)]
public class OcultarAvaliacaoNoSiteApiTests(ApiFixture api)
{
    private static string Rota(int reservaId) => $"/api/chacara/reservas/{reservaId}/avaliacao-site";
    private static string Publica(LojaTeste loja) => $"{loja.Publico}/avaliacoes";

    private Task AvaliarAsync(int reservaId, int nota, string? comentario) => api.NoBancoAsync(async db =>
    {
        db.AvaliacoesChacara.Add(AvaliacaoChacara.Criar(reservaId, nota, comentario));
        await db.SaveChangesAsync();
    });

    private async Task<int> ReservaAvaliadaAsync(LojaTeste loja, int semana, string nome, int nota, string? comentario)
    {
        var id = (await loja.CriarReservaManualAsync(Datas.SextaNoMesmoMes(semana * 2), Datas.SextaNoMesmoMes(semana * 2).AddDays(1), nome: nome)).Id;
        await AvaliarAsync(id, nota, comentario);
        return id;
    }

    private Task<bool> OcultaNoBancoAsync(int reservaId) =>
        api.NoBancoAsync(db => db.AvaliacoesChacara.AsNoTracking().Where(a => a.ReservaId == reservaId).Select(a => a.OcultaNoSite).SingleAsync());

    private static IEnumerable<string?> Comentarios(Resposta r) => r.Json.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("comentario").GetString());

    [FatoIntegracao]
    public async Task Oculta_some_dos_comentarios_do_site_mas_continua_na_media_e_no_total_e_reexibir_volta()
    {
        var loja = await api.PrepararParaReservasAsync();
        await ReservaAvaliadaAsync(loja, 0, "Maria Souza", 5, "Adorei");
        var b = await ReservaAvaliadaAsync(loja, 1, "João Alves", 1, "Péssimo, horrível");

        var oculta = await loja.Painel.Patch(Rota(b), new { oculta = true });

        Assert.Equal(200, oculta.Codigo);
        Assert.Equal((b, true), (oculta.Json.GetProperty("id").GetInt32(), oculta.Json.GetProperty("oculta").GetBoolean()));
        var publica = await loja.Site.Get(Publica(loja));
        Assert.Equal(["Adorei"], Comentarios(publica));
        Assert.Equal(2, publica.Json.GetProperty("total").GetInt32());                  // ocultar não falseia a nota
        Assert.Equal(3.0m, publica.Json.GetProperty("media").GetDecimal());            // (5+1)/2
        Assert.True(await OcultaNoBancoAsync(b));                                      // continua gravada, só oculta

        var reexibida = await loja.Painel.Patch(Rota(b), new { oculta = false });

        Assert.False(reexibida.Json.GetProperty("oculta").GetBoolean());
        Assert.Equal(new[] { "Adorei", "Péssimo, horrível" }, Comentarios(await loja.Site.Get(Publica(loja))).Order());
        Assert.False(await OcultaNoBancoAsync(b));
    }

    [FatoIntegracao]
    public async Task Ocultar_e_reexibir_sao_idempotentes()
    {
        var loja = await api.PrepararParaReservasAsync();
        var id = await ReservaAvaliadaAsync(loja, 0, "Maria Souza", 4, "Bom");

        Assert.Equal(200, (await loja.Painel.Patch(Rota(id), new { oculta = true })).Codigo);
        var denovo = await loja.Painel.Patch(Rota(id), new { oculta = true });
        Assert.Equal((200, true), (denovo.Codigo, denovo.Json.GetProperty("oculta").GetBoolean()));
        Assert.Equal(200, (await loja.Painel.Patch(Rota(id), new { oculta = false })).Codigo);
        var outra = await loja.Painel.Patch(Rota(id), new { oculta = false });
        Assert.Equal((200, false), (outra.Codigo, outra.Json.GetProperty("oculta").GetBoolean()));
    }

    [FatoIntegracao]
    public async Task Lista_de_reservas_traz_ocultaNoSite()
    {
        var loja = await api.PrepararParaReservasAsync();
        var oculta = await ReservaAvaliadaAsync(loja, 0, "Ana Lima", 2, "Meh");
        var visivel = await ReservaAvaliadaAsync(loja, 1, "Beto Dias", 5, "Top");
        await loja.Painel.Patch(Rota(oculta), new { oculta = true });

        var lista = (await loja.Painel.Get("/api/chacara/reservas")).Json.EnumerateArray().ToList();

        bool Flag(int id) => lista.First(r => r.GetProperty("id").GetInt32() == id).GetProperty("avaliacaoChacara").GetProperty("ocultaNoSite").GetBoolean();
        Assert.True(Flag(oculta));
        Assert.False(Flag(visivel));
    }

    [FatoIntegracao]
    public async Task Reserva_sem_avaliacao_devolve_400()
    {
        var loja = await api.PrepararParaReservasAsync();
        var id = (await loja.CriarReservaManualAsync(Datas.Sexta(), Datas.Sabado())).Id;

        var r = await loja.Painel.Patch(Rota(id), new { oculta = true });

        Assert.Equal(400, r.Codigo);
        Assert.Equal("Esta reserva ainda não tem avaliação.", r.Erro);
    }

    [FatoIntegracao]
    public async Task Reserva_inexistente_ou_de_outra_loja_devolve_404_e_nao_muda_nada()
    {
        var a = await api.PrepararParaReservasAsync();
        var b = await api.PrepararParaReservasAsync();
        var reservaA = await ReservaAvaliadaAsync(a, 0, "Cliente A", 5, "Da A");

        Assert.Equal(404, (await b.Painel.Patch(Rota(reservaA), new { oculta = true })).Codigo);
        Assert.Equal(404, (await a.Painel.Patch(Rota(int.MaxValue), new { oculta = true })).Codigo);

        Assert.False(await OcultaNoBancoAsync(reservaA));
        Assert.Equal(["Da A"], Comentarios(await a.Site.Get(Publica(a))));
    }

    [FatoIntegracao]
    public async Task Ocultar_na_loja_A_nao_mexe_na_publica_da_loja_B()
    {
        var a = await api.PrepararParaReservasAsync();
        var b = await api.PrepararParaReservasAsync();
        var reservaA = await ReservaAvaliadaAsync(a, 0, "Cliente A", 3, "Comentário A");
        await ReservaAvaliadaAsync(b, 0, "Cliente B", 4, "Comentário B");

        await a.Painel.Patch(Rota(reservaA), new { oculta = true });

        Assert.Empty(Comentarios(await a.Site.Get(Publica(a))));
        Assert.Equal(["Comentário B"], Comentarios(await b.Site.Get(Publica(b))));
    }

    [FatoIntegracao]
    public async Task Exige_login()
    {
        var loja = await api.PrepararParaReservasAsync();
        var id = await ReservaAvaliadaAsync(loja, 0, "Maria Souza", 4, "Bom");

        Assert.Equal(401, (await loja.Site.Patch(Rota(id), new { oculta = true })).Codigo);
        Assert.False(await OcultaNoBancoAsync(id));
    }
}
