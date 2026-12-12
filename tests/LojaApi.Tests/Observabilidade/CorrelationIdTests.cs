using LojaApi.Observabilidade;

namespace LojaApi.Tests.Observabilidade;

public class CorrelationIdTests
{
    [Theory]
    [InlineData("abc-123")]
    [InlineData("3f2b8c1e-9d4a-4c55-8f0a-1b2c3d4e5f60")]
    [InlineData("req_2026.12:12-A")]
    public void Aceita_o_id_enviado_pelo_cliente_quando_e_valido(string recebido) =>
        Assert.Equal(recebido, CorrelationId.Resolver(recebido));

    [Fact]
    public void Aceita_id_com_exatamente_64_caracteres() =>
        Assert.Equal(new string('a', 64), CorrelationId.Resolver(new string('a', 64)));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("tem espaço")]
    [InlineData("linha\nnova")]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("{\"a\":1}")]
    public void Gera_um_novo_quando_ausente_ou_invalido(string? recebido)
    {
        var id = CorrelationId.Resolver(recebido);
        Assert.Matches("^[0-9a-f]{32}$", id);
    }

    [Fact]
    public void Gera_um_novo_quando_passa_de_64_caracteres() =>
        Assert.Matches("^[0-9a-f]{32}$", CorrelationId.Resolver(new string('a', 65)));

    [Fact]
    public void Ids_gerados_sao_diferentes() =>
        Assert.NotEqual(CorrelationId.Resolver(null), CorrelationId.Resolver(null));
}
