using LojaApi.Shared.Application;

namespace LojaApi.Application.Plataforma;

// A loja liga ou desliga a foto do produto na tela do caixa.
public class ConfigurarExibirFotoNoCaixaCommandHandler(IPlataformaRepository repositorio) : ICommandHandler<ConfigurarExibirFotoNoCaixaCommand>
{
    public async Task<Resultado<object>> HandleAsync(ConfigurarExibirFotoNoCaixaCommand command)
    {
        var (lojaId, req) = command;
        if (lojaId is null) return Resultado.NaoEncontrado();

        var loja = await repositorio.ObterLojaAsync(lojaId.Value);
        if (loja is null) return Resultado.NaoEncontrado();

        loja.ExibirFotoNoCaixa = req.Exibir;
        loja.AtualizadoEm = DateTime.UtcNow;
        await repositorio.SalvarAsync();

        return Resultado.Ok(new ExibirFotoNoCaixaDto(loja.ExibirFotoNoCaixa));
    }
}
