using LojaApi.Domain.Financeiro;
using LojaApi.Models;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// Parcela o saldo rotativo que um pagamento parcial deixou na próxima fatura ("Saldo rotativo (fatura XXX) + juros"), sem precisar pagar a fatura:
// o usuário informa a quantidade, o mês da 1ª parcela e o VALOR DE CADA PARCELA (o que o banco cobrou; nenhum juros é calculado aqui).
// O item do saldo é trocado por N compras parceladas do cartão, uma por fatura, então cada fatura futura soma só a sua parcela.
public class ParcelarSaldoRotativoCommandHandler(ICartoesRepository cartoes, IFaturasRepository faturas) : ICommandHandler<ParcelarSaldoRotativoCommand>
{
    public async Task<Resultado<object>> HandleAsync(ParcelarSaldoRotativoCommand command)
    {
        var (lojaIdOuNulo, compraId, req) = command;
        if (lojaIdOuNulo is not { } lojaId) return Resultado.NaoEncontrado();
        var saldo = await cartoes.ObterCompraAsync(compraId, lojaId);
        if (saldo?.CartaoCredito is not { } cartao) return Resultado.NaoEncontrado();
        if (!saldo.EhJurosRotativo) return Resultado.Invalido("Só o saldo rotativo da fatura pode ser parcelado.");

        if (!FaturaRegras.TotalDeParcelasDoFinanciamentoValido(req.TotalParcelas)) return Resultado.Invalido("Escolha entre 2 e 24 parcelas.");
        if (!ParcelamentoDoSaldoRegras.ValorDaParcelaValido(req.ValorParcela, req.TotalParcelas)) return Resultado.Invalido("Informe o valor de cada parcela: maior que zero, em centavos.");

        var primeiroMes = new DateTime(req.PrimeiraParcela.Year, req.PrimeiraParcela.Month, 1);
        if (!ParcelamentoDoSaldoRegras.PrimeiroMesValido(cartao.DiaFechamento, cartao.DiaVencimento, primeiroMes, DateTime.UtcNow))
            return Resultado.Invalido("A 1ª parcela precisa cair numa fatura que ainda não fechou.");

        // A fatura onde o saldo está não pode já ter sido paga, paga em parte nem financiada (senão o valor já foi tratado por ela)
        var statusDasFaturas = await faturas.ListarStatusDasFaturasAsync(cartao.Id);
        var faturaDoSaldo = CartaoRegras.VencimentoDaFaturaDaCompra(cartao.DiaFechamento, cartao.DiaVencimento, saldo.DataCompra);
        if (!ParcelamentoDoSaldoRegras.FaturaPermiteParcelar(statusDasFaturas.GetValueOrDefault((faturaDoSaldo.Year, faturaDoSaldo.Month))))
            return Resultado.Invalido("A fatura onde está este saldo já foi paga, paga em parte ou parcelada. Desfaça o pagamento antes de parcelar o saldo.");

        // Nenhuma parcela pode cair numa fatura já paga, paga em parte ou financiada
        for (int i = 0; i < req.TotalParcelas; i++)
        {
            var mes = primeiroMes.AddMonths(i);
            if (!ParcelamentoDoSaldoRegras.FaturaPermiteParcelar(statusDasFaturas.GetValueOrDefault((mes.Year, mes.Month))))
                return Resultado.Invalido($"A fatura de {FaturaRegras.AbreviacaoDoMes(mes.Month)}/{mes.Year} já foi paga, paga em parte ou parcelada. Escolha outra 1ª parcela ou menos parcelas.");
        }

        var grupoId = Guid.NewGuid();
        var observacao = ParcelamentoDoSaldoRegras.ObservacaoDoParcelamento(saldo.Valor, req.TotalParcelas, req.ValorParcela);
        for (int i = 0; i < req.TotalParcelas; i++)
        {
            cartoes.Adicionar(new LancamentoCartao
            {
                LojaId = lojaId,
                CartaoCreditoId = cartao.Id,
                Descricao = ParcelamentoDoSaldoRegras.DescricaoDaParcela(cartao.Nome, i + 1, req.TotalParcelas),
                Valor = req.ValorParcela,
                DataCompra = ParcelamentoDoSaldoRegras.DataDaParcela(cartao.DiaFechamento, cartao.DiaVencimento, primeiroMes, i),
                Modo = "parcelada",
                GrupoParcelamentoId = grupoId,
                NumeroParcela = i + 1,
                TotalParcelas = req.TotalParcelas,
                CategoriaId = saldo.CategoriaId,
                Observacao = observacao,
            });
        }
        cartoes.Remover(saldo);

        await cartoes.SalvarAsync();

        var total = ParcelamentoDoSaldoRegras.TotalDoParcelamento(req.ValorParcela, req.TotalParcelas);
        return Resultado.Ok(new
        {
            grupoParcelamentoId = grupoId,
            totalParcelas = req.TotalParcelas,
            valorParcela = req.ValorParcela,
            total,
            saldoOriginal = saldo.Valor,
            juros = ParcelamentoDoSaldoRegras.JurosDoParcelamento(saldo.Valor, total),
        });
    }
}
