using LojaApi.Domain.Financeiro;

namespace LojaApi.Tests.Domain.AggregatesModel.FinanceiroTeste;

public class ExtratoSugestaoRegrasTests
{
    private static readonly Guid Loja = Guid.NewGuid();
    private static readonly Guid Conta = Guid.NewGuid();

    private static DateTime Dia(int d, int m = 12) => new(2026, m, d, 12, 0, 0, DateTimeKind.Utc);

    private static LinhaParaSugerir Saida(decimal valor, int dia, string desc = "ALUGUEL LOJA") => new(Loja, Conta, Dia(dia), -Math.Abs(valor), desc);
    private static LinhaParaSugerir Entrada(decimal valor, int dia, string desc = "PIX RECEBIDO JOSE") => new(Loja, Conta, Dia(dia), Math.Abs(valor), desc);

    private static LancamentoCandidato Pendente(decimal valor, int venc, string desc = "Aluguel", string tipo = "pagar", Guid? conta = null, Guid? loja = null, bool cartao = false) =>
        new(Guid.NewGuid(), loja ?? Loja, tipo, "pendente", desc, valor, Dia(venc), conta ?? Conta, null, VeioDeCartao: cartao);

    private static LancamentoCandidato Pago(decimal valor, int dia, string tipo = "pagar", Guid? conta = null, bool naoAfeta = false, int? pagoEm = null) =>
        new(Guid.NewGuid(), Loja, tipo, "pago", "Qualquer", valor, Dia(dia), conta ?? Conta, Dia(pagoEm ?? dia), naoAfeta);

    // ── Casamento por valor, data e conta ────────────────────────────────────

    [Fact]
    public void Saida_com_mesmo_valor_e_vencimento_proximo_sugere_a_conta_a_pagar_com_o_motivo()
    {
        var aluguel = Pendente(1200m, 3);

        var r = ExtratoSugestaoRegras.Sugerir(Saida(1200m, 5), [aluguel]);

        var c = Assert.Single(r.Candidatos);
        Assert.Equal(aluguel.Id, c.LancamentoId);
        Assert.False(c.ValorDiferente);
        Assert.Equal("mesmo valor, vence 2 dias antes, descrição parecida", c.Motivo);
        Assert.False(r.Ambigua);
        Assert.Null(r.Dica);
        Assert.Null(r.JaLancado);
    }

    [Theory]
    [InlineData(5, "mesmo valor, vence no mesmo dia")]
    [InlineData(6, "mesmo valor, vence 1 dia depois")]
    [InlineData(4, "mesmo valor, vence 1 dia antes")]
    [InlineData(8, "mesmo valor, vence 3 dias depois")]
    public void Motivo_diz_se_o_vencimento_e_antes_ou_depois_da_data_da_linha(int vencimento, string motivo) =>
        Assert.Equal(motivo, ExtratoSugestaoRegras.Sugerir(Saida(50m, 5, "XYZ"), [Pendente(50m, vencimento, "Outra coisa")]).Candidatos[0].Motivo);

    [Theory]
    [InlineData(12, true)]    // +7
    [InlineData(13, false)]   // +8
    [InlineData(28, true)]    // -7 (linha dia 5 do mês seguinte... veja abaixo)
    public void Janela_de_data_e_de_mais_ou_menos_7_dias_exatos(int vencimento, bool entra)
    {
        var linha = vencimento == 28 ? Saida(50m, 5) with { Data = Dia(5, 1) } : Saida(50m, 5);
        var lanc = vencimento == 28 ? Pendente(50m, 29) with { Vencimento = new DateTime(2025, 12, 29, 12, 0, 0, DateTimeKind.Utc) } : Pendente(50m, vencimento);
        // 29/12/2025 -> 05/01/2026 = 7 dias
        Assert.Equal(entra, ExtratoSugestaoRegras.Sugerir(linha, [lanc]).Candidatos.Count == 1);
    }

    [Fact]
    public void Sete_dias_antes_entra_e_oito_dias_antes_nao()
    {
        Assert.Single(ExtratoSugestaoRegras.Sugerir(Saida(50m, 15), [Pendente(50m, 8)]).Candidatos);
        Assert.Empty(ExtratoSugestaoRegras.Sugerir(Saida(50m, 15), [Pendente(50m, 7)]).Candidatos);
    }

    [Fact]
    public void Valor_diferente_so_com_tolerancia_pequena_e_marcado_como_sugestao_fraca()
    {
        var parecido = Pendente(100.50m, 5);

        var r = ExtratoSugestaoRegras.Sugerir(Saida(100m, 5, "X"), [parecido, Pendente(103m, 5), Pendente(99.00m, 5, "Outro")]);

        Assert.Equal(2, r.Candidatos.Count);                                  // R$ 103 está fora (3%); R$ 99,00 e R$ 100,50 estão dentro
        Assert.All(r.Candidatos, c => Assert.True(c.ValorDiferente));
        Assert.Contains(r.Candidatos, c => c.Motivo.StartsWith("valor diferente (R$ 0,50 a mais no lançamento)"));
        Assert.Contains(r.Candidatos, c => c.Motivo.StartsWith("valor diferente (R$ 1,00 a menos no lançamento)"));
    }

    [Fact]
    public void Tolerancia_cresce_com_valores_grandes_mas_zero_diferenca_ganha_de_qualquer_valor_diferente()
    {
        var exato = Pendente(5000m, 9);
        var perto = Pendente(5040m, 5);   // 0,8% de 5000: dentro de 1%

        var r = ExtratoSugestaoRegras.Sugerir(Saida(5000m, 5, "X"), [perto, exato]);

        Assert.Equal([exato.Id, perto.Id], r.Candidatos.Select(c => c.LancamentoId));
        Assert.Empty(ExtratoSugestaoRegras.Sugerir(Saida(5000m, 5, "X"), [Pendente(5051m, 5)]).Candidatos);
    }

    [Fact]
    public void Entrada_so_casa_com_a_receber_e_saida_so_com_a_pagar()
    {
        var pagar = Pendente(80m, 5, tipo: "pagar");
        var receber = Pendente(80m, 5, tipo: "receber");

        Assert.Equal([pagar.Id], ExtratoSugestaoRegras.Sugerir(Saida(80m, 5), [pagar, receber]).Candidatos.Select(c => c.LancamentoId));
        Assert.Equal([receber.Id], ExtratoSugestaoRegras.Sugerir(Entrada(80m, 5), [pagar, receber]).Candidatos.Select(c => c.LancamentoId));
    }

    [Fact]
    public void Conta_diferente_nao_casa_mas_sem_conta_definida_casa()
    {
        var outraConta = Pendente(80m, 5, conta: Guid.NewGuid());
        var semConta = Pendente(80m, 5) with { ContaBancariaId = null };

        var r = ExtratoSugestaoRegras.Sugerir(Saida(80m, 5), [outraConta, semConta]);

        Assert.Equal([semConta.Id], r.Candidatos.Select(c => c.LancamentoId));
    }

    [Fact]
    public void Lancamento_ja_pago_de_cartao_ou_de_outra_loja_nunca_e_candidato_a_pagar()
    {
        var r = ExtratoSugestaoRegras.Sugerir(Saida(80m, 5), [
            Pago(80m, 5), Pendente(80m, 5, cartao: true), Pendente(80m, 5, loja: Guid.NewGuid())]);

        Assert.Empty(r.Candidatos);
    }

    [Fact]
    public void Linha_de_valor_zero_nao_sugere_nada()
    {
        var r = ExtratoSugestaoRegras.Sugerir(new LinhaParaSugerir(Loja, Conta, Dia(5), 0m, "TARIFA"), [Pendente(0m, 5, "TARIFA")]);
        Assert.Empty(r.Candidatos);
    }

    // ── Pontuação, ordem, empate e limite ────────────────────────────────────

    [Fact]
    public void Ordena_por_pontos_data_mais_proxima_e_semelhanca_do_texto_e_devolve_no_maximo_3()
    {
        var longe = Pendente(100m, 11, "Fornecedor X");
        var perto = Pendente(100m, 5, "Fornecedor X");
        var igualTexto = Pendente(100m, 7, "Aluguel loja");
        var l4 = Pendente(100m, 12, "Y");
        var l5 = Pendente(100m, 12, "Z");

        var r = ExtratoSugestaoRegras.Sugerir(Saida(100m, 5, "ALUGUEL LOJA CENTRO"), [longe, l4, perto, l5, igualTexto]);

        Assert.Equal(3, r.Candidatos.Count);
        Assert.Equal(igualTexto.Id, r.Candidatos[0].LancamentoId);     // texto parecido (+20) vence 2 dias de distância (-8)
        Assert.Equal(perto.Id, r.Candidatos[1].LancamentoId);
        Assert.True(r.Candidatos[0].Pontos > r.Candidatos[1].Pontos && r.Candidatos[1].Pontos > r.Candidatos[2].Pontos);
    }

    [Fact]
    public void Dois_candidatos_com_a_mesma_pontuacao_sao_marcados_como_ambiguos()
    {
        var a = Pendente(100m, 5, "Parcela A");
        var b = Pendente(100m, 5, "Parcela B");

        var r = ExtratoSugestaoRegras.Sugerir(Saida(100m, 5, "TRANSF XPTO"), [a, b]);

        Assert.True(r.Ambigua);
        Assert.Equal(2, r.Candidatos.Count);
        Assert.Equal(r.Candidatos[0].Pontos, r.Candidatos[1].Pontos);
    }

    [Fact]
    public void Um_candidato_sozinho_ou_com_pontos_diferentes_nao_e_ambiguo()
    {
        Assert.False(ExtratoSugestaoRegras.Sugerir(Saida(100m, 5, "X"), [Pendente(100m, 5)]).Ambigua);
        Assert.False(ExtratoSugestaoRegras.Sugerir(Saida(100m, 5, "X"), [Pendente(100m, 5), Pendente(100m, 6)]).Ambigua);
    }

    [Fact]
    public void O_resultado_e_o_mesmo_qualquer_que_seja_a_ordem_de_entrada()
    {
        var itens = Enumerable.Range(0, 5).Select(i => Pendente(100m, 5, $"Conta {i}")).ToList();

        var r1 = ExtratoSugestaoRegras.Sugerir(Saida(100m, 5, "X"), itens);
        var r2 = ExtratoSugestaoRegras.Sugerir(Saida(100m, 5, "X"), Enumerable.Reverse(itens));

        Assert.Equal(r1.Candidatos.Select(c => c.LancamentoId), r2.Candidatos.Select(c => c.LancamentoId));
    }

    // ── Semelhança do texto ──────────────────────────────────────────────────

    [Theory]
    [InlineData("PAGAMENTO ALUGUEL IMOBILIÁRIA", "aluguel da loja", true)]
    [InlineData("Pix Enviado ENERGISA MS", "Energisa", true)]
    [InlineData("TED FORNECEDOR", "Pagamento fornecedor", true)]
    [InlineData("PIX ENVIADO", "Pagamento pix", false)]      // só palavras genéricas
    [InlineData("COMPRA 12345", "Compra 12345", false)]      // número puro e palavra genérica
    [InlineData("AB", "ab", false)]                          // curto demais
    [InlineData("Luz", "Agua", false)]
    [InlineData(null, "Luz", false)]
    public void Semelhanca_ignora_acento_caixa_numeros_e_palavras_genericas(string? a, string b, bool parecido) =>
        Assert.Equal(parecido, ExtratoSugestaoRegras.TextoParecido(a, b));

    [Fact]
    public void Texto_parecido_aumenta_a_pontuacao_e_aparece_no_motivo()
    {
        var com = ExtratoSugestaoRegras.Sugerir(Saida(10m, 5, "ENERGISA"), [Pendente(10m, 5, "Energisa")]).Candidatos[0];
        var sem = ExtratoSugestaoRegras.Sugerir(Saida(10m, 5, "ENERGISA"), [Pendente(10m, 5, "Telefone")]).Candidatos[0];

        Assert.Equal(20, com.Pontos - sem.Pontos);
        Assert.Contains("descrição parecida", com.Motivo);
        Assert.DoesNotContain("descrição parecida", sem.Motivo);
    }

    [Fact]
    public void Mesma_conta_soma_pontos_a_mais_que_sem_conta()
    {
        var mesma = ExtratoSugestaoRegras.Sugerir(Saida(10m, 5, "X"), [Pendente(10m, 5)]).Candidatos[0].Pontos;
        var semConta = ExtratoSugestaoRegras.Sugerir(Saida(10m, 5, "X"), [Pendente(10m, 5) with { ContaBancariaId = null }]).Candidatos[0].Pontos;
        Assert.Equal(10, mesma - semConta);
    }

    // ── Já lançado ───────────────────────────────────────────────────────────

    [Fact]
    public void Ja_lancado_acha_pago_na_mesma_conta_com_mesmo_valor_e_data_proxima()
    {
        var pago = Pago(250m, 4);

        var r = ExtratoSugestaoRegras.Sugerir(Saida(250m, 5), [pago]);

        Assert.NotNull(r.JaLancado);
        Assert.Equal(pago.Id, r.JaLancado!.LancamentoId);
        Assert.Equal("já existe um lançamento pago do mesmo valor, 1 dia antes", r.JaLancado.Motivo);
        Assert.Empty(r.Candidatos);
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(8, true)]    // 3 dias
    [InlineData(2, true)]
    [InlineData(9, false)]   // 4 dias
    [InlineData(1, false)]
    public void Ja_lancado_aceita_ate_3_dias_de_diferenca_pela_data_do_pagamento(int pagoEm, bool achou) =>
        Assert.Equal(achou, ExtratoSugestaoRegras.Sugerir(Saida(250m, 5), [Pago(250m, 20, pagoEm: pagoEm)]).JaLancado is not null);

    [Fact]
    public void Ja_lancado_exige_mesma_conta_valor_exato_tipo_certo_e_que_afete_o_saldo()
    {
        var r = ExtratoSugestaoRegras.Sugerir(Saida(250m, 5), [
            Pago(250m, 5, conta: Guid.NewGuid()),
            Pago(250.01m, 5),
            Pago(250m, 5, tipo: "receber"),
            Pago(250m, 5, naoAfeta: true)]);

        Assert.Null(r.JaLancado);
    }

    [Fact]
    public void Ja_lancado_escolhe_o_de_data_mais_proxima_e_ignora_outra_loja()
    {
        var perto = Pago(90m, 5);
        var longe = Pago(90m, 7);
        var outraLoja = Pago(90m, 5) with { LojaId = Guid.NewGuid() };

        var r = ExtratoSugestaoRegras.Sugerir(Saida(90m, 5), [longe, outraLoja, perto]);

        Assert.Equal(perto.Id, r.JaLancado!.LancamentoId);
        Assert.Contains("no mesmo dia", r.JaLancado.Motivo);
    }

    [Fact]
    public void Ja_lancado_e_pendente_podem_aparecer_juntos()
    {
        var pendente = Pendente(90m, 5);
        var pago = Pago(90m, 5);

        var r = ExtratoSugestaoRegras.Sugerir(Saida(90m, 5), [pendente, pago]);

        Assert.Single(r.Candidatos);
        Assert.NotNull(r.JaLancado);
    }

    // ── Fatura de cartão / transferência ─────────────────────────────────────

    [Theory]
    [InlineData("PAGAMENTO FATURA CARTAO SANTANDER", "fatura_cartao")]
    [InlineData("PGTO CARTÃO DE CRÉDITO", "fatura_cartao")]
    [InlineData("Pag Fatura Visa", "fatura_cartao")]
    [InlineData("TRANSFERENCIA ENTRE CONTAS", "transferencia")]
    [InlineData("TED MESMA TITULARIDADE", "transferencia")]
    [InlineData("PIX ENVIADO FORNECEDOR SILVA", null)]
    [InlineData("ALUGUEL", null)]
    [InlineData("FATURAMENTO LOJA", null)]
    [InlineData("", null)]
    public void Dica_de_fatura_ou_transferencia_pela_descricao(string descricao, string? dica) =>
        Assert.Equal(dica, ExtratoSugestaoRegras.DicaDaDescricao(descricao));

    [Fact]
    public void Linha_que_parece_fatura_ou_transferencia_nao_recebe_candidatos_mas_mostra_a_dica()
    {
        var pendente = Pendente(900m, 5, "Fatura Santander");

        var r = ExtratoSugestaoRegras.Sugerir(Saida(900m, 5, "PAGAMENTO FATURA CARTAO"), [pendente]);

        Assert.Empty(r.Candidatos);
        Assert.Equal("fatura_cartao", r.Dica);
        Assert.Equal("Parece pagamento de fatura de cartão", ExtratoSugestaoRegras.TextoDaDica(r.Dica));
        Assert.Equal("Parece transferência entre contas suas", ExtratoSugestaoRegras.TextoDaDica("transferencia"));
        Assert.Equal("", ExtratoSugestaoRegras.TextoDaDica(null));
    }

    [Fact]
    public void Mesmo_com_dica_o_ja_lancado_continua_sendo_avisado()
    {
        var r = ExtratoSugestaoRegras.Sugerir(Saida(900m, 5, "PAGAMENTO FATURA CARTAO"), [Pago(900m, 5)]);
        Assert.NotNull(r.JaLancado);
        Assert.Equal("fatura_cartao", r.Dica);
    }

    // ── Isolamento por loja ──────────────────────────────────────────────────

    [Fact]
    public void Lancamentos_de_outra_loja_nunca_aparecem_na_sugestao()
    {
        var outra = Guid.NewGuid();

        var r = ExtratoSugestaoRegras.Sugerir(Saida(1200m, 5), [Pendente(1200m, 5, loja: outra), Pago(1200m, 5) with { LojaId = outra }]);

        Assert.Empty(r.Candidatos);
        Assert.Null(r.JaLancado);
    }

    [Fact]
    public void Dias_entre_ignora_a_hora()
    {
        var a = new DateTime(2026, 12, 5, 23, 59, 0, DateTimeKind.Utc);
        var b = new DateTime(2026, 12, 6, 0, 1, 0, DateTimeKind.Utc);
        Assert.Equal(-1, ExtratoSugestaoRegras.DiasEntre(a, b));
        Assert.Equal(1, ExtratoSugestaoRegras.DiasEntre(b, a));
    }

    [Theory]
    [InlineData(100.00, 101.00, true)]    // a tolerância é 1% do valor do extrato (mínimo R$ 1)
    [InlineData(100.00, 101.01, true)]    // 1% de 101,01 = 1,01: diferença exata no limite
    [InlineData(100.00, 101.02, false)]
    [InlineData(10.00, 10.99, true)]      // vale o piso de R$ 1 quando 1% é menos que isso
    [InlineData(10.00, 11.00, true)]
    [InlineData(10.00, 11.01, false)]
    [InlineData(5000.00, 5050.00, true)]  // 1% de 5000
    [InlineData(5000.00, 5051.00, false)]
    [InlineData(100.00, 100.00, true)]
    public void Valor_aceito_ao_confirmar_vai_ate_o_limite_exato_da_tolerancia(double lancamento, double linha, bool aceito)
    {
        Assert.Equal(aceito, ExtratoSugestaoRegras.ValidarValorParaConciliar((decimal)Math.Round(lancamento, 2), -(decimal)Math.Round(linha, 2)) is null);
        Assert.Equal(aceito, ExtratoSugestaoRegras.ValidarValorParaConciliar((decimal)Math.Round(lancamento, 2), (decimal)Math.Round(linha, 2)) is null);
    }
}
