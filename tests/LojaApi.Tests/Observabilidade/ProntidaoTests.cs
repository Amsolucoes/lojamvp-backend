using LojaApi.Data;
using LojaApi.Observabilidade;
using Microsoft.EntityFrameworkCore;

namespace LojaApi.Tests.Observabilidade;

public class ProntidaoTests
{
    [Fact]
    public async Task Banco_inalcancavel_devolve_falso_rapido_sem_lancar()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=x;Username=u;Password=segredo-secreto;Timeout=1").Options;
        await using var db = new AppDbContext(opcoes);

        var inicio = DateTime.UtcNow;
        var ok = await new VerificadorProntidaoPostgres(db).VerificarAsync(TimeSpan.FromSeconds(3), CancellationToken.None);

        Assert.False(ok);
        Assert.True(DateTime.UtcNow - inicio < TimeSpan.FromSeconds(10));
    }

    [FatoIntegracao]
    public async Task Banco_de_verdade_devolve_verdadeiro()
    {
        var conexao = $"{Environment.GetEnvironmentVariable(ApiFixture.VariavelDoBanco)!.TrimEnd(';')};Database=postgres";
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(conexao).Options;
        await using var db = new AppDbContext(opcoes);

        Assert.True(await new VerificadorProntidaoPostgres(db).VerificarAsync(TimeSpan.FromSeconds(3), CancellationToken.None));
    }
}
