using System.Text.RegularExpressions;

namespace LojaApi.Observabilidade;

// Identificador que liga o log de uma requisição, o erro no Sentry e a mensagem que o cliente vê no front.
public static partial class CorrelationId
{
    public const string Cabecalho = "X-Correlation-Id";

    // Só letras, números e - _ . : (até 64). Qualquer outra coisa é descartada: evita "injeção" de linhas falsas no log.
    [GeneratedRegex(@"^[A-Za-z0-9\-_.:]{1,64}$")]
    private static partial Regex Valido();

    public static string Resolver(string? recebido) =>
        recebido is not null && Valido().IsMatch(recebido) ? recebido : Guid.NewGuid().ToString("N");
}
