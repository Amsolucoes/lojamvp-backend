using Microsoft.Extensions.Logging;

namespace LojaApi.Observabilidade;

public static class NivelDeLog
{
    // 5xx = Error, 4xx = Warning, resto = Information. Health check sempre em Debug (não polui o Railway).
    public static LogLevel PorStatus(int status, bool rotaDeSaude) =>
        rotaDeSaude ? LogLevel.Debug
        : status >= 500 ? LogLevel.Error
        : status >= 400 ? LogLevel.Warning
        : LogLevel.Information;

    public static bool EhRotaDeSaude(PathString caminho) => caminho.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase);
}

public static class FormatoDeLog
{
    // JSON em produção (o Railway lê o stdout); texto legível no desenvolvimento. LOG_FORMATO=json|texto força um dos dois.
    public static bool UsarJson(string ambiente, string? variavel) =>
        string.IsNullOrWhiteSpace(variavel)
            ? string.Equals(ambiente, "Production", StringComparison.OrdinalIgnoreCase)
            : string.Equals(variavel.Trim(), "json", StringComparison.OrdinalIgnoreCase);
}
