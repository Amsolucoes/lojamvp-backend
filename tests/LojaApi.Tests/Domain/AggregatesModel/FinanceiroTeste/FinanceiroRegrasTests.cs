using LojaApi.Domain.Financeiro;

namespace LojaApi.Tests.Domain.AggregatesModel.FinanceiroTeste;

// Regras puras do Financeiro: nome de categoria, categorias padrão, ajuste de saldo e texto das transferências (sem banco, sem HTTP).
public class FinanceiroRegrasTests
{
    [Theory]
    [InlineData("  Água ", "agua")]
    [InlineData("SALÁRIO/Folha", "salario/folha")]
    [InlineData(null, "")]
    public void Nome_da_categoria_ignora_maiuscula_acento_e_espacos(string? nome, string esperado) =>
        Assert.Equal(esperado, FinanceiroRegras.NormalizarNomeCategoria(nome));

    [Theory]
    [InlineData("Água", "pagar", "agua", "pagar", true)]
    [InlineData("Água", "pagar", "agua", "receber", false)]
    [InlineData("Água", "ambos", "agua", "receber", true)]
    [InlineData("Água", "pagar", "agua", "ambos", true)]
    [InlineData("Luz", "pagar", "agua", "pagar", false)]
    public void Categoria_equivalente_precisa_do_mesmo_nome_e_de_tipo_compativel(string nomeExistente, string tipoExistente, string nomeNovo, string tipoNovo, bool esperado) =>
        Assert.Equal(esperado, FinanceiroRegras.CategoriaEquivalente(nomeExistente, tipoExistente, nomeNovo, tipoNovo));

    [Fact]
    public void Categorias_padrao_sao_10_e_tem_pagar_receber_e_ambos()
    {
        Assert.Equal(10, FinanceiroRegras.CategoriasPadrao.Length);
        Assert.Equal(7, FinanceiroRegras.CategoriasPadrao.Count(c => c.Tipo == "pagar"));
        Assert.Equal(2, FinanceiroRegras.CategoriasPadrao.Count(c => c.Tipo == "receber"));
        Assert.Equal("Outros", FinanceiroRegras.CategoriasPadrao.Single(c => c.Tipo == "ambos").Nome);
        Assert.Equal(FinanceiroRegras.CategoriasPadrao.Length, FinanceiroRegras.CategoriasPadrao.Select(c => c.Nome).Distinct().Count());
    }

    [Fact]
    public void Valor_do_ajuste_leva_o_saldo_ate_o_novo_valor_ou_usa_o_informado()
    {
        Assert.Equal(80m, FinanceiroRegras.ValorDoAjuste("ajuste", 180m, null, 100m));          // registra a diferença até o novo saldo
        Assert.Equal(-50m, FinanceiroRegras.ValorDoAjuste("ajuste", 50m, 999m, 100m));          // no ajuste o valor informado não vale
        Assert.Equal(10m, FinanceiroRegras.ValorDoAjuste("entrada", 0m, 10m, 100m));
        Assert.Equal(5m, FinanceiroRegras.ValorDoAjuste("saida", 0m, 5m, 100m));
        Assert.Equal(0m, FinanceiroRegras.ValorDoAjuste("entrada", 0m, null, 100m));            // sem valor: registra zero
    }

    [Fact]
    public void Texto_da_transferencia_so_tem_o_traco_quando_ha_observacao()
    {
        Assert.Equal("Transferência para Caixa — Reforço", FinanceiroRegras.ObservacaoDaTransferencia("para", "Caixa", "Reforço"));
        Assert.Equal("Transferência de Banco", FinanceiroRegras.ObservacaoDaTransferencia("de", "Banco", null));
        Assert.Equal("Transferência de Banco", FinanceiroRegras.ObservacaoDaTransferencia("de", "Banco", "  "));
    }

    // ── Ícone da categoria: nunca fica sem ícone ──

    private const string Etiqueta = "\U0001F3F7\uFE0F";   // 🏷️ (etiqueta + seletor de emoji)

    [Theory]
    [InlineData(null, Etiqueta)]
    [InlineData("", Etiqueta)]
    [InlineData("   ", Etiqueta)]
    [InlineData("🏠", "🏠")]
    [InlineData("  🏠  ", "🏠")]
    [InlineData(" \t💧\n", "💧")]
    public void Icone_da_categoria_cai_no_padrao_quando_vazio_e_apara_quando_vem(string? informado, string esperado) =>
        Assert.Equal(esperado, FinanceiroRegras.IconeDaCategoria(informado));

    [Fact]
    public void O_icone_padrao_da_categoria_e_a_etiqueta()
    {
        Assert.Equal(Etiqueta, FinanceiroRegras.IconePadraoDaCategoria);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("🏠", true)]
    [InlineData(Etiqueta, true)]            // 2 caracteres do banco (a coluna é varchar(4), conta caracteres e não bytes)
    [InlineData("  🏠  ", true)]            // o limite vale depois de aparar
    [InlineData("abcd", true)]              // 4 = no limite
    [InlineData("abcde", false)]
    [InlineData("👨‍👩‍👧", false)]            // família: 5 caracteres (3 pessoas + 2 ligações)
    public void Icone_da_categoria_respeita_o_tamanho_da_coluna(string? icone, bool valido)
    {
        var erro = FinanceiroRegras.ValidarIconeDaCategoria(icone);

        Assert.Equal(valido, erro is null);
        if (!valido) Assert.Equal("O ícone da categoria é longo demais. Use um emoji ou até 4 caracteres.", erro);
    }

    [Fact]
    public void Todas_as_categorias_padrao_tem_icone_valido()
    {
        Assert.All(FinanceiroRegras.CategoriasPadrao, c =>
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Icone));
            Assert.Null(FinanceiroRegras.ValidarIconeDaCategoria(c.Icone));
        });
    }
}
