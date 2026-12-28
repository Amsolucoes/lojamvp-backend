using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace LojaApi.Tests.Api.ChacaraTeste;

// Painel da chácara: o recorte do mês é por DIA. Reserva que começa no último dia entra nesse mês; a que termina no dia 1 entra nos dois meses;
// nenhuma reserva é contada em dois meses sem de fato atravessá-los. Datas FIXAS (não dependem do dia de hoje).
[Collection(ColecaoApi.Nome)]
public class DashboardChacaraRecorteDoMesApiTests(ApiFixture api)
{
    private static DateTime D(int ano, int mes, int dia) => new(ano, mes, dia, 0, 0, 0, DateTimeKind.Utc);

    private static async Task<JsonElement> PainelAsync(LojaTeste loja, int ano) => (await loja.Painel.Get($"/api/chacara/dashboard?ano={ano}")).Json;

    private static JsonElement Mes(JsonElement painel, int mes) => painel.GetProperty("meses").EnumerateArray().Single(m => m.GetProperty("mes").GetInt32() == mes);

    private static (int Qtd, int Dias) QtdEDias(JsonElement mes) => (mes.GetProperty("qtdReservas").GetInt32(), mes.GetProperty("diasOcupados").GetInt32());

    private static async Task<int> ReservarAsync(LojaTeste loja, DateTime ini, DateTime fim, decimal valor = 3000m, decimal valorPago = 0m)
    {
        var r = await loja.CriarReservaManualAsync(ini, fim, valor: valor, valorPago: valorPago);
        Assert.Equal(200, r.Codigo);
        return r.Id;
    }

    // ── Começa no último dia do mês (28, 29, 30 e 31 dias) ──

    [TeoriaIntegracao]
    [InlineData(2032, 1, 31)]    // 31 dias
    [InlineData(2032, 4, 30)]    // 30 dias
    [InlineData(2032, 2, 29)]    // fevereiro bissexto: 29 dias
    [InlineData(2033, 2, 28)]    // fevereiro comum: 28 dias
    public async Task Reserva_de_um_dia_no_ultimo_dia_do_mes_entra_so_nesse_mes(int ano, int mes, int ultimoDia)
    {
        var loja = await api.PrepararParaReservasAsync();
        await ReservarAsync(loja, D(ano, mes, ultimoDia), D(ano, mes, ultimoDia));

        var painel = await PainelAsync(loja, ano);

        Assert.Equal((1, 1), QtdEDias(Mes(painel, mes)));
        Assert.Equal(3000m, Mes(painel, mes).GetProperty("receita").GetDecimal());
        Assert.Equal(Math.Round(100m / ultimoDia, 1), Mes(painel, mes).GetProperty("percentualOcupado").GetDecimal());
        Assert.Equal(1, painel.GetProperty("meses").EnumerateArray().Sum(m => m.GetProperty("qtdReservas").GetInt32()));      // não conta em dois meses
        Assert.Equal(1, painel.GetProperty("meses").EnumerateArray().Sum(m => m.GetProperty("diasOcupados").GetInt32()));
        Assert.Equal(1, painel.GetProperty("totalReservas").GetInt32());
    }

    [FatoIntegracao]
    public async Task Reserva_que_comeca_no_ultimo_dia_e_dura_mais_dias_conta_o_dia_no_mes_de_inicio_e_o_resto_no_seguinte()
    {
        var loja = await api.PrepararParaReservasAsync();
        await ReservarAsync(loja, D(2032, 5, 31), D(2032, 6, 2), valor: 3000m, valorPago: 300m);   // 31/05, 01/06 e 02/06

        var painel = await PainelAsync(loja, 2032);

        Assert.Equal((1, 1), QtdEDias(Mes(painel, 5)));
        Assert.Equal((1, 2), QtdEDias(Mes(painel, 6)));
        Assert.Equal(1000m, Mes(painel, 5).GetProperty("receita").GetDecimal());     // 1/3 do valor
        Assert.Equal(2000m, Mes(painel, 6).GetProperty("receita").GetDecimal());     // 2/3
        Assert.Equal(100m, Mes(painel, 5).GetProperty("pago").GetDecimal());
        Assert.Equal(200m, Mes(painel, 6).GetProperty("pago").GetDecimal());
        Assert.Equal(2700m, painel.GetProperty("totalPendente").GetDecimal());       // 3000 − 300, as partes batem com o total
        Assert.Equal(300m, painel.GetProperty("totalPago").GetDecimal());
        Assert.Equal(1, painel.GetProperty("totalReservas").GetInt32());              // uma reserva só no total do período
    }

    [FatoIntegracao]
    public async Task Reserva_que_comeca_em_31_12_conta_dezembro_e_janeiro_do_ano_seguinte()
    {
        var loja = await api.PrepararParaReservasAsync();
        await ReservarAsync(loja, D(2032, 12, 31), D(2033, 1, 2));

        var painel2032 = await PainelAsync(loja, 2032);
        var painel2033 = await PainelAsync(loja, 2033);

        Assert.Equal((1, 1), QtdEDias(Mes(painel2032, 12)));        // 31/12
        Assert.Equal((1, 2), QtdEDias(Mes(painel2033, 1)));         // 01/01 e 02/01
        Assert.Equal(1000m, Mes(painel2032, 12).GetProperty("receita").GetDecimal());
        Assert.Equal(2000m, Mes(painel2033, 1).GetProperty("receita").GetDecimal());
        Assert.Equal(1, painel2032.GetProperty("totalReservas").GetInt32());
        Assert.Equal(1, painel2033.GetProperty("totalReservas").GetInt32());
    }

    // ── Pontas ──

    [FatoIntegracao]
    public async Task Reserva_que_comeca_no_mes_anterior_e_termina_no_dia_1_aparece_nos_dois_meses()
    {
        var loja = await api.PrepararParaReservasAsync();
        await ReservarAsync(loja, D(2032, 7, 30), D(2032, 8, 1));      // 30/07, 31/07 e 01/08

        var painel = await PainelAsync(loja, 2032);

        Assert.Equal((1, 2), QtdEDias(Mes(painel, 7)));
        Assert.Equal((1, 1), QtdEDias(Mes(painel, 8)));
        Assert.Equal(2000m, Mes(painel, 7).GetProperty("receita").GetDecimal());
        Assert.Equal(1000m, Mes(painel, 8).GetProperty("receita").GetDecimal());
        Assert.Equal(0, QtdEDias(Mes(painel, 9)).Qtd);
    }

    [FatoIntegracao]
    public async Task Reserva_de_um_dia_so_no_dia_1_conta_so_naquele_mes()
    {
        var loja = await api.PrepararParaReservasAsync();
        await ReservarAsync(loja, D(2032, 9, 1), D(2032, 9, 1));

        var painel = await PainelAsync(loja, 2032);

        Assert.Equal((1, 1), QtdEDias(Mes(painel, 9)));
        Assert.Equal((0, 0), QtdEDias(Mes(painel, 8)));         // o mês anterior não conta
        Assert.Equal(1, painel.GetProperty("meses").EnumerateArray().Sum(m => m.GetProperty("qtdReservas").GetInt32()));
    }

    [FatoIntegracao]
    public async Task Reserva_que_comeca_no_dia_1_e_fica_dentro_do_mes_nao_vaza_para_o_mes_anterior()
    {
        var loja = await api.PrepararParaReservasAsync();
        await ReservarAsync(loja, D(2032, 10, 1), D(2032, 10, 3));

        var painel = await PainelAsync(loja, 2032);

        Assert.Equal((1, 3), QtdEDias(Mes(painel, 10)));
        Assert.Equal((0, 0), QtdEDias(Mes(painel, 9)));
        Assert.Equal((0, 0), QtdEDias(Mes(painel, 11)));
    }

    [FatoIntegracao]
    public async Task Reserva_que_atravessa_o_mes_no_meio_divide_os_dias_certos()
    {
        var loja = await api.PrepararParaReservasAsync();
        await ReservarAsync(loja, D(2032, 3, 30), D(2032, 4, 2), valor: 4000m);     // 30/03, 31/03, 01/04 e 02/04

        var painel = await PainelAsync(loja, 2032);

        Assert.Equal((1, 2), QtdEDias(Mes(painel, 3)));
        Assert.Equal((1, 2), QtdEDias(Mes(painel, 4)));
        Assert.Equal(2000m, Mes(painel, 3).GetProperty("receita").GetDecimal());
        Assert.Equal(2000m, Mes(painel, 4).GetProperty("receita").GetDecimal());
    }

    [FatoIntegracao]
    public async Task Reservas_de_meses_diferentes_nao_se_misturam()
    {
        var loja = await api.PrepararParaReservasAsync();
        await ReservarAsync(loja, D(2032, 1, 31), D(2032, 1, 31));
        await ReservarAsync(loja, D(2032, 2, 1), D(2032, 2, 1));
        await ReservarAsync(loja, D(2032, 2, 29), D(2032, 2, 29));
        await ReservarAsync(loja, D(2032, 3, 1), D(2032, 3, 1));

        var painel = await PainelAsync(loja, 2032);

        Assert.Equal([(1, 1), (2, 2), (1, 1)], new[] { QtdEDias(Mes(painel, 1)), QtdEDias(Mes(painel, 2)), QtdEDias(Mes(painel, 3)) });
        Assert.Equal(4, painel.GetProperty("totalReservas").GetInt32());
    }

    // ── Em negociação ──

    [FatoIntegracao]
    public async Task Reserva_em_negociacao_que_comeca_no_ultimo_dia_tambem_entra_no_mes()
    {
        var loja = await api.PrepararParaReservasAsync();
        var id = await ReservarAsync(loja, D(2032, 8, 31), D(2032, 9, 1), valor: 2000m);
        await api.NoBancoAsync(db => db.Reservas.Where(r => r.Id == id).ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, "pendente_pagamento").SetProperty(r => r.ExpiraEm, (DateTime?)null)));

        var painel = await PainelAsync(loja, 2032);

        Assert.Equal(1, Mes(painel, 8).GetProperty("qtdNegociacao").GetInt32());
        Assert.Equal(1, Mes(painel, 8).GetProperty("diasOcupadosNegociacao").GetInt32());
        Assert.Equal(1000m, Mes(painel, 8).GetProperty("valorNegociacao").GetDecimal());
        Assert.Equal(1, Mes(painel, 9).GetProperty("qtdNegociacao").GetInt32());
        Assert.Equal(1, Mes(painel, 9).GetProperty("diasOcupadosNegociacao").GetInt32());
        Assert.Equal(1, painel.GetProperty("totalNegociacao").GetInt32());
        Assert.Equal(0, QtdEDias(Mes(painel, 8)).Qtd);        // não é confirmada: não entra nas confirmadas
    }

    [FatoIntegracao]
    public async Task Isolamento_entre_lojas_o_painel_so_conta_as_reservas_da_propria_loja()
    {
        var a = await api.PrepararParaReservasAsync();
        var b = await api.PrepararParaReservasAsync();
        await ReservarAsync(a, D(2032, 11, 30), D(2032, 11, 30));
        await ReservarAsync(b, D(2032, 11, 30), D(2032, 11, 30));
        await ReservarAsync(b, D(2032, 11, 29), D(2032, 11, 29));

        Assert.Equal((1, 1), QtdEDias(Mes(await PainelAsync(a, 2032), 11)));
        Assert.Equal((2, 2), QtdEDias(Mes(await PainelAsync(b, 2032), 11)));
    }
}
