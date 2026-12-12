using Microsoft.AspNetCore.Http;
using LojaApi.Observabilidade;
using Microsoft.Extensions.Logging;

namespace LojaApi.Tests.Observabilidade;

public class NivelDeLogTests
{
    [Theory]
    [InlineData(200, LogLevel.Information)]
    [InlineData(201, LogLevel.Information)]
    [InlineData(204, LogLevel.Information)]
    [InlineData(302, LogLevel.Information)]
    [InlineData(399, LogLevel.Information)]
    [InlineData(400, LogLevel.Warning)]
    [InlineData(401, LogLevel.Warning)]
    [InlineData(404, LogLevel.Warning)]
    [InlineData(499, LogLevel.Warning)]
    [InlineData(500, LogLevel.Error)]
    [InlineData(503, LogLevel.Error)]
    public void Nivel_conforme_o_status(int status, LogLevel esperado) =>
        Assert.Equal(esperado, NivelDeLog.PorStatus(status, rotaDeSaude: false));

    [Theory]
    [InlineData(200)]
    [InlineData(503)]
    public void Health_check_fica_sempre_em_Debug(int status) =>
        Assert.Equal(LogLevel.Debug, NivelDeLog.PorStatus(status, rotaDeSaude: true));

    [Theory]
    [InlineData("/health/live", true)]
    [InlineData("/health/ready", true)]
    [InlineData("/HEALTH/ready", true)]
    [InlineData("/health", true)]
    [InlineData("/healthy", false)]
    [InlineData("/api/health", false)]
    [InlineData("/api/vendas", false)]
    public void Reconhece_rotas_de_saude(string caminho, bool esperado) =>
        Assert.Equal(esperado, NivelDeLog.EhRotaDeSaude(new PathString(caminho)));
}

public class FormatoDeLogTests
{
    [Theory]
    [InlineData("Production", null, true)]
    [InlineData("Development", null, false)]
    [InlineData("Testing", null, false)]
    [InlineData("Development", "json", true)]
    [InlineData("Production", "texto", false)]
    [InlineData("Production", "JSON", true)]
    [InlineData("Production", "", true)]
    public void Json_em_producao_ou_quando_pedido(string ambiente, string? variavel, bool esperado) =>
        Assert.Equal(esperado, FormatoDeLog.UsarJson(ambiente, variavel));
}
