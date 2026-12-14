using System.Text;
using LojaApi.Domain.Financeiro;
using static LojaApi.Tests.Suporte.ExtratosExemplos;

namespace LojaApi.Tests.Domain.AggregatesModel.FinanceiroTeste;

public class ExtratoPlanilhaParserTests
{
    private static DateTime Dia(int d, int m = 12, int a = 2026) => new(a, m, d, 12, 0, 0, DateTimeKind.Utc);

    private static OfxExtrato Ler(byte[] bytes)
    {
        Assert.True(ExtratoArquivoParser.TentarLer(bytes, out var e, out var erro), erro);
        return e!;
    }

    private static string Erro(byte[] bytes)
    {
        Assert.False(ExtratoArquivoParser.TentarLer(bytes, out var e, out var erro));
        Assert.Null(e);
        return erro!;
    }

    private static void ConferirSantander(OfxExtrato e)
    {
        Assert.Equal(9, e.Transacoes.Count);
        Assert.Equal((Dia(8), Dia(14)), (e.Inicio, e.Fim));
        Assert.Equal("BRL", e.Moeda);

        var primeira = e.Transacoes[0];
        Assert.Equal((Dia(14), -187.47m, "Pix enviado - Loja Exemplo Ltda"), (primeira.Data, primeira.Valor, primeira.Descricao));
        Assert.Equal((350.00m, "Pix recebido - Maria Teste"), (e.Transacoes[1].Valor, e.Transacoes[1].Descricao));
        Assert.Equal("Debito visa electron brasil - 12/12 padaria teste", e.Transacoes[2].Descricao);
        Assert.Equal(1636.94m, e.Transacoes[5].Valor);
        Assert.Equal(-1234.56m, e.Transacoes[8].Valor);
        Assert.Equal(Dia(8), e.Transacoes[8].Data);
        Assert.All(e.Transacoes, t => { Assert.Null(t.FitId); Assert.Equal(DateTimeKind.Utc, t.Data.Kind); Assert.Equal(t.Valor < 0 ? "DEBIT" : "CREDIT", t.Tipo); });
    }

    // ── CSV do Santander ─────────────────────────────────────────────────────

    [Fact]
    public void Le_o_CSV_do_Santander_com_BOM_ponto_e_virgula_descricao_em_duas_linhas_e_valor_com_virgula() =>
        ConferirSantander(Ler(Bytes(SantanderCsv)));

    [Fact]
    public void Le_o_XLSX_do_Santander_com_datas_em_texto_e_valores_numericos() =>
        ConferirSantander(Ler(Bytes(SantanderXlsx)));

    [Fact]
    public void CSV_e_XLSX_do_mesmo_extrato_geram_exatamente_as_mesmas_chaves_para_nao_duplicar()
    {
        var csv = ExtratoRegras.ChavesDasTransacoes(Ler(Bytes(SantanderCsv)).Transacoes);
        var xlsx = ExtratoRegras.ChavesDasTransacoes(Ler(Bytes(SantanderXlsx)).Transacoes);

        Assert.Equal(csv, xlsx);
        Assert.Equal(9, csv.Distinct().Count());               // os dois "Debito ... mercado teste" iguais do mesmo dia continuam sendo dois
        Assert.All(csv, c => Assert.StartsWith("D:", c));
    }

    [Fact]
    public void CSV_com_quebras_de_linha_do_Windows_e_sem_BOM_tambem_le()
    {
        var texto = "Data;Descrição;Valor\r\n01/12/2026;\"Pix enviado\r\nFulano\";-10,50\r\n02/12/2026;Tarifa;-1,00\r\n";
        var e = Ler(Csv(texto, comBom: false));
        Assert.Equal(["Pix enviado - Fulano", "Tarifa"], e.Transacoes.Select(t => t.Descricao));
        Assert.Equal([-10.50m, -1.00m], e.Transacoes.Select(t => t.Valor));
    }

    [Fact]
    public void CSV_em_Windows1252_mantem_os_acentos()
    {
        var bytes = CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetBytes("Data;Descrição;Valor\n01/12/2026;AÇAÍ PÃO;-5,00\n");
        Assert.Equal("AÇAÍ PÃO", Ler(bytes).Transacoes[0].Descricao);
    }

    [Theory]
    [InlineData(",", "01/12/2026,\"Luz, energia\",\"-10.50\"")]
    [InlineData("\t", "01/12/2026\tLuz energia\t-10,50")]
    public void Separadores_virgula_e_tab_sao_detectados(string sep, string linhaDeDados)
    {
        var cabecalho = $"Data{sep}Descrição{sep}Valor";
        var e = Ler(Csv($"{cabecalho}\n{linhaDeDados}\n"));
        Assert.Equal((Dia(1), -10.50m), (e.Transacoes[0].Data, e.Transacoes[0].Valor));
    }

    [Fact]
    public void Aspas_duplicadas_dentro_do_campo_viram_uma_aspa()
    {
        var e = Ler(Csv("Data;Descrição;Valor\n01/12/2026;\"Loja \"\"Boa\"\" Ltda\";-1,00\n"));
        Assert.Equal("Loja \"Boa\" Ltda", e.Transacoes[0].Descricao);
    }

    [Fact]
    public void Descricao_com_espacos_e_linhas_vazias_vira_texto_limpo()
    {
        var e = Ler(Csv("Data;Descrição;Valor\n01/12/2026;\"  Pix   enviado \n\n   Fulano   de   Tal \";-1,00\n"));
        Assert.Equal("Pix enviado - Fulano de Tal", e.Transacoes[0].Descricao);
    }

    // ── Colunas ──────────────────────────────────────────────────────────────

    [Fact]
    public void Titulos_podem_ter_outros_nomes_e_ordem_e_o_cabecalho_do_banco_e_ignorado()
    {
        var texto = "Banco Exemplo\nTitular;Fulano\n\nSaldo anterior;100,00\nData lançamento;Histórico;Crédito;Débito;Saldo\n"
            + "03/12/2026;Salário;1.500,00;;1.600,00\n04/12/2026;Aluguel;;800,00;800,00\n";
        var e = Ler(Csv(texto));
        Assert.Equal([1500.00m, -800.00m], e.Transacoes.Select(t => t.Valor));
        Assert.Equal(["Salário", "Aluguel"], e.Transacoes.Select(t => t.Descricao));
        Assert.Equal((Dia(3), Dia(4)), (e.Inicio, e.Fim));   // sem "Período" no cabeçalho: do primeiro ao último lançamento
    }

    [Fact]
    public void Debito_ja_negativo_na_coluna_de_debito_continua_saida()
    {
        var e = Ler(Csv("Data;Descrição;Crédito;Débito\n01/12/2026;A;;-20,00\n02/12/2026;B;30,00;\n"));
        Assert.Equal([-20.00m, 30.00m], e.Transacoes.Select(t => t.Valor));
    }

    [Fact]
    public void Linha_de_total_ou_rodape_sem_data_e_ignorada_e_a_primeira_coluna_de_descricao_vale()
    {
        var e = Ler(Csv("Data;Descrição;Valor;Saldo\n01/12/2026;Tarifa;-1,00;99,00\nTotal;;-1,00;\n\n"));
        Assert.Single(e.Transacoes);
    }

    [Fact]
    public void Sem_titulos_reconhecidos_devolve_mensagem_clara()
    {
        Assert.Equal(ExtratoPlanilhaParser.ErroSemColunas, Erro(Csv("a;b;c\n1;2;3\n")));
        Assert.Equal(ExtratoPlanilhaParser.ErroSemColunas, Erro(Csv("Isto é só um texto qualquer.\nOutra linha.\n")));
        Assert.Equal(ExtratoPlanilhaParser.ErroSemColunas, Erro(Csv("Data;Descrição\n01/12/2026;Sem coluna de valor\n")));
    }

    [Fact]
    public void Titulos_sem_nenhuma_movimentacao_ou_valor_invalido_recusam_com_mensagem()
    {
        Assert.Equal("Nenhuma movimentação foi encontrada neste arquivo.", Erro(Csv("Data;Descrição;Valor\n")));
        Assert.Equal("A linha 3 do arquivo está com o valor inválido.", Erro(Csv("Data;Descrição;Valor\n01/12/2026;A;-1,00\n02/12/2026;B;dez\n")));
        Assert.Equal("A linha 2 do arquivo está com o valor inválido.", Erro(Csv("Data;Descrição;Valor\n01/12/2026;A;\n")));
    }

    // ── Datas e valores ──────────────────────────────────────────────────────

    [Theory]
    [InlineData("14/12/2026", false, 2026, 12, 14)]
    [InlineData("4/2/2026", false, 2026, 2, 4)]
    [InlineData("14/12/26", false, 2026, 12, 14)]
    [InlineData("2026-12-14", false, 2026, 12, 14)]
    [InlineData("14-12-2026", false, 2026, 12, 14)]
    [InlineData("14.12.2026", false, 2026, 12, 14)]
    [InlineData("14/12/2026 23:59:59", false, 2026, 12, 14)]
    [InlineData("2026-12-14T00:00:00", false, 2026, 12, 14)]
    [InlineData("20000", true, 1954, 10, 3)]        // limites do serial aceito
    [InlineData("80000", true, 2119, 1, 11)]
    [InlineData("46370", true, 2026, 12, 14)]       // serial do Excel
    [InlineData("46370.9999", true, 2026, 12, 14)]  // hora do dia não muda o dia
    [InlineData("29/02/2028", false, 2028, 2, 29)]
    public void Datas_validas(string texto, bool numero, int a, int m, int d)
    {
        Assert.True(ExtratoPlanilhaParser.TentarLerData(new(texto, numero), out var data));
        Assert.Equal(Dia(d, m, a), data);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("Total", false)]
    [InlineData("31/02/2026", false)]
    [InlineData("12/14/2026", false)]   // mês 14: formato americano não é aceito (extrato brasileiro)
    [InlineData("14/12", false)]
    [InlineData("100", true)]           // número pequeno não é data
    [InlineData("99999999", true)]
    [InlineData("19999", true)]
    [InlineData("80001", true)]
    [InlineData("01/01/1850", false)]
    [InlineData("46370", false)]        // texto "46370" (não número) não é data
    public void Datas_invalidas(string texto, bool numero) =>
        Assert.False(ExtratoPlanilhaParser.TentarLerData(new(texto, numero), out _));

    [Theory]
    [InlineData("-187,47", false, -187.47)]
    [InlineData("1.234,56", false, 1234.56)]
    [InlineData("-1.234,56", false, -1234.56)]
    [InlineData("R$ 1.234,56", false, 1234.56)]
    [InlineData("R$ -10,00", false, -10.00)]
    [InlineData("10,00-", false, -10.00)]
    [InlineData("1.234", false, 1234)]           // um ponto e 3 dígitos no CSV brasileiro é milhar
    [InlineData("12.345.678,90", false, 12345678.90)]
    [InlineData("0,5", false, 0.5)]
    [InlineData("100", false, 100)]
    [InlineData("-187.47", true, -187.47)]       // número do XLSX: ponto é decimal
    [InlineData("1234.5", true, 1234.5)]
    [InlineData("1234.567", true, 1234.57)]
    [InlineData("-4", true, -4)]
    [InlineData("1.234", true, 1.23)]            // número do XLSX com 3 casas: ponto é decimal (não milhar)
    public void Valores_validos(string texto, bool numero, double esperado)
    {
        Assert.True(ExtratoPlanilhaParser.TentarLerValorDaCelula(new(texto, numero), out var v));
        Assert.Equal((decimal)esperado, v);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("abc", false)]
    [InlineData("R$", false)]
    [InlineData("1,2,3x", false)]
    [InlineData("", true)]
    public void Valores_invalidos(string texto, bool numero) =>
        Assert.False(ExtratoPlanilhaParser.TentarLerValorDaCelula(new(texto, numero), out _));

    // ── XLSX: variações ──────────────────────────────────────────────────────

    private static readonly string[] Titulos = ["Data", "Descrição", "Valor"];

    [Fact]
    public void XLSX_com_data_serial_numerica_texto_inline_e_celulas_vazias()
    {
        var bytes = Xlsx([
            [Inline("Extrato"), Vazia()],
            [Inline("Período do extrato"), Inline("01/12/2026 a 15/12/2026")],
            [Inline("Data"), Inline("Descrição"), Inline("Valor")],
            [Num("46358"), Inline("Pix enviado\nFulano"), Num("-10.5")],
            [Num("46360.5"), Inline("Tarifa"), Num("-1")],
            [Vazia(), Vazia(), Vazia()],
        ]);

        var e = Ler(bytes);

        Assert.Equal([Dia(2), Dia(4)], e.Transacoes.Select(t => t.Data));
        Assert.Equal([-10.5m, -1m], e.Transacoes.Select(t => t.Valor));
        Assert.Equal("Pix enviado - Fulano", e.Transacoes[0].Descricao);
        Assert.Equal((Dia(1), Dia(15)), (e.Inicio, e.Fim));
    }

    [Fact]
    public void XLSX_le_a_primeira_planilha_da_pasta_mesmo_que_ela_nao_seja_a_sheet1_e_com_caminho_absoluto()
    {
        var linhas = new[] { new[] { Txt(0), Txt(1), Txt(2) }, new[] { Txt(3), Txt(4), Num("-2.25") } };
        var compartilhadas = new[] { "Data", "Descrição", "Valor", "05/12/2026", "Compra" };

        var e = Ler(Xlsx(linhas, compartilhadas, alvoAbsoluto: true));
        Assert.Equal((Dia(5), -2.25m, "Compra"), (e.Transacoes[0].Data, e.Transacoes[0].Valor, e.Transacoes[0].Descricao));

        // a primeira planilha da pasta é a "Capa" (sem movimentações): é ela que vale, e o erro diz o que falta
        Assert.Equal(ExtratoPlanilhaParser.ErroSemColunas, Erro(Xlsx(linhas, compartilhadas, segundaPlanilhaPrimeiro: true)));
    }

    [Fact]
    public void XLSX_que_nao_abre_ou_esta_corrompido_devolve_mensagem_clara()
    {
        var corrompido = new byte[] { 0x50, 0x4B, 0x03, 0x04, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
        Assert.Contains("Não foi possível abrir este arquivo Excel", Erro(corrompido));

        using var ms = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
        {
            using var w = new StreamWriter(zip.CreateEntry("qualquer.txt").Open()); w.Write("oi");
        }
        Assert.Contains("Não foi possível abrir este arquivo Excel", Erro(ms.ToArray()));
    }

    [Fact]
    public void XLSX_bomba_que_descompacta_demais_e_recusado()
    {
        using var ms = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
        {
            using var w = new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml").Open());
            // XML válido (uma planilha vazia seguida de um comentário gigante): só a proteção de tamanho o barra
            w.Write("<?xml version=\"1.0\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData/></worksheet><!--");
            var bloco = new string('a', 1024 * 1024);
            for (var i = 0; i < 25; i++) w.Write(bloco);
            w.Write("-->");
        }
        var bytes = ms.ToArray();
        Assert.True(bytes.Length < OfxParser.TamanhoMaximoBytes);

        Assert.Contains("Não foi possível abrir este arquivo Excel", Erro(bytes));
    }

    [Fact]
    public void XML_com_entidade_externa_nao_e_processado()
    {
        var sheet = "<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY e SYSTEM \"file:///etc/passwd\">]><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>&e;</t></is></c></row></sheetData></worksheet>";
        using var ms = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
        {
            using var w = new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml").Open()); w.Write(sheet);
        }
        Assert.Contains("Não foi possível abrir este arquivo Excel", Erro(ms.ToArray()));
    }

    // ── Limites e formato ────────────────────────────────────────────────────

    [Fact]
    public void Mais_de_5000_movimentacoes_e_recusado_no_CSV_e_5000_passa()
    {
        string Gera(int n) => "Data;Descrição;Valor\n" + string.Concat(Enumerable.Range(1, n).Select(i => $"01/12/2026;Item {i};-1,00\n"));
        Assert.Equal(5000, Ler(Csv(Gera(5000))).Transacoes.Count);
        Assert.Contains("demais (máximo de 5000)", Erro(Csv(Gera(5001))));
    }

    [Fact]
    public void Mais_de_50_mil_linhas_e_recusado_no_CSV_e_no_XLSX()
    {
        var csv = "Data;Descrição;Valor\n" + string.Concat(Enumerable.Range(0, ExtratoPlanilhaParser.MaximoDeLinhasLidas + 1).Select(_ => "01/12/2026;a;-1,00\n"));
        Assert.Contains("linhas demais", Erro(Csv(csv)));

        var linhas = new List<string[]> { new[] { Inline("Data"), Inline("Descrição"), Inline("Valor") } };
        linhas.AddRange(Enumerable.Range(0, ExtratoPlanilhaParser.MaximoDeLinhasLidas).Select(_ => new[] { Inline("01/12/2026"), Inline("a"), Num("-1") }));
        var xlsx = Xlsx(linhas);
        Assert.True(xlsx.Length < OfxParser.TamanhoMaximoBytes);
        Assert.Contains("linhas demais", Erro(xlsx));
    }

    [Fact]
    public void Arquivo_vazio_grande_demais_binario_e_PDF_sao_recusados_com_mensagem()
    {
        Assert.Equal("O arquivo está vazio.", Erro([]));
        Assert.Contains("grande demais", Erro(new byte[OfxParser.TamanhoMaximoBytes + 1]));
        Assert.Equal(ExtratoPlanilhaParser.ErroFormatoDesconhecido, Erro(Encoding.ASCII.GetBytes("%PDF-1.4 conteudo")));
        Assert.Equal(ExtratoPlanilhaParser.ErroFormatoDesconhecido, Erro([0x01, 0x00, 0x02, 0x00, 0x03, 0x00]));
    }

    [Fact]
    public void O_formato_e_descoberto_pelo_conteudo_e_o_OFX_continua_funcionando()
    {
        var ofx = Ler(OfxExemplos.Bytes(OfxExemplos.SgmlLatin1));
        Assert.Equal(3, ofx.Transacoes.Count);
        Assert.NotNull(ofx.Transacoes[0].FitId);

        Assert.Contains("data inválida", Erro(OfxExemplos.Bytes(OfxExemplos.Quebrado)));   // tem <OFX: erro vem do leitor de OFX
    }

    [Fact]
    public void Descricao_muito_longa_nao_quebra_a_leitura()
    {
        var e = Ler(Csv($"Data;Descrição;Valor\n01/12/2026;{new string('x', 5000)};-1,00\n"));
        Assert.Equal(5000, e.Transacoes[0].Descricao.Length);   // quem grava corta em 200
    }
}
