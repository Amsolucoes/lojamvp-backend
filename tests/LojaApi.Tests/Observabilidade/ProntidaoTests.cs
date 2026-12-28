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

    // A primeira consulta de um processo é "fria": monta o modelo do EF, abre a conexão e compila código (JIT). Isso leva de ~1 s a mais de 3 s quando
    // a máquina está ocupada (no CI, o ApiFixture sobe a API em paralelo), e o limite da checagem é de 3 s. Por isso o teste primeiro AQUECE o banco,
    // esperando-o responder com retentativas (até 30 s no total, a cada 500 ms) e, se não responder, falha dizendo o último erro. Só depois afirma
    // que a checagem de prontidão (com o limite normal de 3 s) devolve verdadeiro: ela continua sendo exigida de verdade.
    [FatoIntegracao]
    public async Task Banco_de_verdade_devolve_verdadeiro()
    {
        var conexao = $"{Environment.GetEnvironmentVariable(ApiFixture.VariavelDoBanco)!.TrimEnd(';')};Database=postgres";
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(conexao).Options;
        await using var db = new AppDbContext(opcoes);

        await AguardarBancoAsync(db, TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(500));

        Assert.True(await new VerificadorProntidaoPostgres(db).VerificarAsync(TimeSpan.FromSeconds(3), CancellationToken.None),
            "O banco respondeu ao aquecimento, mas a checagem de prontidão devolveu falso.");
    }

    // Espera o banco responder a uma consulta trivial, tentando de novo a cada "intervalo" até "limiteTotal". Cada tentativa pode demorar o quanto
    // precisar (é a que paga o custo da primeira consulta); só o total é limitado. Falha com a quantidade de tentativas e o último erro.
    private static async Task AguardarBancoAsync(AppDbContext db, TimeSpan limiteTotal, TimeSpan intervalo)
    {
        using var cts = new CancellationTokenSource(limiteTotal);
        Exception? ultimoErro = null;
        var tentativas = 0;
        var inicio = DateTime.UtcNow;

        while (!cts.IsCancellationRequested)
        {
            tentativas++;
            try
            {
                await db.Database.SqlQueryRaw<int>("SELECT 1 AS \"Value\"").ToListAsync(cts.Token);
                return;
            }
            catch (Exception ex)
            {
                ultimoErro = ex;
                try { await Task.Delay(intervalo, cts.Token); } catch (OperationCanceledException) { /* acabou o tempo: cai na falha abaixo */ }
            }
        }

        Assert.Fail($"O banco não respondeu em {(DateTime.UtcNow - inicio).TotalSeconds:0.#} s ({tentativas} tentativa(s)). Último erro: {ErroDeOrigem(ultimoErro)}");
    }

    // O EF embrulha a falha ("likely due to a transient failure"); o que ajuda a diagnosticar é a exceção de origem (ex.: "Connection refused")
    private static string ErroDeOrigem(Exception? erro)
    {
        var origem = erro?.GetBaseException();
        return origem is null ? "(nenhum)" : $"{origem.GetType().Name}: {origem.Message}";
    }
}
