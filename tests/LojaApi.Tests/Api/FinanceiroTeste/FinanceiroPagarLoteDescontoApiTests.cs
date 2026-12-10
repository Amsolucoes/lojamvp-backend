using Microsoft.EntityFrameworkCore;
using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Pagar em lote com desconto e com juros, multa e taxa separados: cada um vira um lançamento próprio, já pago, na sua categoria.
[Collection(ColecaoApi.Nome)]
public class FinanceiroPagarLoteDescontoApiTests(ApiFixture api)
{
    private static async Task<(int, string)> Erro(Task<Resposta> r) { var x = await r; return (x.Codigo, x.Erro); }

    private static DateTime Utc(int ano, int mes, int dia, int hora = 12) => new(ano, mes, dia, hora, 0, 0, DateTimeKind.Utc);

    [FatoIntegracao]
    public async Task Na_conta_desconto_vira_entrada_paga_e_juros_multa_e_taxa_viram_saidas_separadas_cada_uma_na_sua_categoria()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var id = await loja.AvulsoPelaApiAsync(conta, "pagar", "Energia", 100m);

        var r = await loja.Painel.Post($"{Rota}/lancamentos/pagar-lote", new { ids = new[] { id }, forma = "conta", contaBancariaId = conta, data = "2032-05-20", desconto = 10m, juros = 3m, multa = 2m, taxa = 15m });

        Assert.Equal(200, r.Codigo);
        Assert.Equal(100m, r.Json.GetProperty("total").GetDecimal());
        Assert.Equal(10m, r.Json.GetProperty("desconto").GetDecimal());
        Assert.Equal(20m, r.Json.GetProperty("acrescimos").GetDecimal());
        Assert.Equal(110m, r.Json.GetProperty("valorFinal").GetDecimal());

        var categorias = await api.CategoriasFinanceirasNoBancoAsync(loja.Id);
        var lancs = await api.LancamentosDaLojaNoBancoAsync(loja.Id);
        Assert.Equal(5, lancs.Count);
        Assert.Equal(("pago", 100m), (lancs.Single(l => l.Id == id).Status, lancs.Single(l => l.Id == id).Valor));

        void Confere(string descricao, string tipo, decimal valor, string categoria, string tipoCategoria)
        {
            var l = Assert.Single(lancs, x => x.Descricao == descricao);
            var c = Assert.Single(categorias, x => x.Nome == categoria);
            Assert.Equal((tipo, valor, "pago", conta, Utc(2032, 5, 20), tipoCategoria), (l.Tipo, l.Valor, l.Status, l.ContaBancariaId, l.PagoEm, c.Tipo));
            Assert.Equal(c.Id, l.CategoriaId);
        }
        Confere("Desconto - Energia", "receber", 10m, "Descontos obtidos", "receber");
        Confere("Juros - Energia", "pagar", 3m, "Juros", "pagar");
        Confere("Multa - Energia", "pagar", 2m, "Multas", "pagar");
        Confere("Taxa - Energia", "pagar", 15m, "Taxas", "pagar");
    }

    [FatoIntegracao]
    public async Task So_gera_lancamento_para_o_campo_maior_que_zero_e_arredonda_em_duas_casas()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var id = await loja.AvulsoPelaApiAsync(conta, "pagar", "Aluguel", 100m);

        (await loja.Painel.Post($"{Rota}/lancamentos/pagar-lote", new { ids = new[] { id }, forma = "conta", contaBancariaId = conta, juros = 3.006m, multa = 0m, taxa = 0.004m })).DeveSerSucesso();

        var extra = Assert.Single(await api.LancamentosDaLojaNoBancoAsync(loja.Id), l => l.Id != id);
        Assert.Equal(("Juros - Aluguel", 3.01m), (extra.Descricao, extra.Valor));
        Assert.Equal(["Juros"], (await api.CategoriasFinanceirasNoBancoAsync(loja.Id)).Select(c => c.Nome));
    }

    [FatoIntegracao]
    public async Task Varias_contas_com_desconto_geram_um_unico_desconto_com_a_quantidade_na_descricao()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var a = await loja.AvulsoPelaApiAsync(conta, "pagar", "A", 40m);
        var b = await loja.AvulsoPelaApiAsync(conta, "pagar", "B", 60m);

        (await loja.Painel.Post($"{Rota}/lancamentos/pagar-lote", new { ids = new[] { a, b }, forma = "conta", contaBancariaId = conta, desconto = 100m })).DeveSerSucesso();

        var desconto = Assert.Single(await api.LancamentosDaLojaNoBancoAsync(loja.Id), l => l.Id != a && l.Id != b);
        Assert.Equal(("Desconto - 2 contas", 100m, "receber"), (desconto.Descricao, desconto.Valor, desconto.Tipo));
    }

    [FatoIntegracao]
    public async Task Acrescimo_antigo_e_juros_novo_dividem_uma_unica_categoria_Juros_e_geram_dois_lancamentos()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var id = await loja.AvulsoPelaApiAsync(conta, "pagar", "Energia", 100m);

        (await loja.Painel.Post($"{Rota}/lancamentos/pagar-lote", new { ids = new[] { id }, forma = "conta", contaBancariaId = conta, acrescimo = 7.5m, juros = 3m })).DeveSerSucesso();

        var juros = Assert.Single(await api.CategoriasFinanceirasNoBancoAsync(loja.Id), c => c.Nome == "Juros");
        var extras = (await api.LancamentosDaLojaNoBancoAsync(loja.Id)).Where(l => l.Id != id).OrderBy(l => l.Descricao).ToList();
        Assert.Equal([("Juros - Energia", 3m, juros.Id), ("Juros/multa - Energia", 7.5m, juros.Id)], extras.Select(l => (l.Descricao, l.Valor, l.CategoriaId)));
    }

    [FatoIntegracao]
    public async Task Reaproveita_categoria_existente_e_reativa_a_inativa()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var multas = (await loja.Painel.Post($"{Rota}/categorias", new { nome = "multas", tipo = "pagar" })).Json.GetProperty("id").GetGuid();
        await api.NoBancoAsync(db => db.CategoriasFinanceiras.Where(c => c.Id == multas).ExecuteUpdateAsync(s => s.SetProperty(c => c.Ativa, false)));
        var id = await loja.AvulsoPelaApiAsync(conta, "pagar", "Energia", 100m);

        (await loja.Painel.Post($"{Rota}/lancamentos/pagar-lote", new { ids = new[] { id }, forma = "conta", contaBancariaId = conta, multa = 2m })).DeveSerSucesso();

        var cat = Assert.Single(await api.CategoriasFinanceirasNoBancoAsync(loja.Id), c => c.Nome.Equals("multas", StringComparison.OrdinalIgnoreCase));
        Assert.True(cat.Ativa);
        Assert.Equal(multas, Assert.Single(await api.LancamentosDaLojaNoBancoAsync(loja.Id), l => l.Id != id).CategoriaId);
    }

    [FatoIntegracao]
    public async Task Valida_valores_negativos_e_desconto_maior_que_as_contas_sem_gravar_nada()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var id = await loja.AvulsoPelaApiAsync(conta, "pagar", "Energia", 100m);
        Task<Resposta> Pagar(object extra) => loja.Painel.Post($"{Rota}/lancamentos/pagar-lote", Mesclar(new { ids = new[] { id }, forma = "conta", contaBancariaId = conta }, extra));

        Assert.Equal((400, "O juros não pode ser negativo."), await Erro(Pagar(new { juros = -1m })));
        Assert.Equal((400, "A multa não pode ser negativa."), await Erro(Pagar(new { multa = -1m })));
        Assert.Equal((400, "A taxa não pode ser negativa."), await Erro(Pagar(new { taxa = -1m })));
        Assert.Equal((400, "O desconto não pode ser negativo."), await Erro(Pagar(new { desconto = -1m })));
        Assert.Equal((400, "O desconto não pode ser maior que o valor das contas (100.00)."), await Erro(Pagar(new { desconto = 100.01m })));

        Assert.Equal("pendente", (await api.LancamentoNoBancoPorIdAsync(id)).Status);
        Assert.Single(await api.LancamentosDaLojaNoBancoAsync(loja.Id));
    }

    private static Dictionary<string, object?> Mesclar(object a, object b)
    {
        var d = new Dictionary<string, object?>();
        foreach (var o in new[] { a, b })
            foreach (var p in o.GetType().GetProperties()) d[p.Name] = p.GetValue(o);
        return d;
    }

    [FatoIntegracao]
    public async Task No_cartao_desconto_e_recusado_e_juros_multa_e_taxa_viram_compras_a_vista_separadas()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync();
        var cartao = await api.CartaoNoBancoAsync(loja.Id, conta);
        var id = await loja.AvulsoPelaApiAsync(conta, "pagar", "Compra grande", 90m);

        Assert.Equal((400, "O desconto só vale para pagar pela conta. No cartão, ajuste o valor da conta antes de pagar."),
            await Erro(loja.Painel.Post($"{Rota}/lancamentos/pagar-lote", new { ids = new[] { id }, forma = "cartao", cartaoId = cartao, desconto = 5m })));
        Assert.Equal("pendente", (await api.LancamentoNoBancoPorIdAsync(id)).Status);

        (await loja.Painel.Post($"{Rota}/lancamentos/pagar-lote", new { ids = new[] { id }, forma = "cartao", cartaoId = cartao, parcelas = 3, data = "2032-05-20", juros = 3m, multa = 2m, taxa = 15m })).DeveSerSucesso();

        var compras = await api.LancamentosDeCartaoNoBancoAsync(loja.Id);
        Assert.Equal(6, compras.Count);
        Assert.Equal([("Juros - Compra grande", 3m), ("Multa - Compra grande", 2m), ("Taxa - Compra grande", 15m)],
            compras.Where(c => c.Modo == "avulsa").OrderBy(c => c.Descricao).Select(c => (c.Descricao, c.Valor)));
        var categorias = await api.CategoriasFinanceirasNoBancoAsync(loja.Id);
        Assert.Equal(["Juros", "Multas", "Taxas"], categorias.Select(c => c.Nome));
    }

    [FatoIntegracao]
    public async Task Dividido_em_duas_contas_desconto_juros_multa_e_taxa_caem_na_primeira_conta()
    {
        var loja = await api.NovaLojaAsync();
        var origem = await loja.ContaPelaApiAsync("Origem");
        var c1 = await loja.ContaPelaApiAsync("Conta 1");
        var c2 = await loja.ContaPelaApiAsync("Conta 2");
        var id = await loja.AvulsoPelaApiAsync(origem, "pagar", "Fornecedor", 100m);

        var r = await loja.Painel.Post($"{Rota}/lancamentos/pagar-lote", new
        {
            ids = new[] { id }, forma = "conta", data = "2032-05-20", desconto = 10m, juros = 3m, multa = 2m, taxa = 15m,
            divisoes = new object[] { new { contaBancariaId = c1, valor = 60m }, new { contaBancariaId = c2, valor = 40m } },
        });

        Assert.Equal(200, r.Codigo);
        var lancs = await api.LancamentosDaLojaNoBancoAsync(loja.Id);
        Assert.Equal(6, lancs.Count);
        foreach (var d in new[] { "Desconto - Fornecedor", "Juros - Fornecedor", "Multa - Fornecedor", "Taxa - Fornecedor" })
            Assert.Equal(c1, Assert.Single(lancs, l => l.Descricao == d).ContaBancariaId);
        Assert.Equal("receber", lancs.Single(l => l.Descricao == "Desconto - Fornecedor").Tipo);
        Assert.Equal(40m, lancs.Single(l => l.ContaBancariaId == c2).Valor);
    }

    [FatoIntegracao]
    public async Task Saldo_da_conta_reflete_o_valor_final_contas_menos_desconto_mais_taxa()
    {
        var loja = await api.NovaLojaAsync();
        var conta = await loja.ContaPelaApiAsync("Banco", saldoInicial: 1000m);
        var id = await loja.AvulsoPelaApiAsync(conta, "pagar", "Boleto", 100m);

        (await loja.Painel.Post($"{Rota}/lancamentos/pagar-lote", new { ids = new[] { id }, forma = "conta", contaBancariaId = conta, desconto = 20m, taxa = 5m })).DeveSerSucesso();

        var contas = await loja.Painel.Get($"{Rota}/contas");
        var saldo = contas.Json.EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == conta).GetProperty("saldoAtual").GetDecimal();
        Assert.Equal(1000m - 100m + 20m - 5m, saldo);
    }
}
