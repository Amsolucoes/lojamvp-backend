using LojaApi.Domain.Plataforma;
using LojaApi.Shared.Application;
using Microsoft.Extensions.Logging;

namespace LojaApi.Application.Plataforma;

// Confirma o e-mail pelo token do link: confere o hash (em tempo constante), a validade de 24 horas e o uso único. Já devolve o login (a pessoa entra direto).
// Token inexistente, expirado, já usado ou invalidado: a mesma mensagem genérica, sem dizer o motivo. Ao confirmar, avisa a equipe com uma mensagem curta (sem link nem token).
public class ConfirmarEmailCommandHandler(IPlataformaRepository repositorio, IGeradorDeToken geradorDeToken, INotificadorDeCadastro notificador,
    ILogger<ConfirmarEmailCommandHandler> logger) : ICommandHandler<ConfirmarEmailCommand>
{
    public async Task<Resultado<object>> HandleAsync(ConfirmarEmailCommand command)
    {
        var token = command.Req.Token?.Trim() ?? "";
        if (token.Length == 0) return Resultado.Invalido(ConfirmacaoDeEmailRegras.MensagemLinkInvalido);

        var hash = ConfirmacaoDeEmailRegras.HashDoToken(token);
        var pedido = await repositorio.ObterConfirmacaoPorHashAsync(hash);
        var agora = DateTime.UtcNow;

        if (pedido?.Usuario is not { Ativo: true } usuario
            || !ConfirmacaoDeEmailRegras.TokenConfere(token, pedido.TokenHash)
            || !ConfirmacaoDeEmailRegras.PedidoValido(pedido.UsadoEm is not null, pedido.InvalidadoEm is not null, ConfirmacaoDeEmailRegras.Expirado(pedido.ExpiraEm, agora)))
            return Resultado.Invalido(ConfirmacaoDeEmailRegras.MensagemLinkInvalido);

        pedido.UsadoEm = agora;
        usuario.EmailConfirmadoEm ??= agora;
        usuario.UltimoLoginEm = agora;
        await repositorio.SalvarAsync();

        // Aviso curto para a equipe (falha só vai para o log: a pessoa já confirmou)
        try
        {
            var vinculo = await repositorio.ObterVinculoAtivoAsync(usuario.Id);
            var loja = vinculo is null ? null : await repositorio.ObterLojaAsync(vinculo.LojaId);
            await notificador.NotificarEmailConfirmadoAsync(loja?.Nome ?? "(sem loja)", usuario);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Erro ao avisar a equipe que o e-mail foi confirmado ({UsuarioId}).", usuario.Id);
        }

        return Resultado.Ok(new LoginResponse(geradorDeToken.Gerar(usuario), usuario.Nome, usuario.Email, usuario.Role));
    }
}
