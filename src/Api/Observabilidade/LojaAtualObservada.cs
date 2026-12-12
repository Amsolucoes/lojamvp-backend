using System.Security.Claims;
using LojaApi.Shared.Application;
using Sentry;

namespace LojaApi.Observabilidade;

// Decorator: quando a loja do usuário é descoberta (já acontece em quase toda rota), anota no contexto de log
// e nas tags do Sentry. Não faz consulta extra ao banco.
public sealed class LojaAtualObservada(ILojaAtual interno, ContextoRequisicao contexto) : ILojaAtual
{
    public async Task<Guid?> ObterIdAsync(ClaimsPrincipal usuario)
    {
        var lojaId = await interno.ObterIdAsync(usuario);
        contexto.LojaId = lojaId;
        MarcarNoSentry(lojaId, EscopoDeLog.UsuarioId(usuario));
        return lojaId;
    }

    // Só ids (nunca nome/e-mail). Sem o SDK ligado (sem SENTRY_DSN) não faz nada.
    internal static void MarcarNoSentry(Guid? lojaId, Guid? usuarioId)
    {
        if (!SentrySdk.IsEnabled) return;
        SentrySdk.ConfigureScope(escopo =>
        {
            if (lojaId is { } l) escopo.SetTag("lojaId", l.ToString());
            if (usuarioId is { } u)
            {
                escopo.SetTag("usuarioId", u.ToString());
                escopo.User = new SentryUser { Id = u.ToString() };
            }
        });
    }
}
