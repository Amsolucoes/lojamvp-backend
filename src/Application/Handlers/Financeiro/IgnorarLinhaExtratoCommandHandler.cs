using LojaApi.Domain.Financeiro;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// Ignora a linha (ex.: transferência entre contas suas, fatura de cartão que já foi lançada em outro lugar). Nada no Financeiro muda.
public class IgnorarLinhaExtratoCommandHandler(IExtratoRepository extrato) : ICommandHandler<IgnorarLinhaExtratoCommand>
{
    public async Task<Resultado<object>> HandleAsync(IgnorarLinhaExtratoCommand command)
    {
        var (lojaIdOuNulo, linhaId, usuarioId, usuarioNome) = command;
        if (lojaIdOuNulo is not { } lojaId) return Resultado.Invalido("Loja não encontrada.");

        var linha = await extrato.ObterLinhaAsync(linhaId, lojaId);
        if (linha is null) return Resultado.NaoEncontrado(ExtratoApoio.LinhaNaoEncontrada);
        var erro = ExtratoRegras.ValidarPodeDecidir(linha.Status);
        if (erro is not null) return Resultado.Invalido(erro);

        ExtratoApoio.Decidir(linha, ExtratoRegras.Ignorada, ExtratoRegras.DecisaoIgnorou, null, usuarioId, usuarioNome);
        await extrato.SalvarAsync();
        return Resultado.Ok(new { linha.Id, linha.Status });
    }
}
