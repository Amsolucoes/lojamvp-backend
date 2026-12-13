using LojaApi.Domain.Financeiro;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// Desfaz a decisão de uma linha: volta a "pendente". Se a decisão pagou um lançamento, ele volta a pendente (e à conta de antes);
// se criou um lançamento, ele é removido. Se o lançamento foi alterado depois, recusa (para não perder a alteração).
// Ligar a "já lançado" e ignorar não mexeram em nada, então só soltam a linha.
public class DesfazerLinhaExtratoCommandHandler(IExtratoRepository extrato, ILancamentosRepository lancamentos) : ICommandHandler<DesfazerLinhaExtratoCommand>
{
    public async Task<Resultado<object>> HandleAsync(DesfazerLinhaExtratoCommand command)
    {
        var (lojaIdOuNulo, linhaId) = command;
        if (lojaIdOuNulo is not { } lojaId) return Resultado.Invalido("Loja não encontrada.");

        var linha = await extrato.ObterLinhaAsync(linhaId, lojaId);
        if (linha is null) return Resultado.NaoEncontrado(ExtratoApoio.LinhaNaoEncontrada);
        var erro = ExtratoRegras.ValidarPodeDesfazer(linha.Status);
        if (erro is not null) return Resultado.Invalido(erro);

        if (linha.Decisao is ExtratoRegras.DecisaoPagou or ExtratoRegras.DecisaoCriou && linha.LancamentoId is { } lancamentoId)
        {
            var lanc = await lancamentos.ObterAsync(lancamentoId, lojaId);   // sumiu (foi excluído no Financeiro)? então não há o que reverter
            if (lanc is not null)
            {
                if (!ExtratoRegras.LancamentoContinuaIgual(ExtratoApoio.Estado(lanc), ExtratoApoio.EstadoGravado(linha)))
                    return Resultado.Conflito(ExtratoRegras.MsgLancamentoAlterado);

                if (linha.Decisao == ExtratoRegras.DecisaoCriou) lancamentos.Remover(lanc);
                else
                {
                    LancamentoPagamento.MarcarComoPendente(lanc);
                    if (linha.ContaAnteriorId is { } contaAnterior) lanc.ContaBancariaId = contaAnterior;
                }
            }
        }

        ExtratoApoio.LimparDecisao(linha);
        await extrato.SalvarAsync();
        return Resultado.Ok(new { linha.Id, linha.Status });
    }
}
