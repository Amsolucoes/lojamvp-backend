using System.Text.Json;
using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Editar uma conta já paga: a forma de pagamento pode ser vista, trocada e limpa. Vale só para a linha editada e só se ela está paga.
[Collection(ColecaoApi.Nome)]
public class FinanceiroEditarFormaPagamentoApiTests(ApiFixture api)
{
    private const string Invalida = "Forma de pagamento inválida. Use pix, boleto, débito, crédito, dinheiro, transferência ou outro.";

    private static string? Forma(JsonElement linha) =>
        linha.GetProperty("formaPagamento").ValueKind == JsonValueKind.Null ? null : linha.GetProperty("formaPagamento").GetString();

    // Corpo do PUT; "formaPagamento" só vai quando informado (null = o campo nem é enviado)
    private static object Corpo(Guid conta, string descricao = "Luz editada", decimal valor = 90m, string vencimento = "2032-03-10", string? forma = null, bool enviarForma = true)
    {
        var corpo = new Dictionary<string, object?> { ["descricao"] = descricao, ["categoriaId"] = null, ["contaBancariaId"] = conta, ["valor"] = valor, ["vencimento"] = vencimento, ["observacao"] = null };
        if (enviarForma) corpo["formaPagamento"] = forma;
        return corpo;
    }

    private static object SemCampo(Guid conta) => Corpo(conta, enviarForma: false);

    private async Task<Guid> PagoComFormaAsync(LojaTeste loja, Guid conta, string forma = "pix")
    {
        var r = await loja.Painel.Post($"{Rota}/lancamentos/avulso", new { contaBancariaId = conta, tipo = "pagar", descricao = "Luz", valor = 80m, vencimento = "2032-03-10", jaPago = true, formaPagamento = forma });
        r.DeveSerSucesso();
        return r.Json.GetProperty("id").GetGuid();
    }

    private async Task<string?> FormaNoBancoAsync(Guid id) => (await api.LancamentoNoBancoPorIdAsync(id)).FormaPagamento;

    [FatoIntegracao]
    public async Task Editar_conta_paga_troca_a_forma_e_a_listagem_devolve_a_nova()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var id = await PagoComFormaAsync(loja, conta, "pix");

        (await loja.Painel.Put($"{Rota}/lancamentos/{id}?modo=unica", Corpo(conta, forma: " BOLETO "))).DeveSerSucesso();

        Assert.Equal("boleto", await FormaNoBancoAsync(id));
        var linha = (await loja.Painel.Get($"{Rota}/pagar-unificado?ano=2032&mes=3")).Json.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id);
        Assert.Equal("boleto", Forma(linha));
        var lista = (await loja.Painel.Get($"{Rota}/lancamentos?tipo=pagar&ano=2032&mes=3")).Json.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id);
        Assert.Equal("boleto", Forma(lista));
        Assert.Equal(90m, (await api.LancamentoNoBancoPorIdAsync(id)).Valor);   // o resto da edição continua valendo
    }

    [FatoIntegracao]
    public async Task Conta_paga_sem_forma_recebe_a_forma_pela_edicao()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var id = await loja.AvulsoPelaApiAsync(conta, jaPago: true);
        Assert.Null(await FormaNoBancoAsync(id));

        (await loja.Painel.Put($"{Rota}/lancamentos/{id}?modo=unica", Corpo(conta, forma: "pix"))).DeveSerSucesso();

        Assert.Equal("pix", await FormaNoBancoAsync(id));
    }

    [FatoIntegracao]
    public async Task Editar_sem_o_campo_mantem_a_forma_e_com_vazio_limpa()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var id = await PagoComFormaAsync(loja, conta, "pix");

        (await loja.Painel.Put($"{Rota}/lancamentos/{id}?modo=unica", SemCampo(conta))).DeveSerSucesso();
        Assert.Equal("pix", await FormaNoBancoAsync(id));

        (await loja.Painel.Put($"{Rota}/lancamentos/{id}?modo=unica", Corpo(conta, forma: null))).DeveSerSucesso();   // enviado como null: também é "ausente"
        Assert.Equal("pix", await FormaNoBancoAsync(id));

        (await loja.Painel.Put($"{Rota}/lancamentos/{id}?modo=unica", Corpo(conta, forma: ""))).DeveSerSucesso();
        Assert.Null(await FormaNoBancoAsync(id));
    }

    [FatoIntegracao]
    public async Task Forma_invalida_devolve_400_e_nao_altera_nada()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var id = await PagoComFormaAsync(loja, conta, "pix");

        var r = await loja.Painel.Put($"{Rota}/lancamentos/{id}?modo=unica", Corpo(conta, descricao: "Não deve gravar", forma: "cheque"));

        Assert.Equal((400, Invalida), (r.Codigo, r.Erro));
        var l = await api.LancamentoNoBancoPorIdAsync(id);
        Assert.Equal(("pix", "Luz"), (l.FormaPagamento, l.Descricao));
    }

    [FatoIntegracao]
    public async Task Conta_pendente_ignora_a_forma_enviada()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var id = await loja.AvulsoPelaApiAsync(conta, jaPago: false);

        (await loja.Painel.Put($"{Rota}/lancamentos/{id}?modo=unica", Corpo(conta, forma: "pix"))).DeveSerSucesso();

        var l = await api.LancamentoNoBancoPorIdAsync(id);
        Assert.Equal(("pendente", null, "Luz editada"), (l.Status, l.FormaPagamento, l.Descricao));
    }

    [FatoIntegracao]
    public async Task Modo_futuras_numa_parcelada_muda_a_forma_so_da_parcela_do_id()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var grupo = await loja.ParceladoPelaApiAsync(conta, parcelas: 4);
        var parcelas = await api.GrupoNoBancoAsync(grupo);
        var ids12 = new[] { parcelas[0].Id, parcelas[1].Id };
        (await loja.Painel.Post($"{Rota}/lancamentos/pagar-lote", new { ids = ids12, forma = "conta", contaBancariaId = conta, formaPagamento = "pix" })).DeveSerSucesso();

        (await loja.Painel.Put($"{Rota}/lancamentos/{parcelas[1].Id}?modo=futuras", Corpo(conta, descricao: "Financiamento novo", valor: 70m, vencimento: "2032-02-15", forma: "boleto"))).DeveSerSucesso();

        var depois = await api.GrupoNoBancoAsync(grupo);
        Assert.Equal(["pix", "boleto", null, null], depois.Select(p => p.FormaPagamento));   // só a parcela do id mudou a forma
        Assert.Equal(["pago", "pago", "pendente", "pendente"], depois.Select(p => p.Status));
        Assert.Equal(70m, depois[2].Valor);   // as pendentes seguintes recebem o resto da edição, sem forma
    }

    [FatoIntegracao]
    public async Task Modo_todas_numa_parcelada_tambem_so_mexe_na_forma_da_linha_do_id()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var grupo = await loja.ParceladoPelaApiAsync(conta, parcelas: 3);
        var parcelas = await api.GrupoNoBancoAsync(grupo);
        (await loja.Painel.Post($"{Rota}/lancamentos/pagar-lote", new { ids = new[] { parcelas[0].Id, parcelas[1].Id }, forma = "conta", contaBancariaId = conta, formaPagamento = "pix" })).DeveSerSucesso();

        (await loja.Painel.Put($"{Rota}/lancamentos/{parcelas[0].Id}?modo=todas", Corpo(conta, descricao: "Financiamento", valor: 50m, vencimento: "2032-01-15", forma: "dinheiro"))).DeveSerSucesso();

        Assert.Equal(["dinheiro", "pix", null], (await api.GrupoNoBancoAsync(grupo)).Select(p => p.FormaPagamento));
    }

    [FatoIntegracao]
    public async Task Editar_um_fixo_em_modo_todas_nao_zera_a_forma_das_ocorrencias_pagas()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var r = await loja.Painel.Post($"{Rota}/fixos", new { contaBancariaId = conta, tipo = "pagar", descricao = "Internet", valor = 100m, diaVencimento = 10, jaPago = true, formaPagamento = "pix" });
        r.DeveSerSucesso();
        var fixoId = (await api.FixosNoBancoAsync(loja.Id)).Single().Id;
        var paga = (await api.LancamentosDaLojaNoBancoAsync(loja.Id)).First(l => l.LancamentoFixoId == fixoId && l.Status == "pago");
        Assert.Equal("pix", paga.FormaPagamento);

        (await loja.Painel.Put($"{Rota}/lancamentos/{paga.Id}?modo=todas", SemCampo(conta))).DeveSerSucesso();   // sem o campo: a forma fica

        Assert.Equal("pix", await FormaNoBancoAsync(paga.Id));
    }

    [FatoIntegracao]
    public async Task Lancamento_de_outra_loja_continua_404_e_nao_muda()
    {
        var loja = await api.NovaLojaAsync();
        var outra = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var contaDaOutra = await outra.ContaPelaApiAsync();
        var id = await PagoComFormaAsync(loja, conta, "pix");

        Assert.Equal(404, (await outra.Painel.Put($"{Rota}/lancamentos/{id}?modo=unica", Corpo(contaDaOutra, forma: "boleto"))).Codigo);

        Assert.Equal("pix", await FormaNoBancoAsync(id));
    }

    [FatoIntegracao]
    public async Task Credito_e_aceito_na_edicao_e_no_pagar_em_lote_e_texto_livre_continua_400()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var paga = await PagoComFormaAsync(loja, conta, "pix");
        var pendente = await loja.AvulsoPelaApiAsync(conta, jaPago: false);

        (await loja.Painel.Put($"{Rota}/lancamentos/{paga}?modo=unica", Corpo(conta, forma: " Crédito "))).DeveSerSucesso();
        (await loja.Painel.Post($"{Rota}/lancamentos/pagar-lote", new { ids = new[] { pendente }, forma = "conta", contaBancariaId = conta, formaPagamento = "CRÉDITO" })).DeveSerSucesso();

        Assert.Equal("credito", await FormaNoBancoAsync(paga));
        Assert.Equal("credito", await FormaNoBancoAsync(pendente));
        var invalida = await loja.Painel.Put($"{Rota}/lancamentos/{paga}?modo=unica", Corpo(conta, forma: "cartão de crédito"));
        Assert.Equal((400, Invalida), (invalida.Codigo, invalida.Erro));
        var outro = await loja.AvulsoPelaApiAsync(conta, jaPago: false);
        var lote = await loja.Painel.Post($"{Rota}/lancamentos/pagar-lote", new { ids = new[] { outro }, forma = "conta", contaBancariaId = conta, formaPagamento = "cheque" });
        Assert.Equal((400, Invalida), (lote.Codigo, lote.Erro));
    }
}
