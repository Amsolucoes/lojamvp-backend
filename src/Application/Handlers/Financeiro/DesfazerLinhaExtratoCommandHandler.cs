using LojaApi.Domain.Financeiro;
using LojaApi.Models;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// Desfaz a decisão de uma linha: volta a "pendente". Se a decisão pagou um lançamento, ele volta a pendente (e à conta de antes);
// se criou um lançamento, ele é removido. Se o lançamento foi alterado depois, recusa (para não perder a alteração).
// Pagamento de fatura: desfaz o adiantamento, ou volta a fatura para pendente (mesma regra de "desfazer" em Cartões, que também apaga as parcelas
// ainda abertas); recusa se a fatura mudou depois ou se alguma parcela já foi paga. Transferência registrada pela linha: apaga os dois lados
// (recusa se mudaram); transferência que já existia: só solta a linha.
// Ligar a "já lançado" e ignorar não mexeram em nada, então só soltam a linha.
public class DesfazerLinhaExtratoCommandHandler(IExtratoRepository extrato, ILancamentosRepository lancamentos, IFaturasRepository faturas, ICommandHandler<PagarFaturaCommand> pagarFatura)
    : ICommandHandler<DesfazerLinhaExtratoCommand>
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

        if (linha.Decisao == ExtratoRegras.DecisaoFatura) return await DesfazerFaturaAsync(linha, lojaId);

        if (linha.Decisao == ExtratoRegras.DecisaoTransferiu && linha.TransferenciaGrupoId is { } grupoId)
        {
            var ajustes = await extrato.ListarAjustesDoGrupoAsync(grupoId, lojaId);   // sumiram (excluídos)? então não há o que reverter
            if (ajustes.Count > 0)
            {
                if ((await extrato.ListarLadosDeTransferenciaLigadosAsync([grupoId], lojaId, linha.Id)).Count > 0)
                    return Resultado.Conflito("A outra ponta desta transferência (no extrato da outra conta) está ligada a ela. Desfaça aquela linha primeiro.");
                var valor = Math.Abs(linha.Valor);
                if (ajustes.Count != 2 || ajustes.Any(a => a.Valor != valor) || ajustes.Select(a => a.Tipo).Order().SequenceEqual(["entrada", "saida"]) is false)
                    return Resultado.Conflito(ExtratoRegras.MsgTransferenciaAlterada);
                extrato.Remover(ajustes);
            }
        }

        ExtratoApoio.LimparDecisao(linha);
        await extrato.SalvarAsync();
        return Resultado.Ok(new { linha.Id, linha.Status });
    }

    private async Task<Resultado<object>> DesfazerFaturaAsync(ExtratoLinha linha, Guid lojaId)
    {
        // Antecipação: era só um adiantamento na fatura
        if (linha.AntecipadoId is { } antecipadoId)
        {
            var antecipado = await faturas.ObterAntecipadoAsync(antecipadoId, lojaId);
            if (antecipado is not null)
            {
                if (antecipado.Valor != Math.Abs(linha.Valor)) return Resultado.Conflito(ExtratoRegras.MsgFaturaAlterada);
                faturas.Remover(antecipado);
            }
            ExtratoApoio.LimparDecisao(linha);
            await extrato.SalvarAsync();
            return Resultado.Ok(new { linha.Id, linha.Status });
        }

        var fatura = linha.FaturaCartaoId is { } faturaId ? (await faturas.ListarFaturasPorIdsAsync([faturaId])).FirstOrDefault(f => f.LojaId == lojaId) : null;
        if (fatura is null)   // a fatura sumiu: não há o que reverter
        {
            ExtratoApoio.LimparDecisao(linha);
            await extrato.SalvarAsync();
            return Resultado.Ok(new { linha.Id, linha.Status });
        }

        if (fatura.Status != linha.FaturaStatus || fatura.ValorPago != (linha.FaturaValorPago ?? 0m)) return Resultado.Conflito(ExtratoRegras.MsgFaturaAlterada);
        if (fatura.Status == "financiada" && (await faturas.ListarParcelasDaFaturaAsync(fatura.Id)).Any(p => p.Status != "pendente"))
            return Resultado.Conflito("Alguma parcela deste parcelamento já foi paga. Para não perder isso, ajuste a fatura direto em Cartões e depois use \"Ignorar\" nesta linha.");

        ExtratoApoio.LimparDecisao(linha);
        // O handler de "Pagar fatura" desfaz e grava, no mesmo SaveChanges, esta linha junto
        var pedido = new PagarFaturaRequest("desfazer", null, null, null, null);
        var resultado = await pagarFatura.HandleAsync(new PagarFaturaCommand(lojaId, fatura.CartaoCreditoId, fatura.MesReferencia.Year, fatura.MesReferencia.Month, pedido));
        return resultado.Sucesso ? Resultado.Ok(new { linha.Id, linha.Status }) : resultado;
    }
}
