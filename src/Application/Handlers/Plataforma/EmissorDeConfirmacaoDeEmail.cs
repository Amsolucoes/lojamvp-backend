using LojaApi.Domain.Plataforma;
using LojaApi.Models;
using Microsoft.Extensions.Logging;

namespace LojaApi.Application.Plataforma;

// Emite um pedido de confirmação de e-mail: invalida os pedidos pendentes do usuário, guarda só o hash do novo token e manda o link por e-mail.
// Falha no envio é registrada em log (não derruba o cadastro); quem chama recebe false e a pessoa pode pedir o reenvio.
public class EmissorDeConfirmacaoDeEmail(IPlataformaRepository repositorio, INotificadorDeConfirmacaoDeEmail notificador, ILogger<EmissorDeConfirmacaoDeEmail> logger)
{
    private const int TamanhoMaximoDoIp = 45;

    public async Task<bool> EmitirAsync(Usuario usuario, string? ip)
    {
        var agora = DateTime.UtcNow;
        var token = ConfirmacaoDeEmailRegras.NovoToken();

        foreach (var pendente in await repositorio.ListarConfirmacoesPendentesAsync(usuario.Id))
            pendente.InvalidadoEm = agora;

        repositorio.Adicionar(new ConfirmacaoEmail
        {
            UsuarioId = usuario.Id,
            TokenHash = ConfirmacaoDeEmailRegras.HashDoToken(token),
            CriadoEm = agora,
            ExpiraEm = ConfirmacaoDeEmailRegras.ExpiraEm(agora),
            Ip = string.IsNullOrWhiteSpace(ip) ? null : ip.Trim()[..Math.Min(ip.Trim().Length, TamanhoMaximoDoIp)],
        });
        await repositorio.SalvarAsync();

        try
        {
            await notificador.EnviarAsync(usuario, token);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Erro ao enviar o e-mail de confirmação para o usuário {UsuarioId}.", usuario.Id);
            return false;
        }
    }
}
