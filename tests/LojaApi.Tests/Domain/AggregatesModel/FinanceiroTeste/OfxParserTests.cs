using System.Text;
using LojaApi.Domain.Financeiro;

namespace LojaApi.Tests.Domain.AggregatesModel.FinanceiroTeste;

public class OfxParserTests
{
    private static OfxExtrato Ler(byte[] bytes)
    {
        Assert.True(OfxParser.TentarLer(bytes, out var extrato, out var erro), erro);
        return extrato!;
    }

    private static string Erro(byte[] bytes)
    {
        Assert.False(OfxParser.TentarLer(bytes, out var extrato, out var erro));
        Assert.Null(extrato);
        return erro!;
    }

    private static DateTime Dia(int a, int m, int d) => new(a, m, d, 12, 0, 0, DateTimeKind.Utc);

    private static byte[] Sgml(string transacoes, string cabecalho = "OFXHEADER:100\nDATA:OFXSGML\nCHARSET:NONE\n\n") =>
        Encoding.UTF8.GetBytes($"{cabecalho}<OFX><BANKMSGSRSV1><STMTTRNRS><STMTRS><BANKTRANLIST>{transacoes}</BANKTRANLIST></STMTRS></STMTTRNRS></BANKMSGSRSV1></OFX>");

    // ── Formatos ─────────────────────────────────────────────────────────────

    [Fact]
    public void Le_OFX_1x_SGML_em_Latin1_com_conta_periodo_saldo_e_acentos()
    {
        var e = Ler(OfxExemplos.Bytes(OfxExemplos.SgmlLatin1));

        Assert.Equal(("0033", "01000123456", "BRL"), (e.BancoId, e.ContaId, e.Moeda));
        Assert.Equal((Dia(2026, 12, 1), Dia(2026, 12, 10)), (e.Inicio, e.Fim));
        Assert.Equal((1234.56m, Dia(2026, 12, 10)), (e.SaldoFinal, e.DataSaldoFinal));
        Assert.Equal(3, e.Transacoes.Count);

        var aluguel = e.Transacoes[0];
        Assert.Equal(("DEBIT", Dia(2026, 12, 3), -1200.00m, "2026120300001", "0000001"), (aluguel.Tipo, aluguel.Data, aluguel.Valor, aluguel.FitId, aluguel.NumeroCheque));
        Assert.Equal("ALUGUEL LOJA IMOBILIÁRIA SÃO JOÃO", aluguel.Descricao);
        Assert.Equal("PIX RECEBIDO - MARIA DA CONCEIÇÃO", e.Transacoes[1].Descricao);
        Assert.Equal(350.75m, e.Transacoes[1].Valor);
        Assert.Equal("COMPRA DÉBITO PADARIA PÃO QUENTE", e.Transacoes[2].Descricao);
    }

    [Fact]
    public void Le_OFX_2x_XML_em_UTF8_e_desfaz_as_entidades()
    {
        var e = Ler(OfxExemplos.Bytes(OfxExemplos.XmlUtf8));

        Assert.Equal(("0260", "12345678-9", "BRL"), (e.BancoId, e.ContaId, e.Moeda));
        Assert.Equal((Dia(2026, 11, 1), Dia(2026, 11, 30), 2000.00m), (e.Inicio, e.Fim, e.SaldoFinal));
        Assert.Equal(2, e.Transacoes.Count);
        Assert.Equal("Transferência enviada - Café & Cia Ltda", e.Transacoes[0].Descricao);
        Assert.Equal(-45.10m, e.Transacoes[0].Valor);
        Assert.Equal("6d1e0c9a-2a38-4a8e-9a53-aaaaaaaa0001", e.Transacoes[0].FitId);
        Assert.Equal(1500.00m, e.Transacoes[1].Valor);
    }

    [Fact]
    public void Datas_com_hora_e_fuso_guardam_o_dia_escrito_sem_deslocar()
    {
        var e = Ler(OfxExemplos.Bytes(OfxExemplos.ComFuso));

        Assert.Equal(Dia(2026, 12, 1), e.Transacoes[0].Data);    // 00:00 no fuso -3: nunca vira 30/11
        Assert.Equal(Dia(2026, 12, 15), e.Transacoes[1].Data);   // 23:59:59 no fuso -3: nunca vira 16/12
        Assert.Equal(Dia(2026, 12, 10), e.Transacoes[2].Data);   // 21:00 no fuso -4
        Assert.Equal((Dia(2026, 12, 1), Dia(2026, 12, 15)), (e.Inicio, e.Fim));
        Assert.All(e.Transacoes, t => Assert.Equal(DateTimeKind.Utc, t.Data.Kind));
    }

    [Fact]
    public void Valores_com_virgula_decimal_e_milhar_viram_numeros_certos()
    {
        var e = Ler(OfxExemplos.Bytes(OfxExemplos.VirgulaDecimal));

        Assert.Equal([-1234.56m, 1000.50m, -0.99m], e.Transacoes.Select(t => t.Valor));
        Assert.Null(e.BancoId);
        Assert.Null(e.SaldoFinal);
    }

    [Fact]
    public void Arquivo_quebrado_ou_que_nao_e_OFX_devolve_mensagem_clara_e_nao_estoura()
    {
        Assert.Equal("A movimentação 1 do arquivo está com a data inválida.", Erro(OfxExemplos.Bytes(OfxExemplos.Quebrado)));
        Assert.Contains("não parece ser um extrato OFX", Erro(OfxExemplos.Bytes(OfxExemplos.NaoEOfx)));
        Assert.Equal("O arquivo está vazio.", Erro([]));
        Assert.Contains("não parece ser um extrato OFX", Erro(new byte[] { 0xFF, 0xFE, 0x00, 0x01, 0x80 }));
        Assert.Equal("Nenhuma movimentação foi encontrada neste arquivo.", Erro(Sgml("")));
    }

    // ── Codificação ──────────────────────────────────────────────────────────

    [Fact]
    public void Latin1_sem_cabecalho_cai_para_Windows1252_e_UTF8_sem_cabecalho_continua_UTF8()
    {
        const string xml = "<OFX><STMTTRN><DTPOSTED>20261201</DTPOSTED><TRNAMT>-5.00</TRNAMT><FITID>X1</FITID><MEMO>AÇAÍ E PÃO DE QUEIJO</MEMO></STMTTRN></OFX>";
        var latin1 = Encoding.Latin1.GetBytes(xml);
        var utf8 = Encoding.UTF8.GetBytes(xml);
        Assert.NotEqual(latin1.Length, utf8.Length);

        Assert.Equal("AÇAÍ E PÃO DE QUEIJO", Ler(latin1).Transacoes[0].Descricao);
        Assert.Equal("AÇAÍ E PÃO DE QUEIJO", Ler(utf8).Transacoes[0].Descricao);
        Assert.Equal("AÇAÍ E PÃO DE QUEIJO", Ler([0xEF, 0xBB, 0xBF, .. utf8]).Transacoes[0].Descricao);   // com BOM
    }

    [Fact]
    public void Cabecalho_que_declara_o_charset_manda_na_decodificacao()
    {
        // Windows-1252 tem "€" no byte 0x80 e aspas curvas em 0x93/0x94 (Latin-1 puro não tem)
        var corpo = "<OFX><STMTTRN><DTPOSTED>20261201<TRNAMT>-5.00<FITID>X1<MEMO>PAGO “ok”</STMTTRN></OFX>";
        var win = CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetBytes("OFXHEADER:100\nCHARSET:1252\n\n" + corpo);
        Assert.Equal("PAGO “ok”", Ler(win).Transacoes[0].Descricao);

        var utf8 = Encoding.UTF8.GetBytes("OFXHEADER:100\nCHARSET:UTF-8\n\n" + corpo.Replace("ok", "ação"));
        Assert.Equal("PAGO “açao”".Replace("açao", "ação"), Ler(utf8).Transacoes[0].Descricao);
    }

    // ── Datas ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("20261203", 2026, 12, 3)]
    [InlineData("20261203103000", 2026, 12, 3)]
    [InlineData("20261203103000.123", 2026, 12, 3)]
    [InlineData("20261203103000[-3:BRT]", 2026, 12, 3)]
    [InlineData("20261203000000[-3:BRT]", 2026, 12, 3)]
    [InlineData("20261203235959.000[-3:BRT]", 2026, 12, 3)]
    [InlineData("20261203[0:GMT]", 2026, 12, 3)]
    [InlineData("  20240229  ", 2024, 2, 29)]
    public void Datas_validas(string texto, int a, int m, int d)
    {
        Assert.True(OfxParser.TentarLerData(texto, out var data));
        Assert.Equal(Dia(a, m, d), data);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("2026")]
    [InlineData("20261301")]
    [InlineData("20261200")]
    [InlineData("20261232")]
    [InlineData("20250229")]
    [InlineData("2026-12-03")]
    [InlineData("1899-12-03")]
    [InlineData("18991203")]
    [InlineData("20261203X")]
    public void Datas_invalidas(string? texto) => Assert.False(OfxParser.TentarLerData(texto, out _));

    // ── Valores ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("-1234.56", -1234.56)]
    [InlineData("1234.56", 1234.56)]
    [InlineData("+10", 10)]
    [InlineData("-1234,56", -1234.56)]
    [InlineData("1234,56", 1234.56)]
    [InlineData("1.234,56", 1234.56)]
    [InlineData("-1.234,56", -1234.56)]
    [InlineData("1,234.56", 1234.56)]
    [InlineData("-1,234,567.89", -1234567.89)]
    [InlineData("1.234.567,89", 1234567.89)]
    [InlineData("100", 100)]
    [InlineData("0.5", 0.5)]
    [InlineData(",5", 0.5)]
    [InlineData("-0,99", -0.99)]
    [InlineData("10.005", 10.01)]
    [InlineData("12-", -12)]
    [InlineData(" - 7.50 ", -7.50)]
    [InlineData("0", 0)]
    public void Valores_validos_com_sinal_e_separadores(string texto, double esperado)
    {
        Assert.True(OfxParser.TentarLerValor(texto, out var valor));
        Assert.Equal((decimal)esperado, valor);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("-")]
    [InlineData("1,2,3x")]
    [InlineData("R$ 10,00")]
    [InlineData("1e5")]
    [InlineData(".")]
    public void Valores_invalidos(string? texto) => Assert.False(OfxParser.TentarLerValor(texto, out _));

    [Fact]
    public void Sinal_negativo_e_saida_e_positivo_e_entrada_sao_preservados()
    {
        var e = Ler(Sgml("<STMTTRN><DTPOSTED>20261201<TRNAMT>-10.00<FITID>A00001</STMTTRN><STMTTRN><DTPOSTED>20261201<TRNAMT>10.00<FITID>A00002</STMTTRN>"));
        Assert.Equal([-10.00m, 10.00m], e.Transacoes.Select(t => t.Valor));
    }

    // ── Estrutura ────────────────────────────────────────────────────────────

    [Fact]
    public void Transacao_sem_data_ou_sem_valor_recusa_o_arquivo_apontando_o_numero()
    {
        Assert.Equal("A movimentação 2 do arquivo está com a data inválida.",
            Erro(Sgml("<STMTTRN><DTPOSTED>20261201<TRNAMT>-1.00</STMTTRN><STMTTRN><TRNAMT>-1.00</STMTTRN>")));
        Assert.Equal("A movimentação 1 do arquivo está com o valor inválido.",
            Erro(Sgml("<STMTTRN><DTPOSTED>20261201<TRNAMT>dez</STMTTRN>")));
        Assert.Equal("A movimentação 1 do arquivo está com o valor inválido.",
            Erro(Sgml("<STMTTRN><DTPOSTED>20261201</STMTTRN>")));
    }

    [Fact]
    public void SGML_sem_fechar_a_transacao_ainda_separa_uma_da_outra()
    {
        var e = Ler(Sgml("<STMTTRN><DTPOSTED>20261201<TRNAMT>-1.00<FITID>S00001<STMTTRN><DTPOSTED>20261202<TRNAMT>-2.00<FITID>S00002"));
        Assert.Equal([-1.00m, -2.00m], e.Transacoes.Select(t => t.Valor));
    }

    [Fact]
    public void Campos_opcionais_ausentes_viram_vazio_ou_nulo_e_nome_igual_ao_memo_nao_repete()
    {
        var e = Ler(Sgml("<STMTTRN><DTPOSTED>20261201<TRNAMT>-1.00</STMTTRN><STMTTRN><DTPOSTED>20261201<TRNAMT>-2.00<NAME>LUZ<MEMO>luz</STMTTRN>"));
        Assert.Equal(("", null, null, ""), (e.Transacoes[0].Tipo, e.Transacoes[0].FitId, e.Transacoes[0].NumeroCheque, e.Transacoes[0].Descricao));
        Assert.Equal("LUZ", e.Transacoes[1].Descricao);
    }

    [Fact]
    public void Cartao_de_credito_CCSTMTRS_tambem_e_lido()
    {
        var texto = "<OFX><CREDITCARDMSGSRSV1><CCSTMTTRNRS><CCSTMTRS><CURDEF>BRL<CCACCTFROM><ACCTID>4000</CCACCTFROM><BANKTRANLIST><STMTTRN><DTPOSTED>20261201<TRNAMT>-9.90<FITID>CC0001<MEMO>STREAMING</STMTTRN></BANKTRANLIST></CCSTMTRS></CCSTMTTRNRS></CREDITCARDMSGSRSV1></OFX>";
        var e = Ler(Encoding.UTF8.GetBytes(texto));
        Assert.Equal(("4000", -9.90m), (e.ContaId, e.Transacoes[0].Valor));
    }

    // ── Limites ──────────────────────────────────────────────────────────────

    [Fact]
    public void Arquivo_acima_de_2MB_e_recusado()
    {
        var grande = new byte[OfxParser.TamanhoMaximoBytes + 1];
        Assert.Contains("grande demais", Erro(grande));

        var noLimite = Encoding.UTF8.GetBytes("<OFX><STMTTRN><DTPOSTED>20261201<TRNAMT>-1.00<FITID>L00001</STMTTRN></OFX>");
        Array.Resize(ref noLimite, OfxParser.TamanhoMaximoBytes);   // completa com zeros (inofensivo depois do </OFX>)
        Assert.Single(Ler(noLimite).Transacoes);
    }

    [Fact]
    public void Mais_de_5000_transacoes_e_recusado_e_5000_passa()
    {
        string Gera(int n) => string.Concat(Enumerable.Range(1, n).Select(i => $"<STMTTRN><DTPOSTED>20261201<TRNAMT>-1.00<FITID>N{i:D6}</STMTTRN>"));

        Assert.Equal(OfxParser.MaximoDeTransacoes, Ler(Sgml(Gera(OfxParser.MaximoDeTransacoes))).Transacoes.Count);
        Assert.Contains("demais (máximo de 5000)", Erro(Sgml(Gera(OfxParser.MaximoDeTransacoes + 1))));
    }
}
