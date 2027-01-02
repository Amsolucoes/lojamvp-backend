using LojaApi.Domain.Financeiro;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// Contas a Pagar unificado: lançamentos a pagar do período + as faturas dos cartões que vencem nele (agrupadas, uma linha por fatura,
// ou detalhadas, uma linha por compra e por parcela de financiamento), ordenados pelo vencimento.
// As parcelas de financiamento de faturas antigas que vencem no mês SEMPRE entram na fatura do cartão, nunca como linha avulsa.
public class PagarUnificadoQueryHandler(IContasAPagarConsultas consultas, CorrecaoDeFinanciamentos correcao) : IQueryHandler<PagarUnificadoQuery>
{
    public async Task<Resultado<object>> HandleAsync(PagarUnificadoQuery query)
    {
        var (lojaIdOuNulo, ano, mes, modo, de, ate, incluirFaturasPagas, pelaDataDoPagamento) = query;
        if (lojaIdOuNulo is not { } lojaId) return Resultado.Ok(Array.Empty<object>());

        await correcao.CorrigirAsync(lojaId);

        var (inicioMes, fimMes) = ContasAPagarRegras.PeriodoConsultado(ano, mes, de, ate, DateTime.UtcNow);

        // Com a opção, a conta paga vale pelo dia do pagamento e a pendente pelo vencimento; a lista é ordenada pelo dia exibido
        var lancamentos = (await consultas.ListarAPagarAsync(lojaId, inicioMes, fimMes, pelaDataDoPagamento))
            .Where(l => ContasAPagarRegras.EntraNoPeriodo(pelaDataDoPagamento, l.Status, l.Vencimento, l.PagoEm, inicioMes, fimMes))
            .Select(l => (Vencimento: ContasAPagarRegras.DataNoPeriodo(pelaDataDoPagamento, l.Status, l.Vencimento, l.PagoEm), Linha: (object)new
            {
                l.Id,
                descricao = l.Descricao,
                observacao = l.Observacao,
                categoriaNome = l.CategoriaNome,
                categoriaId = l.CategoriaId,
                contaBancariaId = l.ContaBancariaId,
                modo = l.Modo,
                avisar = l.Avisar,
                valor = l.Valor,
                vencimento = l.Vencimento,
                status = l.Status,
                pagoEm = l.PagoEm,
                formaPagamento = l.FormaPagamento,
                numeroParcela = l.NumeroParcela,
                totalParcelas = l.TotalParcelas,
                tags = l.Tags,
                origem = "avulso",
                cartaoId = (Guid?)null,
                cartaoNome = (string?)null,
            }))
            .ToList();

        var cartoes = await consultas.ListarCartoesAtivosAsync(lojaId);
        var mesesParaChecar = ContasAPagarRegras.MesesDoPeriodo(inicioMes, fimMes);

        // Itens, faturas, antecipados e parcelas de todos os cartões são carregados de uma vez para todo o período
        var itensTodos = new List<ItemDeCartaoDto>();
        var parcelasFinanciamento = new List<ParcelaDoCartaoDto>();
        var dados = new DadosDeCartoes();
        if (cartoes.Count > 0 && mesesParaChecar.Count > 0)
        {
            var cartaoIds = cartoes.Select(c => c.Id).ToList();
            var primeiroMes = new DateTime(mesesParaChecar[0].Ano, mesesParaChecar[0].Mes, 1, 0, 0, 0, DateTimeKind.Utc);
            var ultimo = mesesParaChecar[^1];
            var aposUltimoMes = new DateTime(ultimo.Ano, ultimo.Mes, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1);

            itensTodos = await consultas.ListarItensDeCartaoAsync(cartaoIds, primeiroMes.AddMonths(-1), aposUltimoMes);
            parcelasFinanciamento = await consultas.ListarParcelasDeFinanciamentoAsync(cartaoIds, primeiroMes, aposUltimoMes);
            dados = await DadosDeCartoes.CarregarAsync(consultas, cartaoIds, primeiroMes, aposUltimoMes);
        }

        var linhasCartao = new List<(DateTime Vencimento, object Linha)>();
        foreach (var cartao in cartoes)
            foreach (var (anoC, mesC) in mesesParaChecar)
            {
                var vencimentoFatura = CartaoRegras.VencimentoDaFatura(cartao.DiaVencimento, anoC, mesC);
                if (vencimentoFatura < inicioMes || vencimentoFatura >= fimMes) continue;
                var (inicio, fim) = CartaoRegras.CicloDaFatura(cartao.DiaFechamento, vencimentoFatura);

                var itensCiclo = itensTodos
                    .Where(l => l.CartaoId == cartao.Id && l.DataCompra.Date >= inicio.Date && l.DataCompra.Date <= fim.Date)
                    .OrderBy(l => l.DataCompra)
                    .ToList();
                var parcelasDoMes = parcelasFinanciamento
                    .Where(l => l.CartaoOrigemId == cartao.Id && l.Vencimento.Year == anoC && l.Vencimento.Month == mesC)
                    .ToList();

                if (itensCiclo.Count == 0 && parcelasDoMes.Count == 0) continue;

                var faturaExistente = dados.Fatura(cartao.Id, anoC, mesC);
                var comprasResolvidas = ContasAPagarRegras.ComprasResolvidas(faturaExistente?.Status);
                var totalAntecipadoLinha = dados.Antecipado(faturaExistente);

                var totalComprasPendente = ContasAPagarRegras.ComprasPendentes(itensCiclo.Sum(i => i.Valor), totalAntecipadoLinha, comprasResolvidas);
                var financiamentoPendente = parcelasDoMes.Where(l => l.Status == "pendente").Sum(l => l.Valor);

                var totalRestanteLinha = totalComprasPendente + financiamentoPendente;
                if (totalRestanteLinha <= 0)
                {
                    // Opcional (Movimentos): a fatura PAGA vira uma linha "pago" no dia do pagamento. Parcial/financiada seguem como sempre (sem linha paga).
                    if (incluirFaturasPagas && !pelaDataDoPagamento && modo != "detalhado" && faturaExistente is { Status: "pago" })
                    {
                        var valorPago = faturaExistente.ValorPago > 0 ? faturaExistente.ValorPago : itensCiclo.Sum(i => i.Valor) + parcelasDoMes.Sum(l => l.Valor);
                        if (valorPago > 0)
                            linhasCartao.Add((vencimentoFatura, LinhaDeFatura(faturaExistente.Id, cartao, valorPago, vencimentoFatura, "pago", faturaExistente.PagoEm, $"Fatura {cartao.Nome}")));
                    }
                    continue;
                }

                if (modo == "detalhado")
                {
                    if (!comprasResolvidas)
                        foreach (var item in itensCiclo)
                            linhasCartao.Add((vencimentoFatura, LinhaDeItem(item.Id, $"{cartao.Nome} — {item.Descricao}", item.CategoriaNome, item.Valor, vencimentoFatura, null, null, cartao)));

                    foreach (var parcela in parcelasDoMes.Where(l => l.Status == "pendente"))
                        linhasCartao.Add((vencimentoFatura, LinhaDeItem(parcela.Id, $"{cartao.Nome} — {parcela.Descricao}", null, parcela.Valor, vencimentoFatura, parcela.NumeroParcela, parcela.TotalParcelas, cartao)));
                }
                else
                {
                    var descricaoBase = totalComprasPendente > 0
                        ? $"Fatura {cartao.Nome}" + (totalAntecipadoLinha > 0 ? $" (já antecipado {totalAntecipadoLinha:C})" : "")
                        : $"Fatura {cartao.Nome} (parcela de financiamento)";

                    linhasCartao.Add((vencimentoFatura, LinhaDeFatura(cartao.Id, cartao, totalRestanteLinha, vencimentoFatura, "pendente", null, descricaoBase)));
                }
            }

        // Pelo dia do pagamento, a fatura paga entra no mês em que foi paga (mesmo que o vencimento seja de outro mês) e os adiantamentos nos dias em que foram feitos
        if (pelaDataDoPagamento && incluirFaturasPagas && modo != "detalhado" && cartoes.Count > 0)
        {
            foreach (var f in await consultas.ListarFaturasPagasNoPeriodoAsync(cartoes.Select(c => c.Id).ToList(), inicioMes, fimMes))
            {
                var cartao = cartoes.First(c => c.Id == f.CartaoCreditoId);
                var valor = f.ValorPago > 0 ? f.ValorPago : f.Total;
                if (valor > 0)
                    linhasCartao.Add((f.PagoEm, LinhaDeFatura(f.Id, cartao, valor, f.Vencimento, "pago", f.PagoEm, $"Fatura {cartao.Nome}")));
            }

            // Cada adiantamento de fatura é uma saída no dia em que foi feito (origem própria, só leitura); o valor pago da fatura depois já desconta os adiantamentos
            foreach (var a in await consultas.ListarAntecipadosNoPeriodoAsync(cartoes.Select(c => c.Id).ToList(), inicioMes, fimMes))
            {
                var cartao = cartoes.First(c => c.Id == a.CartaoCreditoId);
                linhasCartao.Add((a.Data, LinhaDeAntecipado(a, cartao)));
            }
        }

        var unificado = lancamentos.Concat(linhasCartao).OrderBy(x => x.Vencimento).Select(x => x.Linha).ToList();
        return Resultado.Ok(unificado);
    }

    // Linha da fatura (agrupada): a pendente usa o id do cartão (como sempre); a paga, o id da fatura, para não colidir entre meses
    private static object LinhaDeFatura(Guid id, CartaoAtivoDto cartao, decimal valor, DateTime vencimento, string status, DateTime? pagoEm, string descricao) => new
    {
        id,
        descricao,
        categoriaNome = (string?)null,
        valor,
        vencimento,
        status,
        pagoEm,
        numeroParcela = (int?)null,
        totalParcelas = (int?)null,
        tags = Array.Empty<string>(),
        origem = "cartao_fatura",
        cartaoId = cartao.Id,
        cartaoNome = cartao.Nome,
    };

    // Adiantamento de fatura: uma saída já paga no dia do adiantamento; origem "cartao_antecipado" para o app não tratar como a fatura paga (sem desfazer/excluir fatura)
    private static object LinhaDeAntecipado(AntecipadoNoPeriodoDto a, CartaoAtivoDto cartao) => new
    {
        id = a.Id,
        descricao = $"Adiantamento · Fatura {cartao.Nome}",
        observacao = a.Observacao,
        categoriaNome = (string?)null,
        contaBancariaId = a.ContaBancariaId,
        valor = a.Valor,
        vencimento = a.Data,
        status = "pago",
        pagoEm = (DateTime?)a.Data,
        numeroParcela = (int?)null,
        totalParcelas = (int?)null,
        tags = Array.Empty<string>(),
        origem = "cartao_antecipado",
        cartaoId = cartao.Id,
        cartaoNome = cartao.Nome,
    };

    private static object LinhaDeItem(Guid id, string descricao, string? categoriaNome, decimal valor, DateTime vencimento, int? numeroParcela, int? totalParcelas, CartaoAtivoDto cartao) => new
    {
        id,
        descricao,
        categoriaNome,
        valor,
        vencimento,
        status = "pendente",
        pagoEm = (DateTime?)null,
        numeroParcela,
        totalParcelas,
        tags = Array.Empty<string>(),
        origem = "cartao_item",
        cartaoId = cartao.Id,
        cartaoNome = cartao.Nome,
    };
}
