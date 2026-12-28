using System.Text.Json;
using LojaApi.Domain.Chacara;
using Microsoft.EntityFrameworkCore;

namespace LojaApi.Tests.Api.ChacaraTeste;

// A avaliação que o cliente deixou pelo link público aparece em cada reserva da lista do dono (campo "avaliacaoChacara").
[Collection(ColecaoApi.Nome)]
public class AvaliacaoNaReservaApiTests(ApiFixture api)
{
    private Task AvaliarAsync(int reservaId, int nota, string? comentario, DateTime? criadoEm = null) => api.NoBancoAsync(async db =>
    {
        var a = AvaliacaoChacara.Criar(reservaId, nota, comentario);
        if (criadoEm.HasValue) a.CriadoEm = criadoEm.Value;
        db.AvaliacoesChacara.Add(a);
        await db.SaveChangesAsync();
    });

    private static JsonElement Reserva(JsonElement lista, int id) => lista.EnumerateArray().First(r => r.GetProperty("id").GetInt32() == id);

    [FatoIntegracao]
    public async Task Reserva_sem_avaliacao_devolve_avaliacaoChacara_nula()
    {
        var loja = await api.PrepararParaReservasAsync();
        var id = (await loja.CriarReservaManualAsync(Datas.Sexta(), Datas.Sabado())).Id;

        var r = Reserva((await loja.Painel.Get("/api/chacara/reservas")).Json, id);

        Assert.True(r.TryGetProperty("avaliacaoChacara", out var campo));   // o campo existe, com null
        Assert.Equal(JsonValueKind.Null, campo.ValueKind);
    }

    [FatoIntegracao]
    public async Task Reserva_avaliada_devolve_nota_comentario_e_criadoEm()
    {
        var loja = await api.PrepararParaReservasAsync();
        var id = (await loja.CriarReservaManualAsync(Datas.Sexta(), Datas.Sabado())).Id;
        var quando = new DateTime(2032, 5, 20, 15, 30, 0, DateTimeKind.Utc);
        await AvaliarAsync(id, 4, "  Ótima estadia  ", quando);

        var r = Reserva((await loja.Painel.Get("/api/chacara/reservas")).Json, id);

        var av = r.GetProperty("avaliacaoChacara");
        Assert.Equal(["nota", "comentario", "criadoEm", "ocultaNoSite"], av.EnumerateObject().Select(x => x.Name));
        Assert.False(av.GetProperty("ocultaNoSite").GetBoolean());   // por padrão aparece no site   // só isso: sem vazar o resto
        Assert.Equal((4, "Ótima estadia"), (av.GetProperty("nota").GetInt32(), av.GetProperty("comentario").GetString()));
        Assert.Equal(quando, av.GetProperty("criadoEm").GetDateTime().ToUniversalTime());
    }

    [FatoIntegracao]
    public async Task Avaliacao_sem_comentario_devolve_comentario_nulo()
    {
        var loja = await api.PrepararParaReservasAsync();
        var id = (await loja.CriarReservaManualAsync(Datas.Sexta(), Datas.Sabado())).Id;
        await AvaliarAsync(id, 5, null);

        var av = Reserva((await loja.Painel.Get("/api/chacara/reservas")).Json, id).GetProperty("avaliacaoChacara");

        Assert.Equal(5, av.GetProperty("nota").GetInt32());
        Assert.Equal(JsonValueKind.Null, av.GetProperty("comentario").ValueKind);
    }

    [FatoIntegracao]
    public async Task Lista_com_varias_reservas_liga_cada_avaliacao_na_reserva_certa()
    {
        var loja = await api.PrepararParaReservasAsync();
        var a = (await loja.CriarReservaManualAsync(Datas.Sexta(), Datas.Sabado(), nome: "A")).Id;
        var b = (await loja.CriarReservaManualAsync(Datas.Sexta().AddDays(14), Datas.Sabado().AddDays(14), nome: "B")).Id;
        var c = (await loja.CriarReservaManualAsync(Datas.Sexta().AddDays(28), Datas.Sabado().AddDays(28), nome: "C")).Id;
        await AvaliarAsync(a, 3, "regular");
        await AvaliarAsync(c, 5, "perfeita");

        var lista = (await loja.Painel.Get("/api/chacara/reservas")).Json;

        Assert.Equal(3, Reserva(lista, a).GetProperty("avaliacaoChacara").GetProperty("nota").GetInt32());
        Assert.Equal(JsonValueKind.Null, Reserva(lista, b).GetProperty("avaliacaoChacara").ValueKind);
        Assert.Equal("perfeita", Reserva(lista, c).GetProperty("avaliacaoChacara").GetProperty("comentario").GetString());
    }

    [FatoIntegracao]
    public async Task Duas_lojas_nao_se_misturam()
    {
        var a = await api.PrepararParaReservasAsync();
        var b = await api.PrepararParaReservasAsync();
        var reservaA = (await a.CriarReservaManualAsync(Datas.Sexta(), Datas.Sabado())).Id;
        var reservaB = (await b.CriarReservaManualAsync(Datas.Sexta(), Datas.Sabado())).Id;
        await AvaliarAsync(reservaA, 2, "da loja A");
        await AvaliarAsync(reservaB, 5, "da loja B");

        var listaA = (await a.Painel.Get("/api/chacara/reservas")).Json;
        var listaB = (await b.Painel.Get("/api/chacara/reservas")).Json;

        Assert.Single(listaA.EnumerateArray());
        Assert.Equal("da loja A", Reserva(listaA, reservaA).GetProperty("avaliacaoChacara").GetProperty("comentario").GetString());
        Assert.Single(listaB.EnumerateArray());
        Assert.Equal("da loja B", Reserva(listaB, reservaB).GetProperty("avaliacaoChacara").GetProperty("comentario").GetString());
    }

    [FatoIntegracao]
    public async Task O_resto_da_reserva_continua_igual_e_outros_endpoints_nao_quebram()
    {
        var loja = await api.PrepararParaReservasAsync();
        var criada = await loja.CriarReservaManualAsync(Datas.Sexta(), Datas.Domingo(), valor: 5500, valorPago: 2000);   // devolve a reserva sem avaliação
        var id = criada.Id;
        await AvaliarAsync(id, 4, "bom");

        var daLista = Reserva((await loja.Painel.Get("/api/chacara/reservas")).Json, id);

        Assert.Equal((5500m, 2000m, "confirmada"), (daLista.GetProperty("valor").GetDecimal(), daLista.GetProperty("valorPago").GetDecimal(), daLista.GetProperty("status").GetString()));
        Assert.Equal(200, criada.Codigo);
        if (criada.Json.TryGetProperty("avaliacaoChacara", out var emOutroEndpoint))
            Assert.Equal(JsonValueKind.Null, emOutroEndpoint.ValueKind);   // fora da lista: ausente ou nulo, nunca preenchido
        var perdidas = await loja.Painel.Get("/api/chacara/reservas/perdidas");
        Assert.Equal(200, perdidas.Codigo);
    }
}
