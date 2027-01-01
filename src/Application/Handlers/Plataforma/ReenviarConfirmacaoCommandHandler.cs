using LojaApi.Domain.Plataforma;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Plataforma;

// Reenvia o link de confirmação. SEMPRE responde a mesma mensagem (200), exista ou não o e-mail, para não revelar quem tem conta.
// Só envia se o e-mail existir, estiver ativo e ainda não confirmado, e dentro do limite (3 por hora por e-mail e 10 por hora por IP).
public class ReenviarConfirmacaoCommandHandler(IPlataformaRepository repositorio, EmissorDeConfirmacaoDeEmail confirmacao) : ICommandHandler<ReenviarConfirmacaoCommand>
{
    public async Task<Resultado<object>> HandleAsync(ReenviarConfirmacaoCommand command)
    {
        var resposta = Resultado.Ok(new MensagemDto(ConfirmacaoDeEmailRegras.MensagemReenvio));

        var email = ConfirmacaoDeEmailRegras.NormalizarEmail(command.Req.Email);
        if (email.Length == 0) return resposta;

        var usuario = await repositorio.ObterUsuarioAtivoPorEmailAsync(email);
        if (usuario is null || usuario.EmailConfirmadoEm is not null) return resposta;

        var desde = ConfirmacaoDeEmailRegras.InicioDaJanelaDeEnvios(DateTime.UtcNow);
        var doEmail = await repositorio.ContarConfirmacoesDoUsuarioDesdeAsync(usuario.Id, desde);
        var doIp = string.IsNullOrWhiteSpace(command.Ip) ? 0 : await repositorio.ContarConfirmacoesDoIpDesdeAsync(command.Ip.Trim(), desde);
        if (!ConfirmacaoDeEmailRegras.EnvioPermitido(doEmail, doIp)) return resposta;

        await confirmacao.EmitirAsync(usuario, command.Ip);
        return resposta;
    }
}
