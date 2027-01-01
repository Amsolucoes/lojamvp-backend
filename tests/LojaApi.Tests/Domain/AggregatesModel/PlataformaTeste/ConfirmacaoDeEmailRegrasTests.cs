using LojaApi.Domain.Plataforma;

namespace LojaApi.Tests.Domain.AggregatesModel.PlataformaTeste;

public class ConfirmacaoDeEmailRegrasTests
{
    private static readonly DateTime Agora = new(2032, 5, 20, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Token_tem_32_bytes_em_base64url_sem_preenchimento_nem_caracteres_de_url()
    {
        var token = ConfirmacaoDeEmailRegras.NovoToken();

        Assert.Equal(43, token.Length);   // 32 bytes em base64url, sem "="
        Assert.Matches("^[A-Za-z0-9_-]+$", token);
        Assert.Equal(32, Convert.FromBase64String(token.Replace('-', '+').Replace('_', '/') + "=").Length);
    }

    [Fact]
    public void Tokens_nao_se_repetem()
    {
        var tokens = Enumerable.Range(0, 200).Select(_ => ConfirmacaoDeEmailRegras.NovoToken()).ToList();

        Assert.Equal(200, tokens.Distinct().Count());
    }

    [Fact]
    public void Hash_e_sha256_em_hexadecimal_minusculo_e_nunca_e_o_proprio_token()
    {
        var hash = ConfirmacaoDeEmailRegras.HashDoToken("abc");

        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", hash);   // SHA-256 de "abc"
        Assert.Equal(64, hash.Length);
        var token = ConfirmacaoDeEmailRegras.NovoToken();
        Assert.NotEqual(token, ConfirmacaoDeEmailRegras.HashDoToken(token));
    }

    [Fact]
    public void Token_confere_com_o_hash_guardado_e_so_com_ele()
    {
        var token = ConfirmacaoDeEmailRegras.NovoToken();
        var hash = ConfirmacaoDeEmailRegras.HashDoToken(token);

        Assert.True(ConfirmacaoDeEmailRegras.TokenConfere(token, hash));
        Assert.False(ConfirmacaoDeEmailRegras.TokenConfere(token + "x", hash));
        Assert.False(ConfirmacaoDeEmailRegras.TokenConfere(ConfirmacaoDeEmailRegras.NovoToken(), hash));
        Assert.False(ConfirmacaoDeEmailRegras.TokenConfere("", hash));
        Assert.False(ConfirmacaoDeEmailRegras.TokenConfere(token, ""));
        Assert.False(ConfirmacaoDeEmailRegras.TokenConfere(token, "curto"));
    }

    [Fact]
    public void Validade_e_de_24_horas()
    {
        Assert.Equal(Agora.AddHours(24), ConfirmacaoDeEmailRegras.ExpiraEm(Agora));
    }

    [Theory]
    [InlineData(-1, false)]    // ainda falta 1 minuto
    [InlineData(0, true)]      // no instante exato já expirou
    [InlineData(1, true)]
    public void Expirado_no_instante_da_validade_ou_depois(int minutosDepois, bool esperado) =>
        Assert.Equal(esperado, ConfirmacaoDeEmailRegras.Expirado(Agora, Agora.AddMinutes(minutosDepois)));

    [Theory]
    [InlineData(false, false, false, true)]   // pendente, no prazo
    [InlineData(true, false, false, false)]   // já usado
    [InlineData(false, true, false, false)]   // invalidado por um pedido mais novo
    [InlineData(false, false, true, false)]   // expirado
    public void Pedido_so_vale_se_nao_foi_usado_nem_invalidado_nem_expirou(bool usado, bool invalidado, bool expirado, bool esperado) =>
        Assert.Equal(esperado, ConfirmacaoDeEmailRegras.PedidoValido(usado, invalidado, expirado));

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(2, 0, true)]
    [InlineData(3, 0, false)]     // já houve 3 envios na última hora para o e-mail
    [InlineData(5, 0, false)]
    [InlineData(0, 9, true)]
    [InlineData(0, 10, false)]    // 10 envios da mesma origem (IP) na última hora
    public void Envio_respeita_3_por_hora_por_email_e_10_por_hora_por_ip(int enviosDoEmail, int enviosDoIp, bool permitido) =>
        Assert.Equal(permitido, ConfirmacaoDeEmailRegras.EnvioPermitido(enviosDoEmail, enviosDoIp));

    [Fact]
    public void Janela_dos_envios_e_a_ultima_hora() =>
        Assert.Equal(Agora.AddHours(-1), ConfirmacaoDeEmailRegras.InicioDaJanelaDeEnvios(Agora));

    [Theory]
    [InlineData("  Maria@Teste.COM ", "maria@teste.com")]
    [InlineData("a@b.c", "a@b.c")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Email_e_comparado_sem_espacos_e_sem_diferenciar_maiuscula(string? entrada, string esperado) =>
        Assert.Equal(esperado, ConfirmacaoDeEmailRegras.NormalizarEmail(entrada));
}
