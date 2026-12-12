using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace LojaApi.Tests.Suporte;

// Guarda tudo que a API loga (mensagem, propriedades e escopos como estavam NA HORA do log), para os testes conferirem.
public sealed class ProvedorDeLogsEmMemoria : ILoggerProvider, ISupportExternalScope
{
    public sealed record Registro(string Categoria, LogLevel Nivel, string Mensagem, Exception? Excecao,
        IReadOnlyDictionary<string, string?> Propriedades)
    {
        public string? Prop(string nome) => Propriedades.TryGetValue(nome, out var v) ? v : null;
        public string Tudo => $"{Mensagem} {Excecao} " + string.Join(" ", Propriedades.Select(p => $"{p.Key}={p.Value}"));
    }

    private readonly ConcurrentQueue<Registro> _registros = new();
    private IExternalScopeProvider _escopos = new LoggerExternalScopeProvider();

    public IReadOnlyList<Registro> Registros => _registros.ToArray();

    public ILogger CreateLogger(string categoria) => new Logger(this, categoria);
    public void SetScopeProvider(IExternalScopeProvider provider) => _escopos = provider;
    public void Dispose() { }

    private sealed class Logger(ProvedorDeLogsEmMemoria pai, string categoria) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => pai._escopos.Push(state);
        public bool IsEnabled(LogLevel nivel) => nivel != LogLevel.None;

        public void Log<TState>(LogLevel nivel, EventId id, TState estado, Exception? ex, Func<TState, Exception?, string> formatador)
        {
            var props = new Dictionary<string, string?>();
            if (estado is IEnumerable<KeyValuePair<string, object?>> kvs)
                foreach (var kv in kvs) props[kv.Key] = kv.Value?.ToString();
            // Escopos são lidos agora (e não depois): é como o formatador JSON do console faz.
            pai._escopos.ForEachScope((escopo, dic) =>
            {
                if (escopo is IEnumerable<KeyValuePair<string, object>> kvsEscopo)
                    foreach (var kv in kvsEscopo) dic[kv.Key] = kv.Value?.ToString();
            }, props);
            pai._registros.Enqueue(new Registro(categoria, nivel, formatador(estado, ex), ex, props));
        }
    }
}
