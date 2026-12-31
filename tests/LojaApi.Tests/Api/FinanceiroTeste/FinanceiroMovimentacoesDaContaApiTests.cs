using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Data na transferência entre contas e o histórico de movimentações da conta (ajustes, entradas/saídas manuais e transferências).
[Collection(ColecaoApi.Nome)]
public class FinanceiroMovimentacoesDaContaApiTests(ApiFixture api)
{
    private static async Task<(int, string)> Erro(Task<Resposta> r) { var x = await r; return (x.Codigo, x.Erro); }

    private static string Movs(Guid conta, string consulta = "") => $"{Rota}/contas/{conta}/movimentacoes{consulta}";

    private static object Transf(Guid origem, Guid destino, decimal valor = 30m, bool registrar = true, string? data = null, string? obs = null) =>
        new { contaOrigemId = origem, contaDestinoId = destino, valor, registrar, data, observacao = obs };

    // ── Parte A: data na transferência ───────────────────────────────────────

    [FatoIntegracao]
    public async Task Transferencia_com_data_grava_as_duas_pontas_ao_meio_dia_utc_no_mesmo_grupo()
    {
        var loja = await api.NovaLojaAsync();
        var origem = await loja.ContaPelaApiAsync("Origem", 100m);
        var destino = await loja.ContaPelaApiAsync("Destino", 0m);
        var dia = DateTime.UtcNow.Date.AddDays(-10);

        (await loja.Painel.Post($"{Rota}/contas/transferencia", Transf(origem, destino, data: dia.ToString("yyyy-MM-dd")))).DeveSerSucesso();

        var saida = Assert.Single(await api.AjustesDaContaNoBancoAsync(origem));
        var entrada = Assert.Single(await api.AjustesDaContaNoBancoAsync(destino));
        var meioDia = new DateTime(dia.Year, dia.Month, dia.Day, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal((meioDia, meioDia), (saida.CriadoEm, entrada.CriadoEm));
        Assert.NotNull(saida.TransferenciaGrupoId);
        Assert.Equal(saida.TransferenciaGrupoId, entrada.TransferenciaGrupoId);
    }

    [FatoIntegracao]
    public async Task Transferencia_com_data_em_formato_iso_tambem_vale_o_dia_ao_meio_dia_utc()
    {
        var loja = await api.NovaLojaAsync();
        var origem = await loja.ContaPelaApiAsync("Origem", 100m);
        var destino = await loja.ContaPelaApiAsync("Destino", 0m);
        var dia = DateTime.UtcNow.Date.AddDays(-3);

        (await loja.Painel.Post($"{Rota}/contas/transferencia", Transf(origem, destino, data: $"{dia:yyyy-MM-dd}T03:00:00"))).DeveSerSucesso();

        Assert.Equal(new DateTime(dia.Year, dia.Month, dia.Day, 12, 0, 0, DateTimeKind.Utc), Assert.Single(await api.AjustesDaContaNoBancoAsync(origem)).CriadoEm);
    }

    [FatoIntegracao]
    public async Task Transferencia_sem_data_usa_o_agora()
    {
        var loja = await api.NovaLojaAsync();
        var origem = await loja.ContaPelaApiAsync("Origem", 100m);
        var destino = await loja.ContaPelaApiAsync("Destino", 0m);
        var antes = DateTime.UtcNow.AddMinutes(-1);

        (await loja.Painel.Post($"{Rota}/contas/transferencia", Transf(origem, destino))).DeveSerSucesso();

        var saida = Assert.Single(await api.AjustesDaContaNoBancoAsync(origem));
        var entrada = Assert.Single(await api.AjustesDaContaNoBancoAsync(destino));
        Assert.InRange(saida.CriadoEm, antes, DateTime.UtcNow.AddMinutes(1));
        Assert.Equal(saida.CriadoEm, entrada.CriadoEm);
    }

    [FatoIntegracao]
    public async Task Transferencia_com_data_no_futuro_devolve_400_e_nao_grava_nada()
    {
        var loja = await api.NovaLojaAsync();
        var origem = await loja.ContaPelaApiAsync("Origem", 100m);
        var destino = await loja.ContaPelaApiAsync("Destino", 5m);

        var r = await loja.Painel.Post($"{Rota}/contas/transferencia", Transf(origem, destino, data: DateTime.UtcNow.Date.AddDays(5).ToString("yyyy-MM-dd")));

        Assert.Equal((400, "A data da transferência não pode ser no futuro."), (r.Codigo, r.Erro));
        Assert.Empty(await api.AjustesDaContaNoBancoAsync(origem));
        Assert.Empty(await api.AjustesDaContaNoBancoAsync(destino));
        Assert.Equal((100m, 5m), ((await api.ContaNoBancoAsync(origem)).SaldoInicial, (await api.ContaNoBancoAsync(destino)).SaldoInicial));
    }

    [FatoIntegracao]
    public async Task Transferencia_de_amanha_em_utc_ainda_vale_para_quem_esta_em_utc_menos_4()
    {
        var loja = await api.NovaLojaAsync();
        var origem = await loja.ContaPelaApiAsync("Origem", 100m);
        var destino = await loja.ContaPelaApiAsync("Destino", 0m);

        var r = await loja.Painel.Post($"{Rota}/contas/transferencia", Transf(origem, destino, data: DateTime.UtcNow.Date.AddDays(1).ToString("yyyy-MM-dd")));

        Assert.Equal(200, r.Codigo);
    }

    [FatoIntegracao]
    public async Task Sem_registrar_a_data_e_ignorada_o_saldo_muda_e_nao_ha_ajuste_nem_erro_de_futuro()
    {
        var loja = await api.NovaLojaAsync();
        var origem = await loja.ContaPelaApiAsync("Origem", 100m);
        var destino = await loja.ContaPelaApiAsync("Destino", 5m);

        var r = await loja.Painel.Post($"{Rota}/contas/transferencia", Transf(origem, destino, registrar: false, data: DateTime.UtcNow.Date.AddDays(400).ToString("yyyy-MM-dd")));

        Assert.Equal((200, 70m, 35m), (r.Codigo, r.Json.GetProperty("saldoOrigem").GetDecimal(), r.Json.GetProperty("saldoDestino").GetDecimal()));
        Assert.Empty(await api.AjustesDaContaNoBancoAsync(origem));
        Assert.Empty(await api.AjustesDaContaNoBancoAsync(destino));
    }

    // ── Parte B: movimentações da conta ──────────────────────────────────────

    [FatoIntegracao]
    public async Task Conta_sem_movimento_devolve_total_zero_e_lista_vazia()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Vazia", 50m);

        var r = await loja.Painel.Get(Movs(conta));

        Assert.Equal(200, r.Codigo);
        Assert.Equal(["total", "itens", "totalEntradas", "totalSaidas"], r.Json.EnumerateObject().Select(x => x.Name));
        Assert.Equal((0m, 0m), (r.Json.GetProperty("totalEntradas").GetDecimal(), r.Json.GetProperty("totalSaidas").GetDecimal()));
        Assert.Equal(0, r.Json.GetProperty("total").GetInt32());
        Assert.Empty(r.Json.GetProperty("itens").EnumerateArray());
    }

    [FatoIntegracao]
    public async Task Movimentacoes_trazem_o_valor_com_sinal_pelo_tipo_a_descricao_e_a_flag_de_transferencia()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Principal", 100m);
        var outra = await loja.ContaPelaApiAsync("Outra", 0m);
        (await loja.Painel.Post($"{Rota}/contas/{conta}/ajuste", new { tipo = "entrada", valor = 40m, novoSaldo = 0m, observacao = "Reforço de caixa" })).DeveSerSucesso();
        (await loja.Painel.Post($"{Rota}/contas/{conta}/ajuste", new { tipo = "saida", valor = 15m, novoSaldo = 0m })).DeveSerSucesso();
        (await loja.Painel.Post($"{Rota}/contas/{conta}/ajuste", new { tipo = "ajuste", novoSaldo = 100m, valor = (decimal?)null, observacao = "Conferência" })).DeveSerSucesso();   // saldo 125 -> 100: diferença -25
        (await loja.Painel.Post($"{Rota}/contas/transferencia", Transf(conta, outra, 10m, obs: "Pagamento"))).DeveSerSucesso();

        var itens = (await loja.Painel.Get(Movs(conta))).Json.GetProperty("itens").EnumerateArray().ToList();

        Assert.Equal(4, itens.Count);
        JsonElement Por(string tipo, bool transf = false) => itens.Single(i => i.GetProperty("tipo").GetString() == tipo && i.GetProperty("transferencia").GetBoolean() == transf);
        Assert.Equal(40m, Por("entrada").GetProperty("valor").GetDecimal());
        Assert.Equal("Reforço de caixa", Por("entrada").GetProperty("descricao").GetString());
        Assert.Equal(-15m, Por("saida").GetProperty("valor").GetDecimal());
        Assert.Equal(JsonValueKind.Null, Por("saida").GetProperty("descricao").ValueKind);
        Assert.Equal(-25m, Por("ajuste").GetProperty("valor").GetDecimal());
        var transferencia = Por("saida", transf: true);
        Assert.Equal(-10m, transferencia.GetProperty("valor").GetDecimal());
        Assert.Equal("Transferência para Outra — Pagamento", transferencia.GetProperty("descricao").GetString());
        Assert.Equal(["id", "data", "tipo", "valor", "descricao", "transferencia", "origem"], itens[0].EnumerateObject().Select(x => x.Name));
        Assert.All(itens, i => Assert.NotEqual(Guid.Empty, i.GetProperty("id").GetGuid()));
    }

    [FatoIntegracao]
    public async Task Movimentacoes_vem_da_mais_recente_para_a_mais_antiga_com_total_e_paginas()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Principal", 0m);
        var baseData = new DateTime(2032, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        await api.NoBancoAsync(async db =>
        {
            for (var i = 0; i < 7; i++)
                db.AjustesContaBancaria.Add(new LojaApi.Models.AjusteContaBancaria { LojaId = loja.Id, ContaBancariaId = conta, Tipo = "entrada", Valor = i + 1, Observacao = $"mov {i}", CriadoEm = baseData.AddDays(i) });
            await db.SaveChangesAsync();
        });

        var pagina1 = (await loja.Painel.Get(Movs(conta, "?pagina=1&porPagina=3"))).Json;
        var pagina2 = (await loja.Painel.Get(Movs(conta, "?pagina=2&porPagina=3"))).Json;
        var pagina3 = (await loja.Painel.Get(Movs(conta, "?pagina=3&porPagina=3"))).Json;

        static IEnumerable<string?> Descricoes(JsonElement j) => j.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("descricao").GetString());
        Assert.Equal(7, pagina1.GetProperty("total").GetInt32());
        Assert.Equal(["mov 6", "mov 5", "mov 4"], Descricoes(pagina1));
        Assert.Equal(["mov 3", "mov 2", "mov 1"], Descricoes(pagina2));
        Assert.Equal(["mov 0"], Descricoes(pagina3));
        Assert.Equal(7, pagina3.GetProperty("total").GetInt32());
        Assert.Equal(baseData.AddDays(6), pagina1.GetProperty("itens")[0].GetProperty("data").GetDateTime().ToUniversalTime());
    }

    [FatoIntegracao]
    public async Task Paginacao_invalida_volta_ao_padrao_e_porPagina_nunca_passa_de_100()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Principal", 0m);
        await api.NoBancoAsync(async db =>
        {
            for (var i = 0; i < 105; i++)
                db.AjustesContaBancaria.Add(new LojaApi.Models.AjusteContaBancaria { LojaId = loja.Id, ContaBancariaId = conta, Tipo = "entrada", Valor = 1m, CriadoEm = new DateTime(2032, 1, 1, 12, 0, 0, DateTimeKind.Utc).AddMinutes(i) });
            await db.SaveChangesAsync();
        });

        Assert.Equal(30, (await loja.Painel.Get(Movs(conta))).Json.GetProperty("itens").GetArrayLength());                          // padrão 30
        Assert.Equal(30, (await loja.Painel.Get(Movs(conta, "?pagina=0&porPagina=0"))).Json.GetProperty("itens").GetArrayLength());   // inválidos
        Assert.Equal(100, (await loja.Painel.Get(Movs(conta, "?porPagina=500"))).Json.GetProperty("itens").GetArrayLength());        // teto
        Assert.Equal(105, (await loja.Painel.Get(Movs(conta, "?porPagina=500"))).Json.GetProperty("total").GetInt32());
    }

    [FatoIntegracao]
    public async Task Uma_transferencia_aparece_nas_duas_contas_com_a_data_escolhida()
    {
        var loja = await api.NovaLojaAsync();
        var origem = await loja.ContaPelaApiAsync("Origem", 100m);
        var destino = await loja.ContaPelaApiAsync("Destino", 0m);
        var dia = DateTime.UtcNow.Date.AddDays(-20);

        (await loja.Painel.Post($"{Rota}/contas/transferencia", Transf(origem, destino, 30m, data: dia.ToString("yyyy-MM-dd")))).DeveSerSucesso();

        var daOrigem = Assert.Single((await loja.Painel.Get(Movs(origem))).Json.GetProperty("itens").EnumerateArray());
        var doDestino = Assert.Single((await loja.Painel.Get(Movs(destino))).Json.GetProperty("itens").EnumerateArray());
        Assert.Equal(("saida", -30m, true), (daOrigem.GetProperty("tipo").GetString(), daOrigem.GetProperty("valor").GetDecimal(), daOrigem.GetProperty("transferencia").GetBoolean()));
        Assert.Equal(("entrada", 30m, true), (doDestino.GetProperty("tipo").GetString(), doDestino.GetProperty("valor").GetDecimal(), doDestino.GetProperty("transferencia").GetBoolean()));
        var meioDia = new DateTime(dia.Year, dia.Month, dia.Day, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(meioDia, daOrigem.GetProperty("data").GetDateTime().ToUniversalTime());
        Assert.Equal(meioDia, doDestino.GetProperty("data").GetDateTime().ToUniversalTime());
    }

    [FatoIntegracao]
    public async Task Movimentacoes_incluem_o_lancamento_pago_da_conta_mas_nao_os_ajustes_de_outras_contas()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Principal", 100m);
        var outra = await loja.ContaPelaApiAsync("Outra", 0m);
        await loja.AvulsoPelaApiAsync(conta, jaPago: true);   // o pagamento do lançamento é uma movimentação da conta (origem "lancamento")
        (await loja.Painel.Post($"{Rota}/contas/{outra}/ajuste", new { tipo = "entrada", valor = 9m, novoSaldo = 0m })).DeveSerSucesso();   // o ajuste da outra conta não

        var r = (await loja.Painel.Get(Movs(conta))).Json;

        Assert.Equal(1, r.GetProperty("total").GetInt32());
        var item = Assert.Single(r.GetProperty("itens").EnumerateArray());
        Assert.Equal(("lancamento", -100m), (item.GetProperty("origem").GetString(), item.GetProperty("valor").GetDecimal()));
    }

    [FatoIntegracao]
    public async Task Conta_de_outra_loja_ou_inexistente_devolve_404_e_nada_vaza()
    {
        var a = await api.NovaLojaAsync();
        var b = await api.NovaLojaAsync();
        var contaA = await a.ContaPelaApiAsync("Da A", 10m);
        (await a.Painel.Post($"{Rota}/contas/{contaA}/ajuste", new { tipo = "entrada", valor = 7m, novoSaldo = 0m, observacao = "segredo da A" })).DeveSerSucesso();

        var r = await b.Painel.Get(Movs(contaA));
        var inexistente = await b.Painel.Get(Movs(Guid.NewGuid()));

        Assert.Equal(404, r.Codigo);
        Assert.DoesNotContain("segredo da A", r.Corpo);
        Assert.Equal(404, inexistente.Codigo);
        Assert.Equal(1, (await a.Painel.Get(Movs(contaA))).Json.GetProperty("total").GetInt32());
    }

    [FatoIntegracao]
    public async Task Exige_login()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();

        Assert.Equal(401, (await loja.Site.Get(Movs(conta))).Codigo);
    }
}
