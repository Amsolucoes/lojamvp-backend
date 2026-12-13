using LojaApi.Domain.Financeiro;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// "Já lançado": a movimentação do extrato é de um lançamento que JÁ está pago no sistema. Só liga a linha a ele (para não lançar duas vezes);
// não altera o lançamento nem o saldo.
public class MarcarLinhaExtratoJaLancadoCommandHandler(IExtratoRepository extrato) : ICommandHandler<MarcarLinhaExtratoJaLancadoCommand>
{
    public async Task<Resultado<object>> HandleAsync(MarcarLinhaExtratoJaLancadoCommand command)
    {
        var (lojaIdOuNulo, linhaId, req, usuarioId, usuarioNome) = command;
        if (lojaIdOuNulo is not { } lojaId) return Resultado.Invalido("Loja não encontrada.");

        var linha = await extrato.ObterLinhaAsync(linhaId, lojaId);
        if (linha is null) return Resultado.NaoEncontrado(ExtratoApoio.LinhaNaoEncontrada);
        var erro = ExtratoRegras.ValidarPodeDecidir(linha.Status);
        if (erro is not null) return Resultado.Invalido(erro);

        var lanc = (await extrato.ListarLancamentosPorIdsAsync([req.LancamentoId], lojaId)).FirstOrDefault();
        if (lanc is null) return Resultado.NaoEncontrado(ExtratoApoio.LancamentoNaoEncontrado);
        if (lanc.Status != "pago") return Resultado.Invalido("Este lançamento ainda não está pago. Use \"Confirmar\" para pagá-lo com esta linha.");
        if (lanc.Tipo != ExtratoRegras.TipoDoLancamento(linha.Valor)) return Resultado.Invalido("O tipo do lançamento (pagar/receber) não combina com esta linha do extrato.");
        if (lanc.NaoAfetaSaldo) return Resultado.Invalido("Este lançamento não afeta o saldo da conta, então não representa esta movimentação.");
        if (lanc.ContaBancariaId != linha.ContaBancariaId) return Resultado.Invalido("Este lançamento está em outra conta bancária.");
        erro = ExtratoSugestaoRegras.ValidarValorParaConciliar(lanc.Valor, linha.Valor);
        if (erro is not null) return Resultado.Invalido(erro);
        if ((await extrato.ListarLancamentosJaLigadosAsync([lanc.Id], lojaId, linha.Id)).Count > 0)
            return Resultado.Invalido("Este lançamento já está ligado a outra linha do extrato.");

        ExtratoApoio.Decidir(linha, ExtratoRegras.Conciliada, ExtratoRegras.DecisaoJaLancado, lanc.Id, usuarioId, usuarioNome);
        await extrato.SalvarAsync();
        return Resultado.Ok(new { linha.Id, linha.Status, linha.LancamentoId });
    }
}
