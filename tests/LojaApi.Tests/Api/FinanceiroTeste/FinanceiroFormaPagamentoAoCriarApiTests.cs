using System.Text.Json;
using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Forma de pagamento (opcional) ao criar já pago: avulso, parcelado (1ª parcela) e fixo (1ª ocorrência). Só o lançamento pago guarda a forma.
[Collection(ColecaoApi.Nome)]
public class FinanceiroFormaPagamentoAoCriarApiTests(ApiFixture api)
{
    private const string Invalida = "Forma de pagamento inválida. Use pix, boleto, débito, crédito, dinheiro, transferência ou outro.";

    private static string? Forma(JsonElement linha) =>
        linha.GetProperty("formaPagamento").ValueKind == JsonValueKind.Null ? null : linha.GetProperty("formaPagamento").GetString();

    private static async Task<(int, string)> Erro(Task<Resposta> r) { var x = await r; return (x.Codigo, x.Erro); }

    private static object Avulso(Guid conta, bool jaPago, string? forma, string tipo = "pagar") => new
    {
        contaBancariaId = conta, tipo, descricao = "Luz", valor = 80m, vencimento = "2032-03-10", jaPago, formaPagamento = forma,
    };

    // ── Avulso ───────────────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Avulso_ja_pago_com_forma_grava_e_devolve_na_listagem_de_pagar_e_de_receber()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();

        var pagar = (await loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, true, " PIX "))).Json.GetProperty("id").GetGuid();
        var receber = (await loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, true, "transferência", "receber"))).Json.GetProperty("id").GetGuid();

        Assert.Equal("pix", (await api.LancamentoNoBancoPorIdAsync(pagar)).FormaPagamento);
        Assert.Equal("transferencia", (await api.LancamentoNoBancoPorIdAsync(receber)).FormaPagamento);
        var unificado = (await loja.Painel.Get($"{Rota}/pagar-unificado?ano=2032&mes=3")).Json.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == pagar);
        Assert.Equal("pix", Forma(unificado));
        var aReceber = (await loja.Painel.Get($"{Rota}/lancamentos?tipo=receber&ano=2032&mes=3")).Json.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == receber);
        Assert.Equal("transferencia", Forma(aReceber));
    }

    [FatoIntegracao]
    public async Task Avulso_sem_forma_ou_pendente_com_forma_fica_com_forma_nula()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();

        var semForma = (await loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, true, null))).Json.GetProperty("id").GetGuid();
        var vazia = (await loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, true, "  "))).Json.GetProperty("id").GetGuid();
        var pendente = (await loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, false, "pix"))).Json.GetProperty("id").GetGuid();

        Assert.Null((await api.LancamentoNoBancoPorIdAsync(semForma)).FormaPagamento);
        Assert.Null((await api.LancamentoNoBancoPorIdAsync(vazia)).FormaPagamento);
        var p = await api.LancamentoNoBancoPorIdAsync(pendente);
        Assert.Equal(("pendente", null), (p.Status, p.FormaPagamento));
    }

    [FatoIntegracao]
    public async Task Avulso_com_forma_desconhecida_devolve_400_mesmo_pendente_e_nao_cria_nada()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();

        Assert.Equal((400, Invalida), await Erro(loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, true, "cheque"))));
        Assert.Equal((400, Invalida), await Erro(loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, false, "cheque"))));
        Assert.Empty(await api.LancamentosDaLojaNoBancoAsync(loja.Id));
    }

    // ── Parcelado ────────────────────────────────────────────────────────────

    private static object Parcelado(Guid conta, bool jaPago, string? forma) => new
    {
        contaBancariaId = conta, tipo = "pagar", descricao = "Geladeira", valorParcela = 120m, totalParcelas = 3, primeiroVencimento = "2032-01-15", jaPago, formaPagamento = forma,
    };

    [FatoIntegracao]
    public async Task Parcelado_ja_pago_grava_a_forma_so_na_primeira_parcela()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();

        var r = await loja.Painel.Post($"{Rota}/lancamentos/parcelado", Parcelado(conta, true, "boleto"));

        Assert.Equal(200, r.Codigo);
        var grupo = await api.GrupoNoBancoAsync(r.Json.GetProperty("grupoParcelamentoId").GetGuid());
        Assert.Equal(["pago", "pendente", "pendente"], grupo.Select(p => p.Status));
        Assert.Equal(["boleto", null, null], grupo.Select(p => p.FormaPagamento));
        var linhas = (await loja.Painel.Get($"{Rota}/pagar-unificado?ano=2032&mes=1")).Json.EnumerateArray().ToList();
        Assert.Equal("boleto", Forma(Assert.Single(linhas, x => x.GetProperty("id").GetGuid() == grupo[0].Id)));
    }

    [FatoIntegracao]
    public async Task Parcelado_sem_forma_pendente_com_forma_ou_forma_invalida()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();

        var sem = await loja.Painel.Post($"{Rota}/lancamentos/parcelado", Parcelado(conta, true, null));
        var pendente = await loja.Painel.Post($"{Rota}/lancamentos/parcelado", Parcelado(conta, false, "pix"));

        Assert.All(await api.GrupoNoBancoAsync(sem.Json.GetProperty("grupoParcelamentoId").GetGuid()), p => Assert.Null(p.FormaPagamento));
        Assert.All(await api.GrupoNoBancoAsync(pendente.Json.GetProperty("grupoParcelamentoId").GetGuid()), p => Assert.Equal(("pendente", null), (p.Status, p.FormaPagamento)));
        var antes = (await api.LancamentosDaLojaNoBancoAsync(loja.Id)).Count;
        Assert.Equal((400, Invalida), await Erro(loja.Painel.Post($"{Rota}/lancamentos/parcelado", Parcelado(conta, true, "cheque"))));
        Assert.Equal((400, Invalida), await Erro(loja.Painel.Post($"{Rota}/lancamentos/parcelado", Parcelado(conta, false, "cheque"))));
        Assert.Equal(antes, (await api.LancamentosDaLojaNoBancoAsync(loja.Id)).Count);
    }

    // ── Fixo ─────────────────────────────────────────────────────────────────

    private static object Fixo(Guid conta, bool jaPago, string? forma) => new
    {
        contaBancariaId = conta, tipo = "pagar", descricao = "Aluguel", valor = 900m, diaVencimento = 5, jaPago, formaPagamento = forma,
    };

    [FatoIntegracao]
    public async Task Fixo_ja_pago_grava_a_forma_so_na_primeira_ocorrencia_e_a_listagem_devolve()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();

        var r = await loja.Painel.Post($"{Rota}/fixos", Fixo(conta, true, "debito"));

        Assert.Equal(200, r.Codigo);
        var geradas = await api.LancamentosDaLojaNoBancoAsync(loja.Id);
        Assert.Equal(("pago", "debito"), (geradas[0].Status, geradas[0].FormaPagamento));
        Assert.All(geradas.Skip(1), l => Assert.Equal(("pendente", null), (l.Status, l.FormaPagamento)));
        var mes = geradas[0].Vencimento;
        var linhas = (await loja.Painel.Get($"{Rota}/lancamentos?tipo=pagar&ano={mes.Year}&mes={mes.Month}")).Json.EnumerateArray().ToList();
        Assert.Equal("debito", Forma(Assert.Single(linhas, x => x.GetProperty("id").GetGuid() == geradas[0].Id)));
    }

    [FatoIntegracao]
    public async Task Fixo_sem_forma_pendente_com_forma_ou_forma_invalida()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();

        (await loja.Painel.Post($"{Rota}/fixos", Fixo(conta, true, null))).DeveSerSucesso();
        (await loja.Painel.Post($"{Rota}/fixos", Fixo(conta, false, "pix"))).DeveSerSucesso();

        Assert.All(await api.LancamentosDaLojaNoBancoAsync(loja.Id), l => Assert.Null(l.FormaPagamento));
        var fixos = (await api.FixosNoBancoAsync(loja.Id)).Count;
        Assert.Equal((400, Invalida), await Erro(loja.Painel.Post($"{Rota}/fixos", Fixo(conta, true, "cheque"))));
        Assert.Equal((400, Invalida), await Erro(loja.Painel.Post($"{Rota}/fixos", Fixo(conta, false, "cheque"))));
        Assert.Equal(fixos, (await api.FixosNoBancoAsync(loja.Id)).Count);
    }

    [FatoIntegracao]
    public async Task Credito_e_aceito_e_normalizado_no_avulso_no_parcelado_e_no_fixo()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();

        var avulso = (await loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, true, " Crédito "))).Json.GetProperty("id").GetGuid();
        var parcelado = await loja.Painel.Post($"{Rota}/lancamentos/parcelado", Parcelado(conta, true, "CRÉDITO"));
        var fixo = await loja.Painel.Post($"{Rota}/fixos", Fixo(conta, true, "credito"));

        Assert.Equal("credito", (await api.LancamentoNoBancoPorIdAsync(avulso)).FormaPagamento);
        Assert.Equal(200, parcelado.Codigo);
        Assert.Equal(200, fixo.Codigo);
        var todas = await api.LancamentosDaLojaNoBancoAsync(loja.Id);
        Assert.Equal(2, todas.Count(l => l.Status == "pago" && l.FormaPagamento == "credito" && l.Id != avulso));   // 1ª parcela e 1ª ocorrência do fixo
        Assert.Equal((400, Invalida), await Erro(loja.Painel.Post($"{Rota}/lancamentos/avulso", Avulso(conta, true, "cartão"))));   // fora da lista continua 400
    }
}
