using LojaApi.Shared.Application;

namespace LojaApi.Application.Plataforma;

// O assinante troca o próprio e-mail de login (confirma a senha; o e-mail fica minúsculo e sem espaços) e precisa confirmar o novo e-mail.
public class TrocarMeuEmailCommandHandler(IPlataformaRepository repositorio, EmissorDeConfirmacaoDeEmail confirmacao) : ICommandHandler<TrocarMeuEmailCommand>
{
    public async Task<Resultado<object>> HandleAsync(TrocarMeuEmailCommand command)
    {
        var (usuarioId, req, _) = command;
        var usuario = await repositorio.ObterUsuarioAsync(usuarioId);
        if (usuario is null) return Resultado.NaoEncontrado("Usuário não encontrado.");

        if (!BCrypt.Net.BCrypt.Verify(req.SenhaAtual, usuario.SenhaHash))
            return Resultado.Invalido("Senha atual incorreta.");

        var novoEmail = req.NovoEmail?.Trim().ToLower();
        if (string.IsNullOrWhiteSpace(novoEmail) || !novoEmail.Contains('@'))
            return Resultado.Invalido("E-mail inválido.");

        if (await repositorio.EmailDeUsuarioExisteAsync(novoEmail, usuario.Id))
            return Resultado.Conflito("Este e-mail já está em uso.");

        // O novo e-mail volta a exigir confirmação (a sessão atual continua; o próximo login só entra depois de confirmar)
        usuario.Email = novoEmail;
        usuario.EmailConfirmadoEm = null;
        await repositorio.SalvarAsync();
        await confirmacao.EmitirAsync(usuario, command.Ip);
        return Resultado.Ok(new MensagemDto("E-mail atualizado. Enviamos um link de confirmação para o novo e-mail: confirme para entrar no próximo login."));
    }
}
