using LojaApi.Domain.Produtos;

namespace LojaApi.Tests.Domain.AggregatesModel.ProdutosTeste;

// Regras puras do kit promocional (sem banco, sem HTTP): composição, estoque virtual, consumo na venda e textos.
public class KitsRegrasTests
{
    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid B = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid C = Guid.Parse("00000000-0000-0000-0000-00000000000c");
    private static readonly Guid KitId = Guid.Parse("00000000-0000-0000-0000-0000000000ff");

    private static ComponenteDoKit Comp(Guid produto, decimal quantidade = 1m) => new(produto, quantidade);

    // ── Tipo de venda ──

    [Theory]
    [InlineData("kit", true)]
    [InlineData("KIT", true)]
    [InlineData("unidade", false)]
    [InlineData("par", false)]
    [InlineData("fracionado", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Kit_e_reconhecido_pelo_tipo_de_venda(string? tipo, bool esperado) => Assert.Equal(esperado, KitsRegras.EhKit(tipo));

    // ── Composição ──

    [Fact]
    public void Composicao_valida_tem_dois_ou_mais_itens_com_quantidade_inteira_positiva()
    {
        Assert.Null(KitsRegras.ValidarComposicao(KitId, [Comp(A), Comp(B)]));
        Assert.Null(KitsRegras.ValidarComposicao(null, [Comp(A, 2), Comp(B, 3), Comp(C)]));
        Assert.Null(KitsRegras.ValidarComposicao(KitId, [Comp(A, 2), Comp(A, 1)]));      // o mesmo produto pode repetir em duas linhas
    }

    [Fact]
    public void Composicao_exige_pelo_menos_duas_linhas()
    {
        const string erro = "O kit precisa ter pelo menos 2 itens.";
        Assert.Equal(erro, KitsRegras.ValidarComposicao(KitId, []));
        Assert.Equal(erro, KitsRegras.ValidarComposicao(KitId, [Comp(A, 5)]));            // 5 unidades de um produto só continua sendo 1 linha
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1.5)]
    [InlineData(0.5)]
    public void Composicao_recusa_quantidade_zero_negativa_ou_fracionada(double quantidade) =>
        Assert.Equal("A quantidade de cada item do kit deve ser um número inteiro maior que zero.",
            KitsRegras.ValidarComposicao(KitId, [Comp(A), Comp(B, (decimal)quantidade)]));

    [Fact]
    public void Composicao_recusa_o_proprio_kit_como_componente() =>
        Assert.Equal("O kit não pode conter ele mesmo.", KitsRegras.ValidarComposicao(KitId, [Comp(A), Comp(KitId)]));

    [Fact]
    public void Kit_novo_ainda_sem_id_nao_se_confunde_com_componente() =>
        Assert.Null(KitsRegras.ValidarComposicao(null, [Comp(A), Comp(Guid.Empty)]));

    [Fact]
    public void Componente_nao_pode_ser_outro_kit()
    {
        Assert.Null(KitsRegras.ValidarComponente("Brinco", "unidade", temVariacoesAtivas: false, ativo: true));
        Assert.Equal("'Combo' é um kit e não pode ser item de outro kit.", KitsRegras.ValidarComponente("Combo", "kit", false, true));
    }

    [Fact]
    public void Componente_nao_pode_ter_variacoes_nem_estar_inativo()
    {
        Assert.Equal("'Camiseta' tem variações (tamanho/cor) e não pode ser item de um kit.", KitsRegras.ValidarComponente("Camiseta", "unidade", true, true));
        Assert.Equal("'Brinco' está inativo e não pode ser item de um kit.", KitsRegras.ValidarComponente("Brinco", "unidade", false, false));
    }

    // ── Consumo do estoque na venda ──

    [Fact]
    public void Consumo_multiplica_a_quantidade_do_componente_pelos_kits_vendidos()
    {
        var consumo = KitsRegras.ConsumoDaVenda([Comp(A, 2), Comp(B)], 3m);

        Assert.Equal([(A, 6m), (B, 3m)], consumo.Select(c => (c.ProdutoId, c.Quantidade)));
    }

    [Fact]
    public void Consumo_soma_as_linhas_do_mesmo_produto_mantendo_a_ordem()
    {
        var consumo = KitsRegras.ConsumoDaVenda([Comp(A, 2), Comp(B), Comp(A)], 2m);

        Assert.Equal([(A, 6m), (B, 2m)], consumo.Select(c => (c.ProdutoId, c.Quantidade)));
    }

    [Theory]
    [InlineData(1, null)]
    [InlineData(5, null)]
    [InlineData(0, "A quantidade de kits deve ser um número inteiro maior que zero.")]
    [InlineData(-2, "A quantidade de kits deve ser um número inteiro maior que zero.")]
    [InlineData(1.5, "A quantidade de kits deve ser um número inteiro maior que zero.")]
    public void Quantidade_de_kits_vendidos_e_inteira_e_positiva(double quantidade, string? erro) =>
        Assert.Equal(erro, KitsRegras.ValidarQuantidadeVendida((decimal)quantidade));

    // ── Estoque virtual ──

    [Fact]
    public void Estoque_do_kit_e_o_menor_numero_de_kits_que_da_para_montar()
    {
        var estoques = new Dictionary<Guid, decimal> { [A] = 10m, [B] = 7m, [C] = 100m };

        // A: 10/2=5, B: 7/3=2 (arredonda para baixo), C: 100/1=100 → 2
        Assert.Equal(2m, KitsRegras.EstoqueDoKit([Comp(A, 2), Comp(B, 3), Comp(C)], id => estoques[id]));
    }

    [Fact]
    public void Estoque_do_kit_soma_as_linhas_repetidas_do_mesmo_produto()
    {
        var estoques = new Dictionary<Guid, decimal> { [A] = 10m, [B] = 100m };

        // A aparece 2 + 3 = 5 por kit → 10/5 = 2
        Assert.Equal(2m, KitsRegras.EstoqueDoKit([Comp(A, 2), Comp(B), Comp(A, 3)], id => estoques[id]));
    }

    [Fact]
    public void Estoque_do_kit_e_zero_quando_falta_qualquer_componente_ou_ele_esta_negativo()
    {
        var estoques = new Dictionary<Guid, decimal> { [A] = 10m, [B] = 0m, [C] = -4m };

        Assert.Equal(0m, KitsRegras.EstoqueDoKit([Comp(A), Comp(B)], id => estoques[id]));
        Assert.Equal(0m, KitsRegras.EstoqueDoKit([Comp(A), Comp(C)], id => estoques[id]));
        Assert.Equal(0m, KitsRegras.EstoqueDoKit([], _ => 5m));                              // kit sem componentes não tem o que vender
    }

    [Fact]
    public void Estoque_do_kit_com_estoque_exato_monta_um()
    {
        var estoques = new Dictionary<Guid, decimal> { [A] = 3m, [B] = 1m };

        Assert.Equal(1m, KitsRegras.EstoqueDoKit([Comp(A, 3), Comp(B)], id => estoques[id]));
        Assert.Equal(0m, KitsRegras.EstoqueDoKit([Comp(A, 4), Comp(B)], id => estoques[id]));
    }

    // ── Soma dos preços dos componentes (para comparar com o preço do kit) ──

    [Fact]
    public void Soma_dos_precos_multiplica_pela_quantidade_de_cada_componente()
    {
        var precos = new Dictionary<Guid, decimal> { [A] = 10.50m, [B] = 4m };

        Assert.Equal(25m, KitsRegras.SomaDosPrecos([Comp(A, 2), Comp(B)], id => precos[id]));
        Assert.Equal(0m, KitsRegras.SomaDosPrecos([], id => precos[id]));
    }

    // ── Textos ──

    [Fact]
    public void Mensagem_de_falta_de_estoque_diz_qual_componente_e_quanto_falta()
    {
        Assert.Equal("Estoque insuficiente para o kit 'Combo Verão': o item 'Brinco' tem 1 em estoque e a venda precisa de 2.",
            KitsRegras.MensagemSemEstoque("Combo Verão", "Brinco", 1m, 2m));
        Assert.Equal("Estoque insuficiente para o kit 'Combo': o item 'Anel' tem 0 em estoque e a venda precisa de 4.",
            KitsRegras.MensagemSemEstoque("Combo", "Anel", 0m, 4m));
    }

    [Fact]
    public void Textos_do_movimento_citam_venda_kit_e_componente()
    {
        var venda = Guid.Parse("abcdef12-0000-0000-0000-000000000000");

        Assert.Equal("Venda #abcdef12 - Kit Combo (item Brinco)", KitsRegras.ObservacaoDaVenda(venda, "Combo", "Brinco"));
        Assert.Equal("Estorno da venda #abcdef12 (excluída) - Kit Combo (item Brinco)", KitsRegras.ObservacaoDoEstorno(venda, "Combo", "Brinco"));
    }

    [Fact]
    public void Custo_do_kit_soma_o_custo_dos_itens_vezes_a_quantidade()
    {
        var custos = new Dictionary<Guid, decimal> { [A] = 4m, [B] = 10.25m };

        Assert.Equal(18.25m, KitsRegras.CustoDoKit([Comp(A, 2), Comp(B)], id => custos[id]));
        Assert.Equal(0m, KitsRegras.CustoDoKit([], id => custos[id]));
    }

    [Fact]
    public void Aviso_de_item_em_kit_lista_os_nomes_dos_kits()
    {
        Assert.Equal("'Brinco' faz parte de kit ativo: Combo A.", KitsRegras.MensagemItemDeKit("Brinco", ["Combo A"], soAtivos: true));
        Assert.Equal("'Brinco' faz parte de kits ativos: Combo A, Combo B.", KitsRegras.MensagemItemDeKit("Brinco", ["Combo A", "Combo B"], soAtivos: true));
        Assert.Equal("'Brinco' faz parte de kit: Combo A.", KitsRegras.MensagemItemDeKit("Brinco", ["Combo A"], soAtivos: false));
        Assert.Equal("'Brinco' faz parte de kits: Combo A, Combo B.", KitsRegras.MensagemItemDeKit("Brinco", ["Combo A", "Combo B"], soAtivos: false));
    }
}
