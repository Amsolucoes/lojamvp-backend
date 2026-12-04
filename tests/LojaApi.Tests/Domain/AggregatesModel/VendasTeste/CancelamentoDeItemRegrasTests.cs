using LojaApi.Domain.Vendas;

namespace LojaApi.Tests.Domain.AggregatesModel.VendasTeste;

// Regras puras de cancelar o item de uma venda: quanto abater, de quais pagamentos e como desfazer (sem banco, sem HTTP).
public class CancelamentoDeItemRegrasTests
{
    private static PagamentoDaVenda P(string forma, decimal valor) => new(forma, valor);

    // ── Quanto o item abate da venda ────────────────────────────────────────

    [Fact]
    public void Sem_desconto_o_item_abate_o_subtotal_inteiro()
    {
        Assert.Equal((40m, 0m), CancelamentoDeItemRegras.AbatimentoDoItem(subtotal: 40m, totalDaVenda: 100m, descontoDaVenda: 0m));
    }

    [Fact]
    public void Com_desconto_o_item_leva_a_parte_proporcional_do_desconto()
    {
        // venda de 100 com 10 de desconto: o item de 40 tem 4 de desconto e abate 36
        Assert.Equal((36m, 4m), CancelamentoDeItemRegras.AbatimentoDoItem(40m, 100m, 10m));
        // arredonda em centavos
        Assert.Equal((33.33m, 0.34m), CancelamentoDeItemRegras.AbatimentoDoItem(33.67m, 100m, 1m));
    }

    [Fact]
    public void Item_de_brinde_com_subtotal_zero_nao_abate_nada()
    {
        Assert.Equal((0m, 0m), CancelamentoDeItemRegras.AbatimentoDoItem(0m, 100m, 10m));
    }

    [Fact]
    public void Venda_com_total_zero_nao_divide_por_zero()
    {
        Assert.Equal((0m, 0m), CancelamentoDeItemRegras.AbatimentoDoItem(0m, 0m, 0m));
    }

    // ── Pagamentos da venda ─────────────────────────────────────────────────

    [Fact]
    public void Le_as_formas_do_json_do_caixa()
    {
        var lista = CancelamentoDeItemRegras.LerPagamentos("[{\"forma\":\"pix\",\"valor\":40},{\"forma\":\"carteira\",\"valor\":60}]", "pix", 100m);

        Assert.Equal([P("pix", 40m), P("carteira", 60m)], lista);
    }

    [Fact]
    public void Sem_json_vale_a_forma_principal_com_o_valor_devido()
    {
        Assert.Equal([P("dinheiro", 80m)], CancelamentoDeItemRegras.LerPagamentos(null, "dinheiro", 80m));
        Assert.Equal([P("dinheiro", 80m)], CancelamentoDeItemRegras.LerPagamentos("isso não é json", "dinheiro", 80m));
        Assert.Empty(CancelamentoDeItemRegras.LerPagamentos("[]", "dinheiro", 80m));
    }

    [Fact]
    public void Forma_com_json_volta_no_mesmo_formato_do_caixa()
    {
        var json = CancelamentoDeItemRegras.PagamentosParaJson([P("pix", 40m), P("carteira", 60.5m)]);

        Assert.Equal("[{\"forma\":\"pix\",\"valor\":40},{\"forma\":\"carteira\",\"valor\":60.5}]", json);
        Assert.Equal("[]", CancelamentoDeItemRegras.PagamentosParaJson([]));
    }

    // ── De onde sai o abatimento ────────────────────────────────────────────

    [Fact]
    public void Um_pagamento_so_perde_o_valor_abatido()
    {
        var (novos, partes) = CancelamentoDeItemRegras.DistribuirAbatimento([P("pix", 100m)], 40m, carteiraAbativel: 0m, creditoUsado: 0m);

        Assert.Equal([P("pix", 60m)], novos);
        Assert.Equal([P("pix", 40m)], partes);
    }

    [Fact]
    public void Primeiro_abate_a_carteira_porque_esse_dinheiro_nem_entrou_no_caixa()
    {
        var (novos, partes) = CancelamentoDeItemRegras.DistribuirAbatimento([P("pix", 40m), P("carteira", 60m)], 50m, carteiraAbativel: 60m, creditoUsado: 0m);

        Assert.Equal([P("pix", 40m), P("carteira", 10m)], novos);
        Assert.Equal([P("carteira", 50m)], partes);
    }

    [Fact]
    public void Se_a_carteira_nao_aguenta_o_resto_sai_dos_pagamentos_do_ultimo_para_o_primeiro()
    {
        // carteira só pode ceder 20 (o cliente já pagou o resto do saldo); sobram 30, tirados do pix (último) e depois do dinheiro
        var (novos, partes) = CancelamentoDeItemRegras.DistribuirAbatimento([P("dinheiro", 20m), P("pix", 25m), P("carteira", 55m)], 50m, carteiraAbativel: 20m, creditoUsado: 0m);

        Assert.Equal([P("dinheiro", 15m), P("carteira", 35m)], novos);   // o pix zerou e saiu da lista
        Assert.Equal(50m, partes.Sum(p => p.Valor));
        Assert.Equal(20m, partes.Single(p => p.Forma == "carteira").Valor);
        Assert.Equal(25m, partes.Single(p => p.Forma == "pix").Valor);
        Assert.Equal(5m, partes.Single(p => p.Forma == "dinheiro").Valor);
    }

    [Fact]
    public void Pagamento_que_zera_sai_da_lista()
    {
        var (novos, _) = CancelamentoDeItemRegras.DistribuirAbatimento([P("dinheiro", 30m), P("pix", 70m)], 70m, 0m, 0m);

        Assert.Equal([P("dinheiro", 30m)], novos);
    }

    [Fact]
    public void Por_ultimo_devolve_o_credito_da_loja_usado()
    {
        var (novos, partes) = CancelamentoDeItemRegras.DistribuirAbatimento([P("pix", 30m)], 50m, carteiraAbativel: 0m, creditoUsado: 40m);

        Assert.Empty(novos);
        Assert.Equal([P("pix", 30m), P(CancelamentoDeItemRegras.FormaCreditoDaLoja, 20m)], partes);
    }

    [Fact]
    public void Abatimento_zero_nao_mexe_em_nada()
    {
        var (novos, partes) = CancelamentoDeItemRegras.DistribuirAbatimento([P("pix", 30m)], 0m, 0m, 0m);

        Assert.Equal([P("pix", 30m)], novos);
        Assert.Empty(partes);
    }

    // ── Desfazer ────────────────────────────────────────────────────────────

    [Fact]
    public void Desfazer_devolve_cada_parte_na_sua_forma_e_recria_a_forma_que_zerou()
    {
        var original = new List<PagamentoDaVenda> { P("dinheiro", 20m), P("pix", 25m), P("carteira", 55m) };
        var (novos, partes) = CancelamentoDeItemRegras.DistribuirAbatimento(original, 50m, 20m, 0m);

        var volta = CancelamentoDeItemRegras.DevolverPartes(novos, partes);

        Assert.Equal(original.OrderBy(p => p.Forma), volta.OrderBy(p => p.Forma));
    }

    [Fact]
    public void Partes_viram_json_e_voltam_iguais()
    {
        var partes = new List<PagamentoDaVenda> { P("carteira", 10.25m), P(CancelamentoDeItemRegras.FormaCreditoDaLoja, 5m) };

        Assert.Equal(partes, CancelamentoDeItemRegras.LerPartes(CancelamentoDeItemRegras.PartesParaJson(partes)));
        Assert.Empty(CancelamentoDeItemRegras.LerPartes(null));
        Assert.Empty(CancelamentoDeItemRegras.LerPartes("lixo"));
    }

    // ── Pode cancelar? ──────────────────────────────────────────────────────

    [Fact]
    public void So_cancela_item_de_produto_ainda_ativo_e_nunca_o_ultimo()
    {
        Assert.Null(CancelamentoDeItemRegras.MotivoQueNaoCancela(ehProduto: true, jaCancelado: false, itensAtivos: 2));
        Assert.Equal("Só dá para cancelar item de produto.", CancelamentoDeItemRegras.MotivoQueNaoCancela(false, false, 2));
        Assert.Equal("Este item já está cancelado.", CancelamentoDeItemRegras.MotivoQueNaoCancela(true, true, 2));
        Assert.Equal("Este é o único item da venda. Exclua a venda inteira.", CancelamentoDeItemRegras.MotivoQueNaoCancela(true, false, 1));
    }

    [Fact]
    public void Texto_do_motivo_de_nao_restaurar_conforme_o_que_falta()
    {
        Assert.Null(CancelamentoDeItemRegras.MotivoQueNaoRestaura(produtoExiste: true, motivoGuardado: null));
        Assert.Equal("O produto \"Bolsa\" não existe mais. Recrie o produto para restaurar.", CancelamentoDeItemRegras.MotivoQueNaoRestaura(false, null, "Bolsa"));
        Assert.Equal("Esta venda tinha agendamento.", CancelamentoDeItemRegras.MotivoQueNaoRestaura(true, "Esta venda tinha agendamento."));
    }

    // ── Produto recriado ────────────────────────────────────────────────────

    [Theory]
    [InlineData("Camisa (M / Azul)", "Camisa")]
    [InlineData("Camisa", "Camisa")]
    [InlineData("Camisa (promo) (G)", "Camisa (promo)")]
    public void Nome_base_tira_a_variacao_do_fim(string item, string esperado) =>
        Assert.Equal(esperado, CancelamentoDeItemRegras.NomeBase(item));

    [Theory]
    [InlineData("Camisa", "123", "Camisa Antiga", "123", true)]          // mesmo código, nome diferente
    [InlineData("Camisa", null, "camisa", null, true)]                   // mesmo nome (sem diferenciar maiúscula)
    [InlineData("Camisa", null, "Camisa (M / Azul)", null, true)]        // item com variação
    [InlineData("Camisa", "999", "Camisa Polo", "123", false)]           // código diferente e nome diferente
    [InlineData("Camisa", "999", "Camisa (M)", "123", true)]             // código diferente mas o nome bate
    [InlineData("Camis", null, "Camisa", null, false)]                   // nome só parecido não vale
    public void Produto_recriado_corresponde_pelo_codigo_ou_pelo_nome(string nomeProduto, string? codigoProduto, string nomeItem, string? codigoItem, bool esperado) =>
        Assert.Equal(esperado, CancelamentoDeItemRegras.ProdutoCorrespondeAoItem(nomeProduto, codigoProduto, nomeItem, codigoItem));
}
