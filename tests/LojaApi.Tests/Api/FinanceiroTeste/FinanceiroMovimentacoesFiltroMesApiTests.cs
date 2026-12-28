using System.Text.Json;
using LojaApi.Models;
using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Movimentações da conta com filtro por mês (ano + mês, em UTC) e os totais de entradas e saídas do filtro inteiro.
[Collection(ColecaoApi.Nome)]
public class FinanceiroMovimentacoesFiltroMesApiTests(ApiFixture api)
{
    private static string Movs(Guid conta, string consulta = "") => $"{Rota}/contas/{conta}/movimentacoes{consulta}";

    private static DateTime Utc(int ano, int mes, int dia, int hora = 12, int minuto = 0, int segundo = 0) => new(ano, mes, dia, hora, minuto, segundo, DateTimeKind.Utc);

    private Task SemearAsync(Guid lojaId, Guid conta, params (string Tipo, decimal Valor, DateTime Quando, string? Obs)[] movimentos) => api.NoBancoAsync(async db =>
    {
        foreach (var (tipo, valor, quando, obs) in movimentos)
            db.AjustesContaBancaria.Add(new AjusteContaBancaria { LojaId = lojaId, ContaBancariaId = conta, Tipo = tipo, Valor = valor, CriadoEm = quando, Observacao = obs });
        await db.SaveChangesAsync();
    });

    private static IEnumerable<string?> Descricoes(Resposta r) => r.Json.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("descricao").GetString());
    private static (decimal, decimal) Totais(Resposta r) => (r.Json.GetProperty("totalEntradas").GetDecimal(), r.Json.GetProperty("totalSaidas").GetDecimal());

    [FatoIntegracao]
    public async Task Filtra_so_o_mes_pedido_incluindo_as_bordas_do_mes()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Principal", 0m);
        await SemearAsync(loja.Id, conta,
            ("entrada", 1m, Utc(2032, 4, 30, 23, 59, 59), "abril fim"),        // fora (mês anterior)
            ("entrada", 2m, Utc(2032, 5, 1, 0, 0, 0), "maio início"),          // dentro: o dia 1 às 00:00 UTC conta
            ("entrada", 3m, Utc(2032, 5, 15), "maio meio"),
            ("entrada", 4m, Utc(2032, 5, 31, 23, 59, 59), "maio fim"),         // dentro
            ("entrada", 5m, Utc(2032, 6, 1, 0, 0, 0), "junho início"));        // fora: o dia 1 do mês seguinte às 00:00 já é outro mês

        var r = await loja.Painel.Get(Movs(conta, "?ano=2032&mes=5"));

        Assert.Equal(200, r.Codigo);
        Assert.Equal(["maio fim", "maio meio", "maio início"], Descricoes(r));
        Assert.Equal(3, r.Json.GetProperty("total").GetInt32());
    }

    [FatoIntegracao]
    public async Task Borda_da_virada_do_ano_31_12_as_2359_e_01_01_as_0000_ficam_cada_uma_no_seu_mes()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Principal", 0m);
        await SemearAsync(loja.Id, conta,
            ("entrada", 10m, Utc(2031, 12, 31, 23, 59, 0), "último de dezembro"),
            ("entrada", 20m, Utc(2032, 1, 1, 0, 0, 0), "primeiro de janeiro"));

        var dezembro = await loja.Painel.Get(Movs(conta, "?ano=2031&mes=12"));
        var janeiro = await loja.Painel.Get(Movs(conta, "?ano=2032&mes=1"));

        Assert.Equal(["último de dezembro"], Descricoes(dezembro));
        Assert.Equal(["primeiro de janeiro"], Descricoes(janeiro));
    }

    [FatoIntegracao]
    public async Task Total_e_paginacao_valem_dentro_do_mes_e_os_totais_somam_o_mes_inteiro_nao_so_a_pagina()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Principal", 0m);
        await SemearAsync(loja.Id, conta,
            ("entrada", 100m, Utc(2032, 5, 1), "e100"),
            ("entrada", 50m, Utc(2032, 5, 2), "e50"),
            ("saida", 30m, Utc(2032, 5, 3), "s30"),
            ("ajuste", 20m, Utc(2032, 5, 4), "a+20"),       // ajuste positivo conta como entrada
            ("ajuste", -10m, Utc(2032, 5, 5), "a-10"),      // ajuste negativo conta como saída (em módulo)
            ("saida", 5m, Utc(2032, 5, 6), "s5"),
            ("entrada", 999m, Utc(2032, 4, 20), "fora do mês"),
            ("saida", 888m, Utc(2032, 6, 20), "fora do mês 2"));

        var pagina1 = await loja.Painel.Get(Movs(conta, "?ano=2032&mes=5&pagina=1&porPagina=2"));
        var pagina3 = await loja.Painel.Get(Movs(conta, "?ano=2032&mes=5&pagina=3&porPagina=2"));

        Assert.Equal(6, pagina1.Json.GetProperty("total").GetInt32());
        Assert.Equal(["s5", "a-10"], Descricoes(pagina1));
        Assert.Equal(new[] { "e50", "e100" }, Descricoes(pagina3));
        Assert.Equal((170m, 45m), Totais(pagina1));      // entradas 100+50+20, saídas 30+10+5 — do mês inteiro
        Assert.Equal((170m, 45m), Totais(pagina3));      // iguais em qualquer página
    }

    [FatoIntegracao]
    public async Task Sem_filtro_devolve_tudo_e_os_totais_valem_para_todas_as_movimentacoes()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Principal", 0m);
        await SemearAsync(loja.Id, conta,
            ("entrada", 100m, Utc(2032, 3, 1), "março"),
            ("saida", 40m, Utc(2032, 4, 1), "abril"),
            ("ajuste", -5m, Utc(2033, 1, 1), "janeiro seguinte"));

        var r = await loja.Painel.Get(Movs(conta));

        Assert.Equal(3, r.Json.GetProperty("total").GetInt32());
        Assert.Equal(["janeiro seguinte", "abril", "março"], Descricoes(r));
        Assert.Equal((100m, 45m), Totais(r));
    }

    [FatoIntegracao]
    public async Task Mes_sem_movimento_devolve_zeros()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Principal", 0m);
        await SemearAsync(loja.Id, conta, ("entrada", 100m, Utc(2032, 3, 1), "março"));

        var r = await loja.Painel.Get(Movs(conta, "?ano=2032&mes=7"));

        Assert.Equal(200, r.Codigo);
        Assert.Equal(0, r.Json.GetProperty("total").GetInt32());
        Assert.Empty(r.Json.GetProperty("itens").EnumerateArray());
        Assert.Equal((0m, 0m), Totais(r));
    }

    [FatoIntegracao]
    public async Task Parametros_invalidos_devolvem_400_com_mensagem_clara()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Principal", 0m);

        async Task<(int, string)> Pede(string consulta) { var r = await loja.Painel.Get(Movs(conta, consulta)); return (r.Codigo, r.Codigo == 400 ? r.Erro : ""); }

        Assert.Equal((400, "Informe ano e mês juntos."), await Pede("?ano=2032"));
        Assert.Equal((400, "Informe ano e mês juntos."), await Pede("?mes=5"));
        Assert.Equal((400, "Mês inválido."), await Pede("?ano=2032&mes=13"));
        Assert.Equal((400, "Mês inválido."), await Pede("?ano=2032&mes=0"));
        Assert.Equal((400, "Ano inválido."), await Pede("?ano=1999&mes=5"));
        Assert.Equal((400, "Ano inválido."), await Pede("?ano=2101&mes=5"));
        Assert.Equal(200, (await Pede("?ano=2000&mes=1")).Item1);       // limites válidos
        Assert.Equal(200, (await Pede("?ano=2100&mes=12")).Item1);
    }

    [FatoIntegracao]
    public async Task Isolamento_entre_lojas_conta_alheia_404_e_movimentos_de_outras_lojas_nao_entram_nos_totais()
    {
        var a = await api.NovaLojaAsync();
        var b = await api.NovaLojaAsync();
        var contaA = await a.ContaPelaApiAsync("Da A", 0m);
        var contaB = await b.ContaPelaApiAsync("Da B", 0m);
        await SemearAsync(a.Id, contaA, ("entrada", 10m, Utc(2032, 5, 10), "da A"));
        await SemearAsync(b.Id, contaB, ("entrada", 777m, Utc(2032, 5, 10), "segredo da B"), ("saida", 555m, Utc(2032, 5, 11), "segredo 2"));

        var propria = await a.Painel.Get(Movs(contaA, "?ano=2032&mes=5"));
        var alheia = await a.Painel.Get(Movs(contaB, "?ano=2032&mes=5"));

        Assert.Equal((10m, 0m), Totais(propria));
        Assert.Equal(["da A"], Descricoes(propria));
        Assert.Equal(404, alheia.Codigo);
        Assert.DoesNotContain("segredo", alheia.Corpo);
    }
}
