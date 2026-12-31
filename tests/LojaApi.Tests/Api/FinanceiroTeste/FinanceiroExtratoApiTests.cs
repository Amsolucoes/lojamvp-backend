using LojaApi.Domain.Financeiro;
using Microsoft.EntityFrameworkCore;
using static LojaApi.Tests.Suporte.CenariosExtrato;
using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Conciliação bancária: importar o OFX, não duplicar, sugerir, confirmar (um e em lote), criar, ligar a "já lançado", ignorar e desfazer.
[Collection(ColecaoApi.Nome)]
public class FinanceiroExtratoApiTests(ApiFixture api)
{
    private static DateTime Utc(int a, int m, int d, int h = 12) => new(a, m, d, h, 0, 0, DateTimeKind.Utc);

    private async Task<(LojaTeste Loja, Guid Conta)> CenarioAsync(decimal saldoInicial = 1000m)
    {
        var loja = await api.NovaLojaAsync();
        return (loja, await loja.ContaPelaApiAsync("Santander", saldoInicial));
    }

    // ── Acesso ───────────────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Todas_as_rotas_exigem_login()
    {
        var (loja, conta) = await CenarioAsync();
        var id = Guid.NewGuid();
        Assert.Equal(401, (await loja.Site.PostArquivoBytes($"{RotaExtrato}/importar", "arquivo", "x.ofx", [1], ("contaBancariaId", conta.ToString()))).Codigo);
        Assert.Equal(401, (await loja.Site.Get($"{RotaExtrato}/importacoes")).Codigo);
        Assert.Equal(401, (await loja.Site.Get($"{RotaExtrato}/linhas")).Codigo);
        Assert.Equal(401, (await loja.Site.Get($"{RotaExtrato}/linhas/{id}/lancamentos")).Codigo);
        Assert.Equal(401, (await loja.Site.Post($"{RotaExtrato}/linhas/{id}/conciliar", new { lancamentoId = id })).Codigo);
        Assert.Equal(401, (await loja.Site.Post($"{RotaExtrato}/linhas/conciliar-lote", new { itens = new object[0] })).Codigo);
        Assert.Equal(401, (await loja.Site.Post($"{RotaExtrato}/linhas/{id}/criar-lancamento", new { })).Codigo);
        Assert.Equal(401, (await loja.Site.Post($"{RotaExtrato}/linhas/{id}/ja-lancado", new { lancamentoId = id })).Codigo);
        Assert.Equal(401, (await loja.Site.Post($"{RotaExtrato}/linhas/{id}/ignorar")).Codigo);
        Assert.Equal(401, (await loja.Site.Post($"{RotaExtrato}/linhas/{id}/desfazer")).Codigo);
    }

    // ── Importação ───────────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Importar_grava_so_as_linhas_pendentes_e_nao_mexe_no_financeiro()
    {
        var (loja, conta) = await CenarioAsync(500m);
        await loja.AvulsoPelaApiAsync(conta, "pagar", "Aluguel", 1200m, "2026-12-02");

        var r = await loja.ImportarOkAsync(conta, OfxExemplos.Bytes(OfxExemplos.SgmlLatin1), "C:\\Downloads\\extrato dezembro.ofx");

        Assert.Equal(3, r.Json.GetProperty("qtdLinhas").GetInt32());
        Assert.Equal(3, r.Json.GetProperty("qtdNovas").GetInt32());
        Assert.Equal(0, r.Json.GetProperty("qtdDuplicadas").GetInt32());
        Assert.False(r.Json.GetProperty("arquivoJaImportado").GetBoolean());
        Assert.Equal("extrato dezembro.ofx", r.Json.GetProperty("nomeArquivo").GetString());
        Assert.StartsWith("2026-12-01", r.Json.GetProperty("periodoInicio").GetString());
        Assert.StartsWith("2026-12-10", r.Json.GetProperty("periodoFim").GetString());
        Assert.Equal(1234.56m, r.Json.GetProperty("saldoFinal").GetDecimal());

        var linhas = await loja.LinhasDoExtratoAsync();
        Assert.Equal(3, linhas.Count);
        Assert.All(linhas, l => Assert.Equal("pendente", l.GetProperty("status").GetString()));
        Assert.Contains(linhas, l => l.GetProperty("descricao").GetString() == "ALUGUEL LOJA IMOBILIÁRIA SÃO JOÃO" && l.GetProperty("valor").GetDecimal() == -1200m);

        // nada foi pago, criado nem mudou o saldo
        var lancs = await api.LancamentosDaLojaNoBancoAsync(loja.Id);
        Assert.Equal(("pendente", 1), (lancs.Single().Status, lancs.Count));
        Assert.Equal(500m, await loja.SaldoDaContaAsync(conta));

        var linhasBanco = await api.LinhasDoExtratoNoBancoAsync(loja.Id);
        Assert.All(linhasBanco, l => Assert.Equal((DateTimeKind.Utc, 12), (l.Data.Kind, l.Data.Hour)));
        Assert.Equal(new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc), linhasBanco.First(l => l.Valor == -1200m).Data);
    }

    [FatoIntegracao]
    public async Task Reimportar_o_mesmo_arquivo_nao_duplica_e_avisa_que_ja_foi_importado()
    {
        var (loja, conta) = await CenarioAsync();
        var arquivo = OfxExemplos.Bytes(OfxExemplos.XmlUtf8);
        await loja.ImportarOkAsync(conta, arquivo);

        var segunda = await loja.ImportarOkAsync(conta, arquivo);

        Assert.Equal((2, 0, 2, true), (segunda.Json.GetProperty("qtdLinhas").GetInt32(), segunda.Json.GetProperty("qtdNovas").GetInt32(),
            segunda.Json.GetProperty("qtdDuplicadas").GetInt32(), segunda.Json.GetProperty("arquivoJaImportado").GetBoolean()));
        Assert.Equal(2, (await loja.LinhasDoExtratoAsync()).Count);
        var historico = await loja.Painel.Get($"{RotaExtrato}/importacoes");
        Assert.Equal(2, historico.Json.GetArrayLength());
        Assert.Equal(0, historico.Json[0].GetProperty("qtdNovas").GetInt32());   // a mais nova primeiro
    }

    [FatoIntegracao]
    public async Task Periodo_que_se_sobrepoe_so_traz_as_novas()
    {
        var (loja, conta) = await CenarioAsync();
        await loja.ImportarOkAsync(conta, Ofx(("AAAA0001", "20261201", -10m, "LUZ"), ("AAAA0002", "20261202", -20m, "AGUA")));

        var r = await loja.ImportarOkAsync(conta, Ofx(("AAAA0002", "20261202", -20m, "AGUA"), ("AAAA0003", "20261203", -30m, "GAS"), ("AAAA0001", "20261201", -10m, "LUZ")));

        Assert.Equal((3, 1, 2, false), (r.Json.GetProperty("qtdLinhas").GetInt32(), r.Json.GetProperty("qtdNovas").GetInt32(), r.Json.GetProperty("qtdDuplicadas").GetInt32(), r.Json.GetProperty("arquivoJaImportado").GetBoolean()));
        Assert.Equal(3, (await loja.LinhasDoExtratoAsync()).Count);
    }

    [FatoIntegracao]
    public async Task Banco_sem_FITID_deduplica_pela_chave_derivada_e_mantem_movimentos_identicos_do_mesmo_dia()
    {
        var (loja, conta) = await CenarioAsync();
        var cafe = ((string?)null, "20261201", -5m, "CAFE DA ESQUINA");

        await loja.ImportarOkAsync(conta, Ofx(cafe, cafe, (null, "20261202", -9m, "PADARIA")));
        Assert.Equal(3, (await loja.LinhasDoExtratoAsync()).Count);                       // os dois cafés iguais NÃO viram um

        var r = await loja.ImportarOkAsync(conta, Ofx((null, "20261202", -9m, "padaria"), cafe, cafe, (null, "20261203", -1m, "NOVA")));
        Assert.Equal((4, 1, 3), (r.Json.GetProperty("qtdLinhas").GetInt32(), r.Json.GetProperty("qtdNovas").GetInt32(), r.Json.GetProperty("qtdDuplicadas").GetInt32()));

        var tres = await loja.ImportarOkAsync(conta, Ofx(cafe, cafe, cafe));                // um café a mais no mesmo dia é uma movimentação nova
        Assert.Equal((1, 2), (tres.Json.GetProperty("qtdNovas").GetInt32(), tres.Json.GetProperty("qtdDuplicadas").GetInt32()));
    }

    [FatoIntegracao]
    public async Task Mesma_movimentacao_em_contas_diferentes_nao_e_duplicada()
    {
        var (loja, conta) = await CenarioAsync();
        var outra = await loja.ContaPelaApiAsync("Itaú");
        var arquivo = Ofx(("ZZZZ0001", "20261201", -10m, "LUZ"));

        await loja.ImportarOkAsync(conta, arquivo);
        var r = await loja.ImportarOkAsync(outra, arquivo);

        Assert.Equal(1, r.Json.GetProperty("qtdNovas").GetInt32());
        Assert.False(r.Json.GetProperty("arquivoJaImportado").GetBoolean());
    }

    [FatoIntegracao]
    public async Task Arquivo_invalido_devolve_400_com_mensagem_em_portugues_e_nao_grava_nada()
    {
        var (loja, conta) = await CenarioAsync();

        var quebrado = await loja.ImportarExtratoAsync(conta, OfxExemplos.Bytes(OfxExemplos.Quebrado));
        Assert.Equal((400, "A movimentação 1 do arquivo está com a data inválida."), (quebrado.Codigo, quebrado.Erro));

        var naoOfx = await loja.ImportarExtratoAsync(conta, OfxExemplos.Bytes(OfxExemplos.NaoEOfx));
        Assert.Equal(400, naoOfx.Codigo);
        Assert.Equal(ExtratoPlanilhaParser.ErroSemColunas, naoOfx.Erro);

        var enorme = await loja.ImportarExtratoAsync(conta, new byte[2 * 1024 * 1024 + 1]);
        Assert.Equal(400, enorme.Codigo);
        Assert.Contains("grande demais", enorme.Erro);

        var vazio = await loja.ImportarExtratoAsync(conta, []);
        Assert.Equal((400, "Escolha o arquivo do extrato (OFX, CSV ou Excel)."), (vazio.Codigo, vazio.Erro));

        var semArquivo = await loja.Painel.PostArquivoBytes($"{RotaExtrato}/importar", "outro", "x.ofx", [1], ("contaBancariaId", conta.ToString()));
        Assert.Equal(400, semArquivo.Codigo);

        Assert.Empty(await loja.LinhasDoExtratoAsync());
        Assert.Equal(0, (await loja.Painel.Get($"{RotaExtrato}/importacoes")).Json.GetArrayLength());
    }

    // ── CSV e XLSX (extrato do app do banco) ─────────────────────────────────

    [FatoIntegracao]
    public async Task Importa_CSV_do_Santander_e_o_mesmo_extrato_em_XLSX_nao_duplica()
    {
        var (loja, conta) = await CenarioAsync();

        var csv = await loja.ImportarOkAsync(conta, ExtratosExemplos.Bytes(ExtratosExemplos.SantanderCsv), "extrato_08-12-2026_a_14-12-2026.csv");

        Assert.Equal((9, 9, 0), (csv.Json.GetProperty("qtdLinhas").GetInt32(), csv.Json.GetProperty("qtdNovas").GetInt32(), csv.Json.GetProperty("qtdDuplicadas").GetInt32()));
        Assert.StartsWith("2026-12-08", csv.Json.GetProperty("periodoInicio").GetString());
        Assert.StartsWith("2026-12-14", csv.Json.GetProperty("periodoFim").GetString());
        var linhas = await loja.LinhasDoExtratoAsync();
        Assert.Equal(9, linhas.Count);
        Assert.Contains(linhas, l => l.GetProperty("descricao").GetString() == "Pix enviado - Loja Exemplo Ltda" && l.GetProperty("valor").GetDecimal() == -187.47m);
        Assert.Contains(linhas, l => l.GetProperty("valor").GetDecimal() == 1636.94m);
        Assert.All(linhas, l => Assert.Equal("pendente", l.GetProperty("status").GetString()));
        Assert.Empty(await api.LancamentosDaLojaNoBancoAsync(loja.Id));

        var xlsx = await loja.ImportarOkAsync(conta, ExtratosExemplos.Bytes(ExtratosExemplos.SantanderXlsx), "extrato.xlsx");
        Assert.Equal((9, 0, 9, false), (xlsx.Json.GetProperty("qtdLinhas").GetInt32(), xlsx.Json.GetProperty("qtdNovas").GetInt32(),
            xlsx.Json.GetProperty("qtdDuplicadas").GetInt32(), xlsx.Json.GetProperty("arquivoJaImportado").GetBoolean()));
        Assert.Equal(9, (await loja.LinhasDoExtratoAsync()).Count);

        var denovo = await loja.ImportarOkAsync(conta, ExtratosExemplos.Bytes(ExtratosExemplos.SantanderCsv));
        Assert.True(denovo.Json.GetProperty("arquivoJaImportado").GetBoolean());
        Assert.Equal(0, denovo.Json.GetProperty("qtdNovas").GetInt32());
    }

    [FatoIntegracao]
    public async Task Periodo_de_CSV_que_se_sobrepoe_so_traz_as_novas_e_o_pagamento_pode_ser_confirmado()
    {
        var (loja, conta) = await CenarioAsync(1000m);
        var aluguel = await loja.AvulsoPelaApiAsync(conta, "pagar", "Fornecedor Teste", 1234.56m, "2026-12-08");
        await loja.ImportarOkAsync(conta, ExtratosExemplos.Bytes(ExtratosExemplos.SantanderXlsx));

        var maisUm = ExtratosExemplos.Csv("Data;Descrição;Valor;Saldo\n15/12/2026;\"Pix recebido\nCliente Novo\";50,00;10,00\n10/12/2026;\"Ted recebida\nBanco Exemplo sa\";1636,94;1,00\n");
        var r = await loja.ImportarOkAsync(conta, maisUm, "outro.csv");
        Assert.Equal((2, 1, 1), (r.Json.GetProperty("qtdLinhas").GetInt32(), r.Json.GetProperty("qtdNovas").GetInt32(), r.Json.GetProperty("qtdDuplicadas").GetInt32()));

        var linha = await loja.LinhaPorDescricaoAsync("Fornecedor Teste");
        Assert.Equal(aluguel, linha.GetProperty("sugestao").GetProperty("candidatos")[0].GetProperty("lancamentoId").GetGuid());
        Assert.Equal(200, (await loja.Conciliar(linha.GetProperty("id").GetGuid(), aluguel)).Codigo);
        Assert.Equal(Utc(2026, 12, 8), (await api.LancamentoFinanceiroNoBancoAsync(aluguel)).PagoEm);
        Assert.Equal(1000m - 1234.56m, await loja.SaldoDaContaAsync(conta));
    }

    [FatoIntegracao]
    public async Task CSV_e_XLSX_invalidos_devolvem_400_com_mensagem_e_nao_gravam_nada()
    {
        var (loja, conta) = await CenarioAsync();

        var semColunas = await loja.ImportarExtratoAsync(conta, ExtratosExemplos.Csv("a;b;c\n1;2;3\n"), "x.csv");
        Assert.Equal((400, ExtratoPlanilhaParser.ErroSemColunas), (semColunas.Codigo, semColunas.Erro));

        var valorRuim = await loja.ImportarExtratoAsync(conta, ExtratosExemplos.Csv("Data;Descrição;Valor\n01/12/2026;A;dez\n"), "x.csv");
        Assert.Equal((400, "A linha 2 do arquivo está com o valor inválido."), (valorRuim.Codigo, valorRuim.Erro));

        var xlsxRuim = await loja.ImportarExtratoAsync(conta, [0x50, 0x4B, 0x03, 0x04, 1, 2, 3, 4, 5, 6, 7, 8], "x.xlsx");
        Assert.Equal(400, xlsxRuim.Codigo);
        Assert.Contains("Excel", xlsxRuim.Erro);

        var pdf = await loja.ImportarExtratoAsync(conta, System.Text.Encoding.ASCII.GetBytes("%PDF-1.4 abc"), "x.pdf");
        Assert.Equal((400, ExtratoPlanilhaParser.ErroFormatoDesconhecido), (pdf.Codigo, pdf.Erro));

        Assert.Empty(await loja.LinhasDoExtratoAsync());
    }

    [FatoIntegracao]
    public async Task Mais_de_5000_movimentacoes_e_recusado()
    {
        var (loja, conta) = await CenarioAsync();
        var muitas = Ofx(Enumerable.Range(1, 5001).Select(i => ((string?)$"M{i:D7}", "20261201", -1m, "X")).ToArray());

        var r = await loja.ImportarExtratoAsync(conta, muitas);

        Assert.Equal(400, r.Codigo);
        Assert.Contains("demais (máximo de 5000)", r.Erro);
    }

    [FatoIntegracao]
    public async Task Conta_de_outra_loja_inexistente_ou_usuario_sem_loja_nao_importa()
    {
        var (loja, conta) = await CenarioAsync();
        var (outraLoja, contaDela) = await CenarioAsync();
        var arquivo = Ofx(("AAAA0001", "20261201", -10m, "LUZ"));

        Assert.Equal((400, "Escolha a conta bancária do extrato."), await Erro(loja.ImportarExtratoAsync(contaDela, arquivo)));
        Assert.Equal((400, "Escolha a conta bancária do extrato."), await Erro(loja.ImportarExtratoAsync(Guid.NewGuid(), arquivo)));
        Assert.Empty(await api.LinhasDoExtratoNoBancoAsync(outraLoja.Id));

        await api.SemVinculoAsync(loja);
        Assert.Equal((400, "Loja não encontrada."), await Erro(loja.ImportarExtratoAsync(conta, arquivo)));
    }

    private static async Task<(int, string)> Erro(Task<Resposta> r) { var x = await r; return (x.Codigo, x.Erro); }

    // ── Sugestão + confirmar + saldo + desfazer ──────────────────────────────

    [FatoIntegracao]
    public async Task Sugere_confirma_atualiza_saldo_e_lancamento_e_desfazer_volta_tudo()
    {
        var (loja, conta) = await CenarioAsync(1000m);
        var aluguel = await loja.AvulsoPelaApiAsync(conta, "pagar", "Aluguel da loja", 1200m, "2026-12-02");
        await loja.ImportarOkAsync(conta, OfxExemplos.Bytes(OfxExemplos.SgmlLatin1));

        var linha = await loja.LinhaPorDescricaoAsync("ALUGUEL");
        var sugestao = linha.GetProperty("sugestao");
        var candidato = Assert.Single(sugestao.GetProperty("candidatos").EnumerateArray());
        Assert.Equal(aluguel, candidato.GetProperty("lancamentoId").GetGuid());
        Assert.Equal("mesmo valor, vence 1 dia antes, descrição parecida", candidato.GetProperty("motivo").GetString());
        Assert.Equal("Aluguel da loja", candidato.GetProperty("descricao").GetString());
        Assert.False(sugestao.GetProperty("ambigua").GetBoolean());
        Assert.Equal(1000m, await loja.SaldoDaContaAsync(conta));                          // sugerir não mexe em nada
        Assert.Equal("pendente", (await api.LancamentoFinanceiroNoBancoAsync(aluguel)).Status);

        var linhaId = linha.GetProperty("id").GetGuid();
        var ok = await loja.Conciliar(linhaId, aluguel);

        Assert.Equal(200, ok.Codigo);
        var l = await api.LancamentoFinanceiroNoBancoAsync(aluguel);
        Assert.Equal(("pago", Utc(2026, 12, 3), conta, 1200m, false), (l.Status, l.PagoEm, l.ContaBancariaId, l.Valor, l.NaoAfetaSaldo));
        Assert.Equal(-200m, await loja.SaldoDaContaAsync(conta));                          // 1000 - 1200
        var depois = await loja.LinhaPorDescricaoAsync("ALUGUEL");
        Assert.Equal(("conciliada", "pagou", aluguel), (depois.GetProperty("status").GetString(), depois.GetProperty("decisao").GetString(), depois.GetProperty("lancamentoId").GetGuid()));
        Assert.Equal("Aluguel da loja", depois.GetProperty("lancamento").GetProperty("descricao").GetString());
        Assert.Equal(JsonValueKind.Null, depois.GetProperty("sugestao").ValueKind);
        Assert.Equal("Dono", depois.GetProperty("decididoPorNome").GetString());

        // não dá para confirmar de novo
        Assert.Equal(400, (await loja.Conciliar(linhaId, aluguel)).Codigo);

        var desfeito = await loja.Painel.Post($"{RotaExtrato}/linhas/{linhaId}/desfazer");
        Assert.Equal(200, desfeito.Codigo);
        var reaberto = await api.LancamentoFinanceiroNoBancoAsync(aluguel);
        Assert.Equal(("pendente", null, conta), (reaberto.Status, reaberto.PagoEm, reaberto.ContaBancariaId));
        Assert.Equal(1000m, await loja.SaldoDaContaAsync(conta));
        Assert.Equal("pendente", (await loja.LinhaPorDescricaoAsync("ALUGUEL")).GetProperty("status").GetString());
    }

    [FatoIntegracao]
    public async Task Entrada_recebe_a_conta_a_receber_e_o_saldo_sobe()
    {
        var (loja, conta) = await CenarioAsync(0m);
        var venda = await loja.AvulsoPelaApiAsync(conta, "receber", "Maria da Conceição", 350.75m, "2026-12-05");
        await loja.ImportarOkAsync(conta, OfxExemplos.Bytes(OfxExemplos.SgmlLatin1));
        var linha = await loja.LinhaPorDescricaoAsync("MARIA");

        Assert.Equal(venda, linha.GetProperty("sugestao").GetProperty("candidatos")[0].GetProperty("lancamentoId").GetGuid());
        Assert.Equal(200, (await loja.Conciliar(linha.GetProperty("id").GetGuid(), venda)).Codigo);

        Assert.Equal(350.75m, await loja.SaldoDaContaAsync(conta));
        Assert.Equal(Utc(2026, 12, 4), (await api.LancamentoFinanceiroNoBancoAsync(venda)).PagoEm);
    }

    [FatoIntegracao]
    public async Task Confirmar_move_o_lancamento_para_a_conta_do_extrato_e_desfazer_devolve_a_conta_de_antes()
    {
        var (loja, conta) = await CenarioAsync(100m);
        var outra = await loja.ContaPelaApiAsync("Caixa", 100m);
        var luz = await loja.AvulsoPelaApiAsync(outra, "pagar", "Conta de luz", 80m, "2026-12-09");
        await loja.ImportarOkAsync(conta, Ofx(("LUZ00001", "20261209", -80m, "ENERGISA LUZ")));
        var linhaId = (await loja.LinhaPorDescricaoAsync("ENERGISA")).GetProperty("id").GetGuid();

        // outra conta não é sugerida automaticamente, mas aparece na busca "Outra conta…" e o usuário pode escolher
        Assert.Empty((await loja.LinhaPorDescricaoAsync("ENERGISA")).GetProperty("sugestao").GetProperty("candidatos").EnumerateArray());
        var busca = await loja.Painel.Get($"{RotaExtrato}/linhas/{linhaId}/lancamentos");
        Assert.Equal(luz, busca.Json[0].GetProperty("id").GetGuid());
        Assert.Equal("Caixa", busca.Json[0].GetProperty("contaNome").GetString());

        Assert.Equal(200, (await loja.Conciliar(linhaId, luz)).Codigo);
        Assert.Equal(conta, (await api.LancamentoFinanceiroNoBancoAsync(luz)).ContaBancariaId);
        Assert.Equal((20m, 100m), (await loja.SaldoDaContaAsync(conta), await loja.SaldoDaContaAsync(outra)));

        Assert.Equal(200, (await loja.Painel.Post($"{RotaExtrato}/linhas/{linhaId}/desfazer")).Codigo);
        Assert.Equal(outra, (await api.LancamentoFinanceiroNoBancoAsync(luz)).ContaBancariaId);
        Assert.Equal((100m, 100m), (await loja.SaldoDaContaAsync(conta), await loja.SaldoDaContaAsync(outra)));
    }

    [FatoIntegracao]
    public async Task Confirmar_recusa_lancamento_errado_com_mensagem_e_nao_altera_nada()
    {
        var (loja, conta) = await CenarioAsync(0m);
        await loja.ImportarOkAsync(conta, Ofx(("RRRR0001", "20261205", -100m, "FORNECEDOR"), ("RRRR0002", "20261205", 100m, "CLIENTE")));
        var saida = (await loja.LinhaPorDescricaoAsync("FORNECEDOR")).GetProperty("id").GetGuid();
        var entrada = (await loja.LinhaPorDescricaoAsync("CLIENTE")).GetProperty("id").GetGuid();

        var receber = await loja.AvulsoPelaApiAsync(conta, "receber", "Venda", 100m, "2026-12-05");
        var pago = await loja.AvulsoPelaApiAsync(conta, "pagar", "Já pago", 100m, "2026-12-05", jaPago: true);
        var muitoDiferente = await loja.AvulsoPelaApiAsync(conta, "pagar", "Outro valor", 150m, "2026-12-05");
        var cartao = await api.NoBancoAsync(async db =>
        {
            var c = new LojaApi.Models.CartaoCredito { LojaId = loja.Id, Nome = "Visa", ContaBancariaId = conta };
            db.CartoesCredito.Add(c);
            var l = new LojaApi.Models.LancamentoFinanceiro { LojaId = loja.Id, ContaBancariaId = conta, Tipo = "pagar", Descricao = "Parcela de cartão", Valor = 100m, Vencimento = Utc(2026, 12, 5), CartaoOrigemId = c.Id };
            db.LancamentosFinanceiros.Add(l);
            await db.SaveChangesAsync();
            return l.Id;
        });

        Assert.Contains("só pode pagar uma conta a pagar", (await loja.Conciliar(saida, receber)).Erro);
        Assert.Contains("não está mais pendente", (await loja.Conciliar(saida, pago)).Erro);
        Assert.Contains("bem diferente do valor do extrato", (await loja.Conciliar(saida, muitoDiferente)).Erro);
        Assert.Contains("cartão de crédito", (await loja.Conciliar(saida, cartao)).Erro);
        Assert.Contains("só pode receber uma conta a receber", (await loja.Conciliar(entrada, muitoDiferente)).Erro);
        Assert.Equal(400, (await loja.Conciliar(saida, Guid.NewGuid())).Codigo);
        Assert.Equal(404, (await loja.Conciliar(Guid.NewGuid(), receber)).Codigo);

        Assert.Equal("pendente", (await api.LancamentoFinanceiroNoBancoAsync(receber)).Status);
        Assert.Equal("pendente", (await api.LancamentoFinanceiroNoBancoAsync(muitoDiferente)).Status);
        Assert.All(await api.LinhasDoExtratoNoBancoAsync(loja.Id), l => Assert.Equal("pendente", l.Status));
        Assert.Equal(0m, await loja.SaldoDaContaAsync(conta) + 100m);   // só o "Já pago" (-100) mexeu no saldo
    }

    [FatoIntegracao]
    public async Task Valor_um_pouco_diferente_e_aceito_como_sugestao_fraca_e_o_lancamento_mantem_o_valor()
    {
        var (loja, conta) = await CenarioAsync(0m);
        var lanc = await loja.AvulsoPelaApiAsync(conta, "pagar", "Internet", 99.50m, "2026-12-05");
        await loja.ImportarOkAsync(conta, Ofx(("VVVV0001", "20261205", -100m, "OPERADORA NET")));
        var linha = await loja.LinhaPorDescricaoAsync("OPERADORA");

        var c = linha.GetProperty("sugestao").GetProperty("candidatos")[0];
        Assert.True(c.GetProperty("valorDiferente").GetBoolean());
        Assert.StartsWith("valor diferente (R$ 0,50 a menos no lançamento)", c.GetProperty("motivo").GetString());

        Assert.Equal(200, (await loja.Conciliar(linha.GetProperty("id").GetGuid(), lanc)).Codigo);
        Assert.Equal(99.50m, (await api.LancamentoFinanceiroNoBancoAsync(lanc)).Valor);
    }

    // ── Lote ─────────────────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Lote_com_falha_parcial_confirma_as_validas_e_relata_cada_falha()
    {
        var (loja, conta) = await CenarioAsync(1000m);
        await loja.ImportarOkAsync(conta, Ofx(("LOTE0001", "20261201", -10m, "LUZ"), ("LOTE0002", "20261202", -20m, "AGUA"),
            ("LOTE0003", "20261203", -30m, "GAS"), ("LOTE0004", "20261204", -40m, "NET")));
        var luz = await loja.AvulsoPelaApiAsync(conta, "pagar", "Luz", 10m, "2026-12-01");
        var agua = await loja.AvulsoPelaApiAsync(conta, "pagar", "Água", 20m, "2026-12-02");
        var recebimento = await loja.AvulsoPelaApiAsync(conta, "receber", "Venda", 30m, "2026-12-03");
        async Task<Guid> Id(string t) => (await loja.LinhaPorDescricaoAsync(t)).GetProperty("id").GetGuid();
        var (idLuz, idAgua, idGas, idNet) = (await Id("LUZ"), await Id("AGUA"), await Id("GAS"), await Id("NET"));

        var r = await loja.Painel.Post($"{RotaExtrato}/linhas/conciliar-lote", new
        {
            itens = new object[]
            {
                new { linhaId = idLuz, lancamentoId = luz },
                new { linhaId = idAgua, lancamentoId = agua },
                new { linhaId = idGas, lancamentoId = recebimento },   // tipo errado
                new { linhaId = idNet, lancamentoId = luz },           // já usado pela primeira da seleção
                new { linhaId = Guid.NewGuid(), lancamentoId = agua }, // linha que não existe
            },
        });

        Assert.Equal(200, r.Codigo);
        Assert.Equal((2, 3), (r.Json.GetProperty("conciliadas").GetInt32(), r.Json.GetProperty("falhas").GetInt32()));
        var res = r.Json.GetProperty("resultados").EnumerateArray().ToList();
        Assert.Equal([true, true, false, false, false], res.Select(x => x.GetProperty("ok").GetBoolean()));
        Assert.Contains("só pode pagar uma conta a pagar", res[2].GetProperty("erro").GetString());
        Assert.Contains("não está mais pendente", res[3].GetProperty("erro").GetString());
        Assert.Equal("Linha do extrato não encontrada.", res[4].GetProperty("erro").GetString());

        Assert.Equal(970m, await loja.SaldoDaContaAsync(conta));                           // só luz (10) e água (20)
        Assert.Equal(["conciliada", "conciliada", "pendente", "pendente"], (await api.LinhasDoExtratoNoBancoAsync(loja.Id)).Select(l => l.Status));
        Assert.Equal("pendente", (await api.LancamentoFinanceiroNoBancoAsync(recebimento)).Status);
    }

    [FatoIntegracao]
    public async Task Lote_vazio_ou_grande_demais_e_recusado()
    {
        var (loja, _) = await CenarioAsync();
        Assert.Equal((400, "Selecione ao menos uma linha."), await Erro(loja.Painel.Post($"{RotaExtrato}/linhas/conciliar-lote", new { itens = new object[0] })));
        Assert.Equal(400, (await loja.Painel.Post($"{RotaExtrato}/linhas/conciliar-lote", new { })).Codigo);
        var muitos = Enumerable.Range(0, 201).Select(_ => new { linhaId = Guid.NewGuid(), lancamentoId = Guid.NewGuid() }).ToArray();
        Assert.Contains("no máximo 200", (await loja.Painel.Post($"{RotaExtrato}/linhas/conciliar-lote", new { itens = muitos })).Erro);
    }

    // ── Criar lançamento ─────────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Criar_lancamento_ja_pago_na_conta_com_a_categoria_e_desfazer_remove()
    {
        var (loja, conta) = await CenarioAsync(100m);
        var despesa = await api.CategoriaNoBancoAsync(loja.Id, "Tarifas", "pagar");
        await loja.ImportarOkAsync(conta, Ofx(("CRIA0001", "20261207", -12.34m, "TARIFA PACOTE SERVICOS")));
        var linhaId = (await loja.LinhaPorDescricaoAsync("TARIFA")).GetProperty("id").GetGuid();

        var r = await loja.Painel.Post($"{RotaExtrato}/linhas/{linhaId}/criar-lancamento", new { categoriaId = despesa });

        Assert.Equal(200, r.Codigo);
        var criado = await api.LancamentoFinanceiroNoBancoAsync(r.Json.GetProperty("lancamentoId").GetGuid());
        Assert.Equal((loja.Id, conta, "pagar", "avulsa", "TARIFA PACOTE SERVICOS", despesa, 12.34m, "pago"),
            (criado.LojaId, criado.ContaBancariaId, criado.Tipo, criado.Modo, criado.Descricao, criado.CategoriaId, criado.Valor, criado.Status));
        Assert.Equal((Utc(2026, 12, 7), Utc(2026, 12, 7)), (criado.PagoEm, criado.Vencimento));
        Assert.Equal(87.66m, await loja.SaldoDaContaAsync(conta));
        var linha = await loja.LinhaPorDescricaoAsync("TARIFA");
        Assert.Equal(("criada", "criou", criado.Id), (linha.GetProperty("status").GetString(), linha.GetProperty("decisao").GetString(), linha.GetProperty("lancamentoId").GetGuid()));

        Assert.Equal(200, (await loja.Painel.Post($"{RotaExtrato}/linhas/{linhaId}/desfazer")).Codigo);
        Assert.Empty(await api.LancamentosDaLojaNoBancoAsync(loja.Id));
        Assert.Equal(100m, await loja.SaldoDaContaAsync(conta));
        Assert.Equal("pendente", (await loja.LinhaPorDescricaoAsync("TARIFA")).GetProperty("status").GetString());
    }

    [FatoIntegracao]
    public async Task Criar_lancamento_com_a_data_real_quando_o_banco_lancou_em_outro_dia_e_desfazer_funciona()
    {
        var (loja, conta) = await CenarioAsync(100m);
        // débito feito no sábado 12/12 que o banco lançou na segunda 14/12
        await loja.ImportarOkAsync(conta, Ofx(("DATA0001", "20261214", -30m, "COMPRA NO DEBITO")));
        var linhaId = (await loja.LinhaPorDescricaoAsync("COMPRA NO DEBITO")).GetProperty("id").GetGuid();
        var url = $"{RotaExtrato}/linhas/{linhaId}/criar-lancamento";

        Assert.Equal((400, "Data inválida: use uma data de 2000 em diante e que não seja futura."), await Erro(loja.Painel.Post(url, new { data = "1999-01-01" })));
        Assert.Equal((400, "Data inválida: use uma data de 2000 em diante e que não seja futura."), await Erro(loja.Painel.Post(url, new { data = DateTime.UtcNow.AddDays(30).ToString("yyyy-MM-dd") })));
        Assert.Equal("pendente", (await loja.LinhaPorDescricaoAsync("COMPRA NO DEBITO")).GetProperty("status").GetString());

        var r = await loja.Painel.Post(url, new { data = "2026-12-12" });

        Assert.Equal(200, r.Codigo);
        var criado = await api.LancamentoFinanceiroNoBancoAsync(r.Json.GetProperty("lancamentoId").GetGuid());
        Assert.Equal((Utc(2026, 12, 12), Utc(2026, 12, 12)), (criado.PagoEm, criado.Vencimento));
        Assert.Equal(70m, await loja.SaldoDaContaAsync(conta));

        // o desfazer reconhece a data informada (não acha que mexeram no lançamento)
        Assert.Equal(200, (await loja.Painel.Post($"{RotaExtrato}/linhas/{linhaId}/desfazer")).Codigo);
        Assert.Empty(await api.LancamentosDaLojaNoBancoAsync(loja.Id));
        Assert.Equal(100m, await loja.SaldoDaContaAsync(conta));

        // sem data: continua valendo o dia da linha
        var semData = await loja.Painel.Post(url, new { });
        var padrao = await api.LancamentoFinanceiroNoBancoAsync(semData.Json.GetProperty("lancamentoId").GetGuid());
        Assert.Equal(Utc(2026, 12, 14), padrao.PagoEm);
    }

    // Data informada ao criar o lançamento: passada, hoje e "ontem em UTC" (23h30 em UTC-4) valem; amanhã em UTC ainda passa (tolerância); depois disso é futuro
    [TeoriaIntegracao]
    [InlineData(-40, 200)]
    [InlineData(-1, 200)]
    [InlineData(0, 200)]
    [InlineData(1, 200)]
    [InlineData(2, 400)]
    [InlineData(40, 400)]
    public async Task Criar_lancamento_com_data_informada_aceita_ate_amanha_em_utc_e_grava_o_PagoEm_ao_meio_dia(int dias, int esperado)
    {
        var (loja, conta) = await CenarioAsync(100m);
        await loja.ImportarOkAsync(conta, Ofx(("LIMI0001", "20261214", -30m, "COMPRA LIMITE")));
        var linhaId = (await loja.LinhaPorDescricaoAsync("COMPRA LIMITE")).GetProperty("id").GetGuid();
        var dia = DateTime.UtcNow.Date.AddDays(dias);

        var r = await loja.Painel.Post($"{RotaExtrato}/linhas/{linhaId}/criar-lancamento", new { data = dia.ToString("yyyy-MM-dd") });

        Assert.Equal(esperado, r.Codigo);
        if (esperado == 200)
        {
            var criado = await api.LancamentoFinanceiroNoBancoAsync(r.Json.GetProperty("lancamentoId").GetGuid());
            var meioDia = new DateTime(dia.Year, dia.Month, dia.Day, 12, 0, 0, DateTimeKind.Utc);
            Assert.Equal((meioDia, meioDia), (criado.PagoEm, criado.Vencimento));
        }
        else Assert.Equal("pendente", (await loja.LinhaPorDescricaoAsync("COMPRA LIMITE")).GetProperty("status").GetString());
    }

    [FatoIntegracao]
    public async Task Criar_lancamento_de_entrada_usa_receber_descricao_digitada_e_valida_a_categoria()
    {
        var (loja, conta) = await CenarioAsync(0m);
        var receita = await api.CategoriaNoBancoAsync(loja.Id, "Vendas", "receber");
        var despesa = await api.CategoriaNoBancoAsync(loja.Id, "Aluguel", "pagar");
        var outraLoja = await api.NovaLojaAsync();
        var categoriaDeOutra = await api.CategoriaNoBancoAsync(outraLoja.Id, "Alheia");
        await loja.ImportarOkAsync(conta, Ofx(("ENTR0001", "20261207", 500m, "PIX RECEBIDO")));
        var linhaId = (await loja.LinhaPorDescricaoAsync("PIX")).GetProperty("id").GetGuid();
        var url = $"{RotaExtrato}/linhas/{linhaId}/criar-lancamento";

        Assert.Equal((400, "Escolha uma categoria de receita para esta entrada."), await Erro(loja.Painel.Post(url, new { categoriaId = despesa })));
        Assert.Equal((400, "Categoria não encontrada."), await Erro(loja.Painel.Post(url, new { categoriaId = categoriaDeOutra })));
        Assert.Equal((400, "Categoria não encontrada."), await Erro(loja.Painel.Post(url, new { categoriaId = Guid.NewGuid() })));
        Assert.Empty(await api.LancamentosDaLojaNoBancoAsync(loja.Id));

        var r = await loja.Painel.Post(url, new { categoriaId = receita, descricao = "  Venda balcão  " });
        Assert.Equal(200, r.Codigo);
        var criado = await api.LancamentoFinanceiroNoBancoAsync(r.Json.GetProperty("lancamentoId").GetGuid());
        Assert.Equal(("receber", "Venda balcão", 500m), (criado.Tipo, criado.Descricao, criado.Valor));
        Assert.Equal(500m, await loja.SaldoDaContaAsync(conta));
        Assert.Equal(400, (await loja.Painel.Post(url, new { })).Codigo);   // já decidida
    }

    [FatoIntegracao]
    public async Task Criar_lancamento_sem_categoria_e_linha_de_valor_zero_nao_cria()
    {
        var (loja, conta) = await CenarioAsync(0m);
        await loja.ImportarOkAsync(conta, Ofx(("ZERO0001", "20261207", 0m, "AJUSTE ZERO"), ("SEMC0001", "20261207", -1m, "TAXA")));

        var zero = (await loja.LinhaPorDescricaoAsync("ZERO")).GetProperty("id").GetGuid();
        Assert.Equal((400, "Esta linha tem valor zero e não pode virar lançamento."), await Erro(loja.Painel.Post($"{RotaExtrato}/linhas/{zero}/criar-lancamento", new { })));

        var taxa = (await loja.LinhaPorDescricaoAsync("TAXA")).GetProperty("id").GetGuid();
        Assert.Equal(200, (await loja.Painel.Post($"{RotaExtrato}/linhas/{taxa}/criar-lancamento", new { })).Codigo);
        Assert.Null((await api.LancamentosDaLojaNoBancoAsync(loja.Id)).Single().CategoriaId);
    }

    // ── Desfazer: o que mudou depois não se perde ────────────────────────────

    [FatoIntegracao]
    public async Task Desfazer_recusa_quando_o_lancamento_foi_alterado_depois_da_decisao()
    {
        var (loja, conta) = await CenarioAsync(0m);
        var pago = await loja.AvulsoPelaApiAsync(conta, "pagar", "Aluguel", 100m, "2026-12-05");
        await loja.ImportarOkAsync(conta, Ofx(("ALT00001", "20261205", -100m, "ALUGUEL"), ("ALT00002", "20261206", -7m, "TARIFA")));
        var idAluguel = (await loja.LinhaPorDescricaoAsync("ALUGUEL")).GetProperty("id").GetGuid();
        var idTarifa = (await loja.LinhaPorDescricaoAsync("TARIFA")).GetProperty("id").GetGuid();
        await loja.Conciliar(idAluguel, pago);
        var criado = (await loja.Painel.Post($"{RotaExtrato}/linhas/{idTarifa}/criar-lancamento", new { })).Json.GetProperty("lancamentoId").GetGuid();

        // o usuário edita os dois lançamentos no Financeiro
        Assert.Equal(200, (await loja.Painel.Put($"{Rota}/lancamentos/{pago}?modo=unica", new { descricao = "Aluguel (ajustado)", categoriaId = (Guid?)null, contaBancariaId = conta, valor = 100m, vencimento = "2026-12-05", observacao = (string?)null })).Codigo);
        Assert.Equal(200, (await loja.Painel.Put($"{Rota}/lancamentos/{criado}?modo=unica", new { descricao = "Tarifa", categoriaId = (Guid?)null, contaBancariaId = conta, valor = 8m, vencimento = "2026-12-06", observacao = (string?)null })).Codigo);

        var r1 = await loja.Painel.Post($"{RotaExtrato}/linhas/{idAluguel}/desfazer");
        var r2 = await loja.Painel.Post($"{RotaExtrato}/linhas/{idTarifa}/desfazer");

        Assert.Equal(409, r1.Codigo);
        Assert.Contains("foi alterado depois da conciliação", r1.Erro);
        Assert.Equal(409, r2.Codigo);
        Assert.Equal("pago", (await api.LancamentoFinanceiroNoBancoAsync(pago)).Status);
        Assert.NotNull(await api.NoBancoAsync(db => db.LancamentosFinanceiros.FirstOrDefaultAsync(l => l.Id == criado)));
        Assert.All(await loja.LinhasDoExtratoAsync(), l => Assert.NotEqual("pendente", l.GetProperty("status").GetString()));
    }

    [FatoIntegracao]
    public async Task Desfazer_recusa_se_o_lancamento_voltou_a_pendente_ou_mudou_de_valor_e_aceita_se_foi_excluido()
    {
        var (loja, conta) = await CenarioAsync(0m);
        var lanc = await loja.AvulsoPelaApiAsync(conta, "pagar", "Aluguel", 100m, "2026-12-05");
        await loja.ImportarOkAsync(conta, Ofx(("ALT00001", "20261205", -100m, "ALUGUEL"), ("ALT00002", "20261206", -7m, "TARIFA")));
        var idAluguel = (await loja.LinhaPorDescricaoAsync("ALUGUEL")).GetProperty("id").GetGuid();
        var idTarifa = (await loja.LinhaPorDescricaoAsync("TARIFA")).GetProperty("id").GetGuid();
        await loja.Conciliar(idAluguel, lanc);
        var criado = (await loja.Painel.Post($"{RotaExtrato}/linhas/{idTarifa}/criar-lancamento", new { })).Json.GetProperty("lancamentoId").GetGuid();

        // o usuário reabre o aluguel pelo botão do Financeiro: desfazer não pode "reabrir" de novo nem trocar a conta
        await loja.Painel.Post($"{Rota}/lancamentos/{lanc}/pagamento", new { pago = false });
        Assert.Equal(409, (await loja.Painel.Post($"{RotaExtrato}/linhas/{idAluguel}/desfazer")).Codigo);

        // o usuário excluiu o lançamento criado: não há o que reverter, a linha só volta a pendente
        Assert.Equal(200, (await loja.Painel.Delete($"{Rota}/lancamentos/{criado}")).Codigo);
        Assert.Equal(200, (await loja.Painel.Post($"{RotaExtrato}/linhas/{idTarifa}/desfazer")).Codigo);
        Assert.Equal("pendente", (await loja.LinhaPorDescricaoAsync("TARIFA")).GetProperty("status").GetString());
    }

    // ── Já lançado / ignorar ─────────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Ja_lancado_e_avisado_e_so_liga_a_linha_sem_mexer_no_saldo()
    {
        var (loja, conta) = await CenarioAsync(1000m);
        var pago = await loja.AvulsoPelaApiAsync(conta, "pagar", "Fornecedor Silva", 250m, "2026-12-08", jaPago: true);   // pago "hoje" na hora do teste
        await api.NoBancoAsync(async db =>
        {
            var l = await db.LancamentosFinanceiros.FirstAsync(x => x.Id == pago);
            l.PagoEm = Utc(2026, 12, 8);
            await db.SaveChangesAsync();
        });
        await loja.ImportarOkAsync(conta, Ofx(("JALA0001", "20261209", -250m, "PIX SILVA")));
        var linha = await loja.LinhaPorDescricaoAsync("SILVA");
        var linhaId = linha.GetProperty("id").GetGuid();

        var aviso = linha.GetProperty("sugestao").GetProperty("jaLancado");
        Assert.Equal(pago, aviso.GetProperty("lancamentoId").GetGuid());
        Assert.Equal("já existe um lançamento pago do mesmo valor, 1 dia antes", aviso.GetProperty("motivo").GetString());
        Assert.Empty(linha.GetProperty("sugestao").GetProperty("candidatos").EnumerateArray());
        var saldoAntes = await loja.SaldoDaContaAsync(conta);

        var r = await loja.Painel.Post($"{RotaExtrato}/linhas/{linhaId}/ja-lancado", new { lancamentoId = pago });

        Assert.Equal(200, r.Codigo);
        Assert.Equal(saldoAntes, await loja.SaldoDaContaAsync(conta));
        var depois = await loja.LinhaPorDescricaoAsync("SILVA");
        Assert.Equal(("conciliada", "ja_lancado", pago), (depois.GetProperty("status").GetString(), depois.GetProperty("decisao").GetString(), depois.GetProperty("lancamentoId").GetGuid()));
        var lanc = await api.LancamentoFinanceiroNoBancoAsync(pago);
        Assert.Equal(("pago", Utc(2026, 12, 8)), (lanc.Status, lanc.PagoEm));

        // o mesmo lançamento não "cobre" duas linhas do extrato
        await loja.ImportarOkAsync(conta, Ofx(("JALA0002", "20261209", -250m, "PIX SILVA DE NOVO")));
        var outra = await loja.LinhaPorDescricaoAsync("DE NOVO");
        Assert.Equal(JsonValueKind.Null, outra.GetProperty("sugestao").GetProperty("jaLancado").ValueKind);
        var duplo = await loja.Painel.Post($"{RotaExtrato}/linhas/{outra.GetProperty("id").GetGuid()}/ja-lancado", new { lancamentoId = pago });
        Assert.Equal((400, "Este lançamento já está ligado a outra linha do extrato."), (duplo.Codigo, duplo.Erro));

        Assert.Equal(200, (await loja.Painel.Post($"{RotaExtrato}/linhas/{linhaId}/desfazer")).Codigo);
        Assert.Equal(saldoAntes, await loja.SaldoDaContaAsync(conta));
        Assert.Equal("pago", (await api.LancamentoFinanceiroNoBancoAsync(pago)).Status);                  // desfazer não mexe no lançamento
    }

    [FatoIntegracao]
    public async Task Ja_lancado_recusa_pendente_outra_conta_valor_errado_e_tipo_errado()
    {
        var (loja, conta) = await CenarioAsync();
        var outra = await loja.ContaPelaApiAsync("Itaú");
        await loja.ImportarOkAsync(conta, Ofx(("JALB0001", "20261209", -250m, "PIX")));
        var linhaId = (await loja.LinhaPorDescricaoAsync("PIX")).GetProperty("id").GetGuid();
        var url = $"{RotaExtrato}/linhas/{linhaId}/ja-lancado";

        var pendente = await loja.AvulsoPelaApiAsync(conta, "pagar", "Pendente", 250m, "2026-12-09");
        var emOutraConta = await loja.AvulsoPelaApiAsync(outra, "pagar", "Outra conta", 250m, "2026-12-09", jaPago: true);
        var valorErrado = await loja.AvulsoPelaApiAsync(conta, "pagar", "Valor", 400m, "2026-12-09", jaPago: true);
        var recebido = await loja.AvulsoPelaApiAsync(conta, "receber", "Recebido", 250m, "2026-12-09", jaPago: true);

        Assert.Contains("ainda não está pago", (await loja.Painel.Post(url, new { lancamentoId = pendente })).Erro);
        Assert.Contains("outra conta bancária", (await loja.Painel.Post(url, new { lancamentoId = emOutraConta })).Erro);
        Assert.Contains("bem diferente", (await loja.Painel.Post(url, new { lancamentoId = valorErrado })).Erro);
        Assert.Contains("não combina", (await loja.Painel.Post(url, new { lancamentoId = recebido })).Erro);
        Assert.Equal(404, (await loja.Painel.Post(url, new { lancamentoId = Guid.NewGuid() })).Codigo);
        Assert.Equal("pendente", (await loja.LinhaPorDescricaoAsync("PIX")).GetProperty("status").GetString());
    }

    [FatoIntegracao]
    public async Task Ignorar_e_desfazer_nao_mexem_no_financeiro_e_so_linha_pendente_pode_ser_ignorada()
    {
        var (loja, conta) = await CenarioAsync(100m);
        await loja.ImportarOkAsync(conta, Ofx(("IGN00001", "20261209", -50m, "TRANSFERENCIA ENTRE CONTAS")));
        var linha = await loja.LinhaPorDescricaoAsync("TRANSFERENCIA");
        var id = linha.GetProperty("id").GetGuid();
        Assert.Equal("transferencia", linha.GetProperty("sugestao").GetProperty("dica").GetString());
        Assert.Equal("Parece transferência entre contas suas", linha.GetProperty("sugestao").GetProperty("textoDica").GetString());

        Assert.Equal(400, (await loja.Painel.Post($"{RotaExtrato}/linhas/{id}/desfazer")).Codigo);   // pendente: nada a desfazer
        Assert.Equal(200, (await loja.Painel.Post($"{RotaExtrato}/linhas/{id}/ignorar")).Codigo);
        Assert.Equal(400, (await loja.Painel.Post($"{RotaExtrato}/linhas/{id}/ignorar")).Codigo);
        Assert.Equal(400, (await loja.Painel.Post($"{RotaExtrato}/linhas/{id}/criar-lancamento", new { })).Codigo);
        Assert.Equal("ignorada", (await loja.LinhaPorDescricaoAsync("TRANSFERENCIA")).GetProperty("status").GetString());
        Assert.Empty(await api.LancamentosDaLojaNoBancoAsync(loja.Id));
        Assert.Equal(100m, await loja.SaldoDaContaAsync(conta));

        Assert.Equal(200, (await loja.Painel.Post($"{RotaExtrato}/linhas/{id}/desfazer")).Codigo);
        Assert.Equal("pendente", (await loja.LinhaPorDescricaoAsync("TRANSFERENCIA")).GetProperty("status").GetString());
    }

    [FatoIntegracao]
    public async Task Fatura_de_cartao_mostra_a_dica_e_nao_sugere_candidatos()
    {
        var (loja, conta) = await CenarioAsync();
        await loja.AvulsoPelaApiAsync(conta, "pagar", "Fatura Santander", 900m, "2026-12-09");
        await loja.ImportarOkAsync(conta, Ofx(("FATU0001", "20261209", -900m, "PAGAMENTO FATURA CARTAO")));

        var sugestao = (await loja.LinhaPorDescricaoAsync("FATURA")).GetProperty("sugestao");

        Assert.Equal("fatura_cartao", sugestao.GetProperty("dica").GetString());
        Assert.Equal("Parece pagamento de fatura de cartão", sugestao.GetProperty("textoDica").GetString());
        Assert.Empty(sugestao.GetProperty("candidatos").EnumerateArray());
    }

    // ── Lista: filtros, busca, período e paginação ───────────────────────────

    [FatoIntegracao]
    public async Task Lista_filtra_por_situacao_busca_valor_periodo_importacao_e_pagina_com_totais()
    {
        var (loja, conta) = await CenarioAsync();
        var imp = await loja.ImportarOkAsync(conta, Ofx(("LIS00001", "20261201", -10m, "LUZ CENTRO"), ("LIS00002", "20261202", -20m, "AGUA"), ("LIS00003", "20261203", 1234.5m, "VENDA 100%"),
            ("LIS00004", "20261204", -40m, "GAS_BOTIJAO"), ("LIS00005", "20261205", -50m, "NET")));
        var outraImp = await loja.ImportarOkAsync(conta, Ofx(("LIS00006", "20261206", -60m, "PADARIA")));
        await loja.Painel.Post($"{RotaExtrato}/linhas/{(await loja.LinhaPorDescricaoAsync("AGUA")).GetProperty("id").GetGuid()}/ignorar");

        var pendentes = await loja.Painel.Get($"{RotaExtrato}/linhas?status=pendente");
        var totais = pendentes.Json.GetProperty("totaisPorSituacao");
        Assert.Equal(5, pendentes.Json.GetProperty("total").GetInt32());
        Assert.Equal((5, 1, 0, 0), (totais.GetProperty("pendente").GetInt32(), totais.GetProperty("ignorada").GetInt32(), totais.GetProperty("conciliada").GetInt32(), totais.GetProperty("criada").GetInt32()));
        Assert.Equal(["PADARIA", "NET", "GAS_BOTIJAO", "VENDA 100%", "LUZ CENTRO"], pendentes.Json.GetProperty("itens").EnumerateArray().Select(l => l.GetProperty("descricao").GetString()));   // mais nova primeiro

        Assert.Equal(["AGUA"], (await loja.LinhasDoExtratoAsync("ignorada")).Select(l => l.GetProperty("descricao").GetString()));
        Assert.Equal(6, (await loja.LinhasDoExtratoAsync("todas")).Count);
        Assert.Equal(["LUZ CENTRO"], (await loja.LinhasDoExtratoAsync(null, "busca=luz")).Select(l => l.GetProperty("descricao").GetString()));
        Assert.Equal(["GAS_BOTIJAO"], (await loja.LinhasDoExtratoAsync(null, "busca=gas_")).Select(l => l.GetProperty("descricao").GetString()));   // "_" não é curinga
        Assert.Equal(["VENDA 100%"], (await loja.LinhasDoExtratoAsync(null, "busca=100%25")).Select(l => l.GetProperty("descricao").GetString()));  // nem "%"
        Assert.Equal(["VENDA 100%"], (await loja.LinhasDoExtratoAsync(null, "busca=1234,50")).Select(l => l.GetProperty("descricao").GetString()));  // pelo valor
        Assert.Equal(["NET"], (await loja.LinhasDoExtratoAsync(null, "busca=-50")).Select(l => l.GetProperty("descricao").GetString()));   // o sinal digitado não atrapalha
        Assert.Equal(["GAS_BOTIJAO", "VENDA 100%"], (await loja.LinhasDoExtratoAsync(null, "de=2026-12-03&ate=2026-12-04")).Select(l => l.GetProperty("descricao").GetString()));
        Assert.Equal(["PADARIA"], (await loja.LinhasDoExtratoAsync(null, $"importacaoId={outraImp.Json.GetProperty("importacaoId").GetGuid()}")).Select(l => l.GetProperty("descricao").GetString()));
        Assert.Equal(5, (await loja.LinhasDoExtratoAsync(null, $"importacaoId={imp.Json.GetProperty("importacaoId").GetGuid()}")).Count);
        Assert.Empty(await loja.LinhasDoExtratoAsync(null, $"contaBancariaId={Guid.NewGuid()}"));

        var pag2 = await loja.Painel.Get($"{RotaExtrato}/linhas?tamanho=4&pagina=2");
        Assert.Equal((6, 2, 4, 2), (pag2.Json.GetProperty("total").GetInt32(), pag2.Json.GetProperty("pagina").GetInt32(), pag2.Json.GetProperty("tamanho").GetInt32(), pag2.Json.GetProperty("itens").GetArrayLength()));
        Assert.Equal(100, (await loja.Painel.Get($"{RotaExtrato}/linhas?tamanho=5000")).Json.GetProperty("tamanho").GetInt32());
        Assert.Equal(400, (await loja.Painel.Get($"{RotaExtrato}/linhas?status=qualquer")).Codigo);
    }

    // ── Isolamento entre lojas ───────────────────────────────────────────────

    [FatoIntegracao]
    public async Task Uma_loja_nao_ve_nem_mexe_no_extrato_e_nos_lancamentos_de_outra()
    {
        var (a, contaA) = await CenarioAsync(0m);
        var (b, contaB) = await CenarioAsync(0m);
        var lancA = await a.AvulsoPelaApiAsync(contaA, "pagar", "Aluguel A", 100m, "2026-12-05");
        var lancB = await b.AvulsoPelaApiAsync(contaB, "pagar", "Aluguel B", 100m, "2026-12-05");
        await a.ImportarOkAsync(contaA, Ofx(("ISOL0001", "20261205", -100m, "ALUGUEL")));
        var linhaA = (await a.LinhaPorDescricaoAsync("ALUGUEL")).GetProperty("id").GetGuid();

        Assert.Empty(await b.LinhasDoExtratoAsync());
        Assert.Equal(0, (await b.Painel.Get($"{RotaExtrato}/importacoes")).Json.GetArrayLength());
        Assert.Equal(0, (await b.Painel.Get($"{RotaExtrato}/linhas")).Json.GetProperty("totaisPorSituacao").GetProperty("pendente").GetInt32());

        // B nunca vê o lançamento de A como sugestão, mesmo com extrato igual no mesmo dia
        await b.ImportarOkAsync(contaB, Ofx(("ISOL0001", "20261205", -100m, "ALUGUEL")));
        var sugB = (await b.LinhaPorDescricaoAsync("ALUGUEL")).GetProperty("sugestao").GetProperty("candidatos");
        Assert.Equal([lancB], sugB.EnumerateArray().Select(c => c.GetProperty("lancamentoId").GetGuid()));
        var linhaB = (await b.LinhaPorDescricaoAsync("ALUGUEL")).GetProperty("id").GetGuid();

        // ações de B sobre a linha de A: 404; lançamento de A na linha de B: recusado
        Assert.Equal(404, (await b.Conciliar(linhaA, lancB)).Codigo);
        Assert.Equal(404, (await b.Painel.Post($"{RotaExtrato}/linhas/{linhaA}/ignorar")).Codigo);
        Assert.Equal(404, (await b.Painel.Post($"{RotaExtrato}/linhas/{linhaA}/desfazer")).Codigo);
        Assert.Equal(404, (await b.Painel.Post($"{RotaExtrato}/linhas/{linhaA}/criar-lancamento", new { })).Codigo);
        Assert.Equal(404, (await b.Painel.Post($"{RotaExtrato}/linhas/{linhaA}/ja-lancado", new { lancamentoId = lancB })).Codigo);
        Assert.Equal(404, (await b.Painel.Get($"{RotaExtrato}/linhas/{linhaA}/lancamentos")).Codigo);
        Assert.Equal(400, (await b.Conciliar(linhaB, lancA)).Codigo);
        var lote = await b.Painel.Post($"{RotaExtrato}/linhas/conciliar-lote", new { itens = new[] { new { linhaId = linhaA, lancamentoId = lancB }, new { linhaId = linhaB, lancamentoId = lancA } } });
        Assert.Equal((0, 2), (lote.Json.GetProperty("conciliadas").GetInt32(), lote.Json.GetProperty("falhas").GetInt32()));

        Assert.Equal("pendente", (await api.LancamentoFinanceiroNoBancoAsync(lancA)).Status);
        Assert.Equal("pendente", (await api.LancamentoFinanceiroNoBancoAsync(lancB)).Status);
        Assert.All(await api.LinhasDoExtratoNoBancoAsync(a.Id), l => Assert.Equal("pendente", l.Status));
    }

    [FatoIntegracao]
    public async Task Qualquer_papel_da_loja_usa_a_conciliacao_como_no_resto_do_financeiro()
    {
        var (loja, conta) = await CenarioAsync();
        var operador = await api.OperadorAsync(loja);
        await loja.ImportarOkAsync(conta, Ofx(("OPER0001", "20261205", -1m, "X")));

        Assert.Equal(200, (await operador.Get($"{RotaExtrato}/linhas")).Codigo);
        Assert.Equal(200, (await operador.PostArquivoBytes($"{RotaExtrato}/importar", "arquivo", "e.ofx", Ofx(("OPER0002", "20261205", -2m, "Y")), ("contaBancariaId", conta.ToString()))).Codigo);
    }

    [FatoIntegracao]
    public async Task Busca_de_outra_conta_so_traz_pendentes_do_tipo_certo_filtra_por_texto_e_ordena_pela_data()
    {
        var (loja, conta) = await CenarioAsync();
        var longe = await loja.AvulsoPelaApiAsync(conta, "pagar", "Seguro anual", 500m, "2026-12-30");
        var perto = await loja.AvulsoPelaApiAsync(conta, "pagar", "Seguro do carro", 300m, "2026-12-06");
        await loja.AvulsoPelaApiAsync(conta, "receber", "Seguro recebido", 300m, "2026-12-06");
        await loja.AvulsoPelaApiAsync(conta, "pagar", "Seguro pago", 300m, "2026-12-06", jaPago: true);
        await loja.ImportarOkAsync(conta, Ofx(("BUSC0001", "20261205", -300m, "DEBITO SEGURADORA")));
        var linhaId = (await loja.LinhaPorDescricaoAsync("SEGURADORA")).GetProperty("id").GetGuid();

        var todas = await loja.Painel.Get($"{RotaExtrato}/linhas/{linhaId}/lancamentos");
        Assert.Equal([perto, longe], todas.Json.EnumerateArray().Select(x => x.GetProperty("id").GetGuid()));

        var filtrada = await loja.Painel.Get($"{RotaExtrato}/linhas/{linhaId}/lancamentos?busca=anual");
        Assert.Equal([longe], filtrada.Json.EnumerateArray().Select(x => x.GetProperty("id").GetGuid()));
    }

    [FatoIntegracao]
    public async Task Busca_de_ja_pagos_traz_so_os_pagos_da_conta_do_extrato_ainda_nao_ligados_e_da_propria_loja()
    {
        var (loja, conta) = await CenarioAsync();
        var (outra, contaOutra) = await CenarioAsync();
        var outraConta = await loja.ContaPelaApiAsync("Itaú");
        var longe = await loja.AvulsoPelaApiAsync(conta, "pagar", "Material de limpeza", 80m, "2026-11-20", jaPago: true);
        var ligado = await loja.AvulsoPelaApiAsync(conta, "pagar", "Material de escritório", 80m, "2026-12-05", jaPago: true);
        await loja.AvulsoPelaApiAsync(conta, "pagar", "Material pendente", 80m, "2026-12-05");
        await loja.AvulsoPelaApiAsync(conta, "receber", "Material recebido", 80m, "2026-12-05", jaPago: true);
        await loja.AvulsoPelaApiAsync(outraConta, "pagar", "Material em outra conta", 80m, "2026-12-05", jaPago: true);
        await outra.AvulsoPelaApiAsync(contaOutra, "pagar", "Material de outra loja", 80m, "2026-12-05", jaPago: true);
        await api.NoBancoAsync(async db =>
        {
            foreach (var l in db.LancamentosFinanceiros.Where(x => x.Status == "pago")) l.PagoEm = l.Vencimento;
            await db.SaveChangesAsync();
        });
        await loja.ImportarOkAsync(conta, Ofx(("PAGO0001", "20261205", -80m, "COMPRA MATERIAL"), ("PAGO0002", "20261205", -80m, "COMPRA MATERIAL 2")));
        var linhas = await loja.LinhasDoExtratoAsync();
        var primeira = linhas[0].GetProperty("id").GetGuid();
        var segunda = linhas[1].GetProperty("id").GetGuid();
        await loja.Painel.Post($"{RotaExtrato}/linhas/{segunda}/ja-lancado", new { lancamentoId = ligado });

        var r = await loja.Painel.Get($"{RotaExtrato}/linhas/{primeira}/lancamentos?pagos=true");

        Assert.Equal([longe], r.Json.EnumerateArray().Select(x => x.GetProperty("id").GetGuid()));   // o já ligado, o pendente, o recebido e os de outra conta/loja ficam de fora
        Assert.Equal("pago", r.Json[0].GetProperty("status").GetString());
        var filtrada = await loja.Painel.Get($"{RotaExtrato}/linhas/{primeira}/lancamentos?pagos=true&busca=limpeza");
        Assert.Equal(1, filtrada.Json.GetArrayLength());
        Assert.Equal(0, (await loja.Painel.Get($"{RotaExtrato}/linhas/{primeira}/lancamentos?pagos=true&busca=xyz")).Json.GetArrayLength());
    }

    [FatoIntegracao]
    public async Task Empate_entre_dois_lancamentos_e_sinalizado_como_ambiguo()
    {
        var (loja, conta) = await CenarioAsync();
        await loja.AvulsoPelaApiAsync(conta, "pagar", "Parcela 1", 100m, "2026-12-05");
        await loja.AvulsoPelaApiAsync(conta, "pagar", "Parcela 2", 100m, "2026-12-05");
        await loja.ImportarOkAsync(conta, Ofx(("EMPA0001", "20261205", -100m, "TED XPTO")));

        var sugestao = (await loja.LinhaPorDescricaoAsync("XPTO")).GetProperty("sugestao");

        Assert.True(sugestao.GetProperty("ambigua").GetBoolean());
        Assert.Equal(2, sugestao.GetProperty("candidatos").GetArrayLength());
    }
}
