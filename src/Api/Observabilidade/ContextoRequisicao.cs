using System.Collections;
using System.Security.Claims;

namespace LojaApi.Observabilidade;

// Dados da requisição em andamento que entram em todo log. A loja só é conhecida depois que ILojaAtual a resolve
// (o token só traz o id do usuário), por isso o escopo de log lê estes valores na hora de cada mensagem.
public sealed class ContextoRequisicao
{
    public string CorrelationId { get; set; } = "";
    public Guid? LojaId { get; set; }
}

// Escopo do ILogger: o formatador JSON do console grava cada par como propriedade de TODA mensagem da requisição.
internal sealed class EscopoDeLog(HttpContext http, ContextoRequisicao contexto) : IEnumerable<KeyValuePair<string, object>>
{
    public static Guid? UsuarioId(ClaimsPrincipal? usuario) =>
        Guid.TryParse(usuario?.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    public IEnumerator<KeyValuePair<string, object>> GetEnumerator()
    {
        yield return new("correlationId", contexto.CorrelationId);
        if (contexto.LojaId is { } loja) yield return new("lojaId", loja.ToString());
        if (UsuarioId(http.User) is { } usuario) yield return new("usuarioId", usuario.ToString());
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    // Usado pelo console em texto (desenvolvimento).
    public override string ToString() => string.Join(" ", this.Select(p => $"{p.Key}:{p.Value}"));
}
