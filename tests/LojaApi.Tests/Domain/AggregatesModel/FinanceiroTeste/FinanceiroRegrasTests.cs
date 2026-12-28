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

    // ── Data da transferência entre contas ──

    private static readonly DateTime Agora = new(2032, 5, 20, 14, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("2032-05-20", true)]       // hoje
    [InlineData("2032-05-21", true)]       // amanhã (UTC): ainda é hoje para quem está em UTC-4 à noite
    [InlineData("2032-05-10", true)]       // passado
    [InlineData("2032-05-22", false)]      // depois de amanhã
    [InlineData("2033-01-01", false)]
    public void Data_da_transferencia_nao_pode_ser_no_futuro(string data, bool valida)
    {
        var erro = FinanceiroRegras.ValidarDataDaTransferencia(DateTime.Parse(data), Agora);

        Assert.Equal(valida, erro is null);
        if (!valida) Assert.Equal("A data da transferência não pode ser no futuro.", erro);
    }

    [Fact]
    public void Transferencia_sem_data_usa_o_agora_e_com_data_usa_o_meio_dia_utc_do_dia()
    {
        Assert.Equal(Agora, FinanceiroRegras.MomentoDaTransferencia(null, Agora));
        Assert.Equal(new DateTime(2032, 5, 10, 12, 0, 0, DateTimeKind.Utc), FinanceiroRegras.MomentoDaTransferencia(new DateTime(2032, 5, 10, 23, 30, 0), Agora));
        Assert.Equal(new DateTime(2032, 5, 10, 12, 0, 0, DateTimeKind.Utc), FinanceiroRegras.MomentoDaTransferencia(DateTime.Parse("2032-05-10"), Agora));
    }

    // ── Movimentação da conta: valor com sinal ──

    [Theory]
    [InlineData("entrada", 30, 30)]
    [InlineData("saida", 30, -30)]
    [InlineData("ajuste", 12.5, 12.5)]       // ajuste: a diferença já vem calculada, com o sinal gravado
    [InlineData("ajuste", -7, -7)]
    public void Valor_da_movimentacao_tem_sinal_pelo_tipo(string tipo, double valor, double esperado) =>
        Assert.Equal((decimal)esperado, FinanceiroRegras.ValorComSinalDaMovimentacao(tipo, (decimal)valor));

    [Theory]
    [InlineData(1, 30, 1, 30)]
    [InlineData(2, 10, 2, 10)]
    [InlineData(0, 0, 1, 30)]                // inválidos voltam ao padrão (página 1, 30 por página)
    [InlineData(-5, -1, 1, 30)]
    [InlineData(3, 500, 3, 100)]             // no máximo 100
    public void Paginacao_das_movimentacoes_fica_dentro_do_limite(int pagina, int porPagina, int paginaEsperada, int tamanhoEsperado) =>
        Assert.Equal((paginaEsperada, tamanhoEsperado), FinanceiroRegras.PaginarMovimentacoes(pagina, porPagina));

    // ── Filtro por mês das movimentações da conta ──

    [Fact]
    public void Sem_ano_e_mes_nao_filtra()
    {
        var (erro, inicio, fim) = FinanceiroRegras.PeriodoDasMovimentacoes(null, null);

        Assert.Equal((null, null, null), (erro, inicio, fim));
    }

    [Theory]
    [InlineData(2032, 5, "2032-05-01", "2032-06-01")]
    [InlineData(2032, 12, "2032-12-01", "2033-01-01")]      // dezembro vira janeiro do ano seguinte
    [InlineData(2032, 1, "2032-01-01", "2032-02-01")]
    [InlineData(2000, 1, "2000-01-01", "2000-02-01")]       // limites do ano
    [InlineData(2100, 12, "2100-12-01", "2101-01-01")]
    public void Mes_valido_vira_o_intervalo_do_dia_1_ate_o_dia_1_do_mes_seguinte_em_utc(int ano, int mes, string de, string ate)
    {
        var (erro, inicio, fim) = FinanceiroRegras.PeriodoDasMovimentacoes(ano, mes);

        Assert.Null(erro);
        Assert.Equal(DateTime.SpecifyKind(DateTime.Parse(de), DateTimeKind.Utc), inicio);
        Assert.Equal(DateTime.SpecifyKind(DateTime.Parse(ate), DateTimeKind.Utc), fim);
    }

    [Theory]
    [InlineData(2032, null, "Informe ano e mês juntos.")]
    [InlineData(null, 5, "Informe ano e mês juntos.")]
    [InlineData(2032, 13, "Mês inválido.")]
    [InlineData(2032, 0, "Mês inválido.")]
    [InlineData(2032, -1, "Mês inválido.")]
    [InlineData(1999, 5, "Ano inválido.")]
    [InlineData(2101, 5, "Ano inválido.")]
    public void Parametros_invalidos_devolvem_a_mensagem_clara(int? ano, int? mes, string mensagem)
    {
        var (erro, inicio, fim) = FinanceiroRegras.PeriodoDasMovimentacoes(ano, mes);

        Assert.Equal((mensagem, null, null), (erro, inicio, fim));
    }
}
