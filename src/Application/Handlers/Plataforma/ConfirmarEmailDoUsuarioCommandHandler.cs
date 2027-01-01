using LojaApi.Shared.Application;

namespace LojaApi.Application.Plataforma;

// O superadmin marca o e-mail de um usuário como confirmado (contas de teste, suporte). Quem já está confirmado continua com a data original.
public class ConfirmarEmailDoUsuarioCommandHandler(IPlataformaRepository repositorio) : ICommandHandler<ConfirmarEmailDoUsuarioCommand>
{
    public async Task<Resultado<object>> HandleAsync(ConfirmarEmailDoUsuarioCommand command)
    {
        var usuario = await repositorio.ObterUsuarioAsync(command.UsuarioId);
        if (usuario is null) return Resultado.NaoEncontrado("Usuário não encontrado.");

        usuario.EmailConfirmadoEm ??= DateTime.UtcNow;
        foreach (var pendente in await repositorio.ListarConfirmacoesPendentesAsync(usuario.Id))
            pendente.InvalidadoEm = DateTime.UtcNow;
        await repositorio.SalvarAsync();
        return Resultado.Ok(new MensagemDto("E-mail confirmado."));
    }
}
