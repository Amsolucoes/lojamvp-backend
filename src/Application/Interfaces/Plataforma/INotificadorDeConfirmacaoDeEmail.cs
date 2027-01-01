using LojaApi.Models;

namespace LojaApi.Application.Plataforma;

// Porta: e-mail com o link de confirmação (botão para {FrontendUrl}/confirmar-email?token=...). Implementada na Infrastructure com o Resend.
public interface INotificadorDeConfirmacaoDeEmail
{
    Task EnviarAsync(Usuario usuario, string token);
}
