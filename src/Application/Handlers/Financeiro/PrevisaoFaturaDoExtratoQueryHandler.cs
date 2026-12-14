using LojaApi.Domain.Financeiro;
using LojaApi.Shared.Application;
using static LojaApi.Domain.Financeiro.ExtratoCartaoTransferenciaRegras;

namespace LojaApi.Application.Financeiro;

// Prévia (só leitura) do pagamento de fatura a partir de uma linha do extrato: qual fatura (a de vencimento mais perto da data da linha, ou a escolhida),
// quanto falta pagar, e as faturas vizinhas para trocar de mês. Serve para a tela mostrar "sobra R$ X para parcelar" antes de o usuário confirmar.
public class PrevisaoFaturaDoExtratoQueryHandler(IExtratoRepository extrato, ICartoesRepository cartoes, IFaturasRepository faturas) : IQueryHandler<PrevisaoFaturaDoExtratoQuery>
{
    public async Task<Resultado<object>> HandleAsync(PrevisaoFaturaDoExtratoQuery query)
    {
        var (lojaIdOuNulo, linhaId, cartaoId, anoPedido, mesPedido) = query;
        if (lojaIdOuNulo is not { } lojaId) return Resultado.Invalido("Loja não encontrada.");
        var linha = await extrato.ObterLinhaAsync(linhaId, lojaId);
        if (linha is null) return Resultado.NaoEncontrado(ExtratoApoio.LinhaNaoEncontrada);
        var cartao = await cartoes.ObterCartaoAsync(cartaoId, lojaId);
        if (cartao is null) return Resultado.NaoEncontrado("Cartão não encontrado.");

        var (ano, mes) = anoPedido is { } a && mesPedido is { } m && m is >= 1 and <= 12 && a is >= 2000 and <= 2100 ? (a, m) : MesSugeridoDaFatura(cartao.DiaVencimento, linha.Data);
        var situacao = await FaturaDoExtratoApoio.CalcularAsync(faturas, cartao, ano, mes);
        var status = situacao.Fatura?.Status ?? "pendente";

        var estados = await faturas.ListarStatusDasFaturasAsync(cartao.Id);
        var meses = new[] { -1, 0, 1 }.Select(d => new DateTime(ano, mes, 1).AddMonths(d)).Select(x => new
        {
            ano = x.Year, mes = x.Month, vencimento = CartaoRegras.VencimentoDaFatura(cartao.DiaVencimento, x.Year, x.Month),
            status = estados.TryGetValue((x.Year, x.Month), out var s) ? s : "pendente",
        }).ToList();

        var valor = Math.Abs(linha.Valor);
        var formaSugerida = Math.Abs(situacao.Devido - valor) <= ExtratoSugestaoRegras.ToleranciaMinima && situacao.Devido > 0 ? ModoTotal
            : valor < situacao.Devido ? ModoParcelado : ModoAntecipado;

        return Resultado.Ok(new
        {
            cartaoId = cartao.Id, cartaoNome = cartao.Nome, taxaJurosMensal = cartao.TaxaJurosMensal, ano, mes, vencimento = situacao.Vencimento, status,
            totalCompras = situacao.TotalCompras, antecipado = situacao.Antecipado, parcelasDoMes = situacao.ParcelasDoMes, devido = situacao.Devido,
            valorDoExtrato = valor, formaSugerida, meses,
        });
    }
}
