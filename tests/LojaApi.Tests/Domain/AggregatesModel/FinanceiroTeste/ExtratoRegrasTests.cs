using LojaApi.Domain.Financeiro;

namespace LojaApi.Tests.Domain.AggregatesModel.FinanceiroTeste;

public class ExtratoRegrasTests
{
    private static DateTime Dia(int d, int m = 12) => new(2026, m, d, 12, 0, 0, DateTimeKind.Utc);

    private static OfxTransacao T(string? fit, int dia, decimal valor, string memo = "X", string nome = "") =>
        new("DEBIT", Dia(dia), valor, fit, null, nome, memo);

    // ── Chave para não duplicar ──────────────────────────────────────────────

    [Fact]
    public void Com_FITID_confiavel_a_chave_e_o_FITID_e_nao_depende_da_descricao_nem_da_data()
    {
        var a = ExtratoRegras.ChavesDasTransacoes([T("ABC12345", 1, -10m, "LUZ"), T("ABC12346", 2, -20m, "AGUA")]);
        var b = ExtratoRegras.ChavesDasTransacoes([T("ABC12346", 2, -20m, "AGUA COM OUTRO TEXTO")]);

        Assert.Equal(["F:ABC12345", "F:ABC12346"], a);
        Assert.Equal("F:ABC12346", b[0]);
    }

    [Theory]
    [InlineData(null, "ABC12346")]     // um sem FITID
    [InlineData("ABC12345", "ABC12345")] // repetido no arquivo
    [InlineData("1", "2")]            // numeração curta (1, 2, 3...) que muda a cada arquivo
    public void FITID_nao_confiavel_faz_todas_as_chaves_serem_derivadas(string? f1, string? f2)
    {
        var chaves = ExtratoRegras.ChavesDasTransacoes([T(f1, 1, -10m, "LUZ"), T(f2, 2, -20m, "AGUA")]);

        Assert.All(chaves, c => Assert.StartsWith("D:", c));
        Assert.Equal(2, chaves.Distinct().Count());
    }

    [Fact]
    public void Chave_derivada_e_estavel_entre_arquivos_independe_de_acento_caixa_e_da_posicao_no_arquivo()
    {
        var arq1 = ExtratoRegras.ChavesDasTransacoes([T(null, 1, -10m, "Pão Quente"), T(null, 2, -20m, "AGUA")]);
        var arq2 = ExtratoRegras.ChavesDasTransacoes([T(null, 2, -20m, "agua"), T(null, 5, -1m, "outra"), T(null, 1, -10m, "PAO  QUENTE!")]);

        Assert.Equal(arq1[0], arq2[2]);
        Assert.Equal(arq1[1], arq2[0]);
        Assert.Equal("D:20261201|-10.00|pao quente|1", arq1[0]);
    }

    [Fact]
    public void Chave_derivada_distingue_dia_valor_e_descricao_e_numera_as_iguais_do_mesmo_dia()
    {
        var chaves = ExtratoRegras.ChavesDasTransacoes([
            T(null, 1, -10m, "CAFE"), T(null, 1, -10m, "CAFE"), T(null, 1, -10m, "CAFE"),
            T(null, 2, -10m, "CAFE"), T(null, 1, -10.01m, "CAFE"), T(null, 1, -10m, "CHA")]);

        Assert.Equal(6, chaves.Distinct().Count());
        Assert.Equal(["D:20261201|-10.00|cafe|1", "D:20261201|-10.00|cafe|2", "D:20261201|-10.00|cafe|3"], chaves.Take(3));
    }

    [Fact]
    public void Chave_nunca_passa_do_tamanho_da_coluna_nem_com_FITID_enorme_e_a_chave_encurtada_e_estavel()
    {
        var enorme = new string('Z', 300);
        var c1 = ExtratoRegras.ChavesDasTransacoes([T(enorme, 1, -1m)])[0];
        var c2 = ExtratoRegras.ChavesDasTransacoes([T(enorme, 9, -9m, "outro")])[0];

        Assert.True(c1.Length <= ExtratoRegras.MaxChave);
        Assert.Equal(c1, c2);

        var derivada = ExtratoRegras.ChavesDasTransacoes([T(null, 1, -1m, new string('a', 500))])[0];
        Assert.True(derivada.Length <= ExtratoRegras.MaxChave);
    }

    [Fact]
    public void Hash_do_arquivo_e_o_SHA256_em_hexadecimal_minusculo()
    {
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", ExtratoRegras.HashDoArquivo("abc"u8.ToArray()));
        Assert.NotEqual(ExtratoRegras.HashDoArquivo("abc"u8.ToArray()), ExtratoRegras.HashDoArquivo("abd"u8.ToArray()));
    }

    // ── Texto ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Pão  de AÇÚCAR - Loja 12", "pao de acucar loja 12")]
    [InlineData("  ", "")]
    [InlineData(null, "")]
    [InlineData("A*B/C", "a b c")]
    [InlineData("São João & Cia.", "sao joao cia")]
    public void Normaliza_acento_caixa_e_pontuacao(string? entrada, string esperado) => Assert.Equal(esperado, ExtratoRegras.NormalizarTexto(entrada));

    // ── Decisões ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("pendente", false)]
    [InlineData("conciliada", true)]
    [InlineData("criada", true)]
    [InlineData("ignorada", true)]
    public void Só_linha_pendente_pode_ser_decidida_e_so_linha_decidida_pode_ser_desfeita(string situacao, bool decidida)
    {
        Assert.Equal(decidida, ExtratoRegras.ValidarPodeDecidir(situacao) is not null);
        Assert.Equal(decidida, ExtratoRegras.ValidarPodeDesfazer(situacao) is null);
    }

    [Theory]
    [InlineData("pagar", "pendente", false, -100, null)]
    [InlineData("receber", "pendente", false, 100, null)]
    [InlineData("pagar", "pago", false, -100, "não está mais pendente")]
    [InlineData("pagar", "pendente", true, -100, "cartão de crédito")]
    [InlineData("receber", "pendente", false, -100, "só pode pagar uma conta a pagar")]
    [InlineData("pagar", "pendente", false, 100, "só pode receber uma conta a receber")]
    public void Valida_se_o_lancamento_pode_ser_conciliado(string tipo, string status, bool cartao, double valorLinha, string? trecho)
    {
        var erro = ExtratoRegras.ValidarLancamentoParaConciliar(tipo, status, cartao, (decimal)valorLinha);
        if (trecho is null) Assert.Null(erro); else Assert.Contains(trecho, erro);
    }

    [Fact]
    public void Tipo_do_lancamento_vem_do_sinal_e_valor_zero_nao_vira_lancamento()
    {
        Assert.Equal("pagar", ExtratoRegras.TipoDoLancamento(-0.01m));
        Assert.Equal("receber", ExtratoRegras.TipoDoLancamento(0.01m));
        Assert.NotNull(ExtratoRegras.ValidarValorDaLinha(0m));
        Assert.Null(ExtratoRegras.ValidarValorDaLinha(-1m));
    }

    [Fact]
    public void Lancamento_so_conta_como_igual_se_nenhum_campo_mudou()
    {
        var conta = Guid.NewGuid(); var cat = Guid.NewGuid();
        var baseado = new ExtratoRegras.EstadoDoLancamento("pago", Dia(5), conta, 100m, "Aluguel", cat);

        Assert.True(ExtratoRegras.LancamentoContinuaIgual(baseado with { }, baseado));
        Assert.False(ExtratoRegras.LancamentoContinuaIgual(baseado with { Valor = 101m }, baseado));
        Assert.False(ExtratoRegras.LancamentoContinuaIgual(baseado with { Descricao = "Outro" }, baseado));
        Assert.False(ExtratoRegras.LancamentoContinuaIgual(baseado with { Status = "pendente" }, baseado));
        Assert.False(ExtratoRegras.LancamentoContinuaIgual(baseado with { PagoEm = Dia(6) }, baseado));
        Assert.False(ExtratoRegras.LancamentoContinuaIgual(baseado with { ContaBancariaId = Guid.NewGuid() }, baseado));
        Assert.False(ExtratoRegras.LancamentoContinuaIgual(baseado with { CategoriaId = null }, baseado));
    }

    [Fact]
    public void FITID_com_exatamente_6_caracteres_e_confiavel_e_com_5_nao_e()
    {
        Assert.Equal(["F:ABCDEF"], ExtratoRegras.ChavesDasTransacoes([T("ABCDEF", 1, -1m)]));
        Assert.StartsWith("D:", ExtratoRegras.ChavesDasTransacoes([T("ABCDE", 1, -1m)])[0]);
    }
}
