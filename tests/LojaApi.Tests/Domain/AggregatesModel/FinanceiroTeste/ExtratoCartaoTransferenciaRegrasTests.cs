using LojaApi.Domain.Financeiro;
using static LojaApi.Domain.Financeiro.ExtratoCartaoTransferenciaRegras;

namespace LojaApi.Tests.Domain.AggregatesModel.FinanceiroTeste;

public class ExtratoCartaoTransferenciaRegrasTests
{
    private static DateTime Dia(int d, int m = 12, int a = 2026) => new(a, m, d, 12, 0, 0, DateTimeKind.Utc);

    private static readonly CartaoParaSugerir MercadoPago = new(Guid.NewGuid(), "Mercado Pago");
    private static readonly CartaoParaSugerir Nubank = new(Guid.NewGuid(), "Nubank");
    private static readonly CartaoParaSugerir Visa = new(Guid.NewGuid(), "Visa");
    private static readonly CartaoParaSugerir ItauVisa = new(Guid.NewGuid(), "Itaú Visa Platinum");

    // ── Cartão pelo nome ─────────────────────────────────────────────────────

    [Fact]
    public void Acha_o_cartao_pelo_nome_na_descricao_do_extrato()
    {
        var c = CartaoSugerido("Pix enviado - Mercado pago instituicao", -187.47m, [Nubank, MercadoPago]);
        Assert.Equal(MercadoPago.Id, c!.Id);
    }

    [Theory]
    [InlineData("PIX ENVIADO MERCADO PAGO IP LTDA")]
    [InlineData("pagamento mercado   pago")]
    [InlineData("Débito - MERCADO-PAGO")]
    public void Ignora_caixa_acento_e_pontuacao(string descricao) =>
        Assert.Equal(MercadoPago.Id, CartaoSugerido(descricao, -10m, [MercadoPago])!.Id);

    [Theory]
    [InlineData("Pix enviado - Mercado livre", -10)]       // só uma das palavras do nome
    [InlineData("Pix enviado - Fulano", -10)]
    [InlineData("Pix recebido - Mercado pago", 10)]         // entrada nunca é pagamento de cartão
    [InlineData("Pix enviado - Mercado pago", 0)]
    [InlineData("", -10)]
    [InlineData(null, -10)]
    public void Nao_sugere_quando_nao_e_o_cartao(string? descricao, double valor) =>
        Assert.Null(CartaoSugerido(descricao, (decimal)valor, [MercadoPago, Nubank]));

    [Fact]
    public void Nome_so_com_palavra_generica_nao_serve_sozinho_mas_a_palavra_do_banco_sim()
    {
        Assert.Null(CartaoSugerido("Pagamento cartao visa", -10m, [Visa]));
        Assert.Equal(ItauVisa.Id, CartaoSugerido("Pagamento fatura itau", -10m, [Visa, ItauVisa])!.Id);
    }

    [Fact]
    public void Dois_cartoes_com_o_mesmo_peso_nao_geram_sugestao_e_o_de_mais_palavras_ganha()
    {
        var outroNubank = new CartaoParaSugerir(Guid.NewGuid(), "Nubank Roxinho");
        Assert.Null(CartaoSugerido("Pix Nubank", -10m, [Nubank, new CartaoParaSugerir(Guid.NewGuid(), "NUBANK")]));
        Assert.Equal(outroNubank.Id, CartaoSugerido("Pix Nubank roxinho", -10m, [Nubank, outroNubank])!.Id);
    }

    // ── Mês da fatura ────────────────────────────────────────────────────────

    [Theory]
    [InlineData(14, 14, 12, 2026, 12)]   // paga no dia do vencimento
    [InlineData(14, 10, 12, 2026, 12)]   // alguns dias antes
    [InlineData(14, 20, 12, 2026, 12)]   // alguns dias depois
    [InlineData(5, 28, 12, 2027, 1)]     // vence dia 5: o de janeiro está mais perto que o de dezembro
    [InlineData(25, 2, 1, 2025, 12)]     // vence dia 25: pagar dia 2/jan está a 8 dias de 25/dez e a 23 dias de 25/jan
    [InlineData(10, 31, 1, 2026, 2)]     // 31/01: o de fevereiro (10/02) está mais perto que o de janeiro (10/01)
    public void Mes_sugerido_e_o_do_vencimento_mais_perto_da_data_do_pagamento(int diaVenc, int diaPagto, int mesPagto, int anoEsperado, int mesEsperado)
    {
        var (ano, mes) = MesSugeridoDaFatura(diaVenc, Dia(diaPagto, mesPagto));
        Assert.Equal((anoEsperado, mesEsperado), (ano, mes));
    }

    [Fact]
    public void Dia_de_vencimento_31_cai_no_ultimo_dia_do_mes()
    {
        Assert.Equal((2026, 2), MesSugeridoDaFatura(31, Dia(27, 2)));   // 28/02 é o vencimento de fevereiro
    }

    // ── Validação do pagamento ───────────────────────────────────────────────

    [Fact]
    public void Total_exige_que_o_valor_do_extrato_feche_com_o_que_falta_pagar()
    {
        Assert.Null(ValidarPagamentoDeFatura(ModoTotal, 488.23m, 488.23m, 488.23m, 0, null));
        Assert.Null(ValidarPagamentoDeFatura(ModoTotal, 488.23m, 489.00m, 489.00m, 0, null));    // até R$ 1,00 de diferença
        Assert.Contains("diferente do total da fatura (R$ 490,00)", ValidarPagamentoDeFatura(ModoTotal, 488.23m, 490.00m, 490.00m, 0, null));
        Assert.Contains("diferente do total", ValidarPagamentoDeFatura(ModoTotal, 100m, 50m, 50m, 0, null));
        Assert.Equal("Esta fatura não tem nada a pagar.", ValidarPagamentoDeFatura(ModoTotal, 10m, 0m, 0m, 0, null));
    }

    [Fact]
    public void Parcial_precisa_ser_menor_que_o_total()
    {
        Assert.Null(ValidarPagamentoDeFatura(ModoParcial, 187.47m, 488.23m, 488.23m, 0, null));
        Assert.Contains("menor que o total", ValidarPagamentoDeFatura(ModoParcial, 488.23m, 488.23m, 488.23m, 0, null));
        Assert.Contains("menor que o total", ValidarPagamentoDeFatura(ModoParcial, 500m, 488.23m, 488.23m, 0, null));
    }

    [Fact]
    public void Parcelado_usa_o_valor_do_extrato_como_entrada_e_exige_de_2_a_24_parcelas()
    {
        Assert.Null(ValidarPagamentoDeFatura(ModoParcelado, 187.47m, 488.23m, 488.23m, 0, 2));
        Assert.Null(ValidarPagamentoDeFatura(ModoParcelado, 187.47m, 488.23m, 488.23m, 0, 24));
        Assert.Equal("Escolha entre 2 e 24 parcelas.", ValidarPagamentoDeFatura(ModoParcelado, 187.47m, 488.23m, 488.23m, 0, 1));
        Assert.Equal("Escolha entre 2 e 24 parcelas.", ValidarPagamentoDeFatura(ModoParcelado, 187.47m, 488.23m, 488.23m, 0, 25));
        Assert.Equal("Escolha entre 2 e 24 parcelas.", ValidarPagamentoDeFatura(ModoParcelado, 187.47m, 488.23m, 488.23m, 0, null));
        Assert.Contains("é a entrada", ValidarPagamentoDeFatura(ModoParcelado, 488.23m, 488.23m, 488.23m, 0, 2));
    }

    [Fact]
    public void Antecipado_nao_pode_passar_do_total_das_compras_somando_o_que_ja_foi_adiantado()
    {
        Assert.Null(ValidarPagamentoDeFatura(ModoAntecipado, 100m, 300m, 400m, 300m, null));          // 300 + 100 = 400
        Assert.Equal("O valor adiantado não pode ultrapassar o total da fatura.", ValidarPagamentoDeFatura(ModoAntecipado, 100.01m, 300m, 400m, 300m, null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("pago")]
    public void Modo_desconhecido_e_recusado(string? modo) =>
        Assert.Contains("Escolha como a fatura foi paga", ValidarPagamentoDeFatura(modo, 10m, 10m, 10m, 0, null));

    [Fact]
    public void Valor_zero_ou_negativo_e_recusado()
    {
        Assert.Contains("maior que zero", ValidarPagamentoDeFatura(ModoTotal, 0m, 10m, 10m, 0, null));
        Assert.Contains("maior que zero", ValidarPagamentoDeFatura(ModoParcial, -5m, 10m, 10m, 0, null));
    }

    // ── Transferência já registrada ──────────────────────────────────────────

    private static readonly Guid Loja = Guid.NewGuid();
    private static readonly Guid Conta = Guid.NewGuid();

    private static LinhaParaSugerir Linha(decimal valor, int dia = 14) => new(Loja, Conta, Dia(dia), valor, "TRANSFERENCIA");
    private static AjusteCandidato Ajuste(string tipo, decimal valor, int dia = 14, Guid? conta = null, Guid? loja = null, Guid? grupo = null) =>
        new(Guid.NewGuid(), grupo ?? Guid.NewGuid(), loja ?? Loja, conta ?? Conta, tipo, valor, Dia(dia), "Transferência para Caixa");

    [Fact]
    public void Saida_do_extrato_casa_com_a_saida_da_conta_e_entrada_com_a_entrada()
    {
        var saida = Ajuste("saida", 500m);
        var entrada = Ajuste("entrada", 500m);

        Assert.Equal(saida.GrupoId, TransferenciaJaRegistrada(Linha(-500m), [saida, entrada], new HashSet<(Guid, Guid)>())!.GrupoId);
        Assert.Equal(entrada.GrupoId, TransferenciaJaRegistrada(Linha(500m), [saida, entrada], new HashSet<(Guid, Guid)>())!.GrupoId);
    }

    [Fact]
    public void Exige_mesma_conta_valor_exato_loja_certa_e_data_ate_7_dias()
    {
        var gs = new HashSet<(Guid, Guid)>();
        Assert.Null(TransferenciaJaRegistrada(Linha(-500m), [Ajuste("saida", 500m, conta: Guid.NewGuid())], gs));
        Assert.Null(TransferenciaJaRegistrada(Linha(-500m), [Ajuste("saida", 500.01m)], gs));
        Assert.Null(TransferenciaJaRegistrada(Linha(-500m), [Ajuste("saida", 500m, loja: Guid.NewGuid())], gs));
        Assert.NotNull(TransferenciaJaRegistrada(Linha(-500m, 14), [Ajuste("saida", 500m, 7)], gs));
        Assert.Null(TransferenciaJaRegistrada(Linha(-500m, 14), [Ajuste("saida", 500m, 6)], gs));
        Assert.NotNull(TransferenciaJaRegistrada(Linha(-500m, 14), [Ajuste("saida", 500m, 21)], gs));
        Assert.Null(TransferenciaJaRegistrada(Linha(-500m, 14), [Ajuste("saida", 500m, 22)], gs));
        Assert.Null(TransferenciaJaRegistrada(Linha(0m), [Ajuste("saida", 0m)], gs));
    }

    [Fact]
    public void O_outro_lado_da_mesma_transferencia_continua_disponivel_quando_so_um_lado_esta_ligado()
    {
        var grupo = Guid.NewGuid();
        var outraConta = Guid.NewGuid();
        var saida = Ajuste("saida", 500m, grupo: grupo);
        var entradaNaOutra = Ajuste("entrada", 500m, conta: outraConta, grupo: grupo);
        var ligados = new HashSet<(Guid, Guid)> { (grupo, Conta) };   // a saída já foi ligada à linha do extrato da conta de origem

        var linhaDaOutra = new LinhaParaSugerir(Loja, outraConta, Dia(14), 500m, "ENTRADA");
        Assert.Equal(grupo, TransferenciaJaRegistrada(linhaDaOutra, [saida, entradaNaOutra], ligados)!.GrupoId);
        Assert.Null(TransferenciaJaRegistrada(Linha(-500m), [saida, entradaNaOutra], ligados));   // o lado da origem está ocupado
    }

    [Fact]
    public void Ignora_transferencia_ja_ligada_a_outra_linha_e_escolhe_a_de_data_mais_proxima()
    {
        var ligada = Ajuste("saida", 500m, 14);
        var perto = Ajuste("saida", 500m, 13);
        var longe = Ajuste("saida", 500m, 10);

        var r = TransferenciaJaRegistrada(Linha(-500m, 14), [longe, ligada, perto], new HashSet<(Guid, Guid)> { (ligada.GrupoId, Conta) });

        Assert.Equal(perto.GrupoId, r!.GrupoId);
        Assert.Null(TransferenciaJaRegistrada(Linha(-500m, 14), [ligada], new HashSet<(Guid, Guid)> { (ligada.GrupoId, Conta) }));
    }
}
