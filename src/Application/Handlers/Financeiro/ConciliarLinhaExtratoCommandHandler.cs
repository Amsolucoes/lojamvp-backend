using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// Confirma UMA linha do extrato com um lançamento pendente que o usuário escolheu: o lançamento vira pago/recebido (mesma regra do botão Pagar/Receber,
// ver LancamentoPagamento), na conta do extrato e com a data da linha. Tudo num SaveChanges só.
public class ConciliarLinhaExtratoCommandHandler(IExtratoRepository extrato) : ICommandHandler<ConciliarLinhaExtratoCommand>
{
    public async Task<Resultado<object>> HandleAsync(ConciliarLinhaExtratoCommand command)
    {
        var (lojaIdOuNulo, linhaId, req, usuarioId, usuarioNome) = command;
        if (lojaIdOuNulo is not { } lojaId) return Resultado.Invalido("Loja não encontrada.");

        var linha = await extrato.ObterLinhaAsync(linhaId, lojaId);
        if (linha is null) return Resultado.NaoEncontrado(ExtratoApoio.LinhaNaoEncontrada);
        var lanc = (await extrato.ListarLancamentosPorIdsAsync([req.LancamentoId], lojaId)).FirstOrDefault();

        var erro = ExtratoApoio.Conciliar(linha, lanc, usuarioId, usuarioNome);
        if (erro is not null) return Resultado.Invalido(erro);

        await extrato.SalvarAsync();
        return Resultado.Ok(new { linha.Id, linha.Status, linha.LancamentoId });
    }
}
