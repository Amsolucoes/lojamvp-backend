using LojaApi.Domain.Financeiro;
using LojaApi.Models;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// Paga várias contas a pagar de uma vez. As regras (validações, descrições, parcelas) estão em PagamentoEmLoteRegras (Domain); aqui só se busca e grava.
// Forma "conta": paga no débito/dinheiro, saindo da conta bancária escolhida.
// Forma "cartao": vira compra no cartão de crédito (à vista ou parcelada), mantendo descrição, categoria e observação;
// a conta sai de Contas a Pagar e passa a compor a fatura do cartão.
// Divisoes (só forma "conta", uma conta avulsa): o pagamento sai de mais de uma conta bancária; a soma tem de fechar com o valor da conta.
// Juros, Multa e Taxa (e o Acrescimo antigo, "juros/multa" juntos): cada um vira um lançamento de saída à parte, já pago, na sua categoria
// ("Juros", "Multas", "Taxas") na conta, ou uma compra à vista no mesmo cartão. Só os maiores que zero geram lançamento.
// Desconto (só forma "conta"): lançamento de entrada já pago na categoria "Descontos obtidos"; o valor original da conta não muda.
// Com divisão em mais de uma conta, desconto e acréscimos caem na primeira. No cartão o desconto é recusado (ver PagamentoEmLoteRegras).
public class PagarLoteCommandHandler(ILancamentosRepository repositorio, IFinanceiroRepository financeiro) : ICommandHandler<PagarLoteCommand>
{
    public async Task<Resultado<object>> HandleAsync(PagarLoteCommand command)
    {
        var (lojaIdOuNulo, req) = command;
        if (lojaIdOuNulo is not { } lojaId) return Resultado.Invalido("Loja não encontrada.");

        var ids = (req.Ids ?? []).Distinct().ToList();
        if (ids.Count == 0) return Resultado.Invalido("Selecione ao menos uma conta.");

        var lancs = await repositorio.ListarPendentesParaPagarEmLoteAsync(ids, lojaId);
        if (lancs.Count != ids.Count)
            return Resultado.Invalido("Alguma conta selecionada não está mais pendente. Atualize a lista e tente de novo.");

        var erroValores = PagamentoEmLoteRegras.ValidarValoresAdicionais(req.Acrescimo, req.Juros, req.Multa, req.Taxa, req.Desconto);
        if (erroValores is not null) return Resultado.Invalido(erroValores);
        var itens = PagamentoEmLoteRegras.ItensAdicionais(req.Acrescimo, req.Juros, req.Multa, req.Taxa);
        var desconto = PagamentoEmLoteRegras.ArredondarValor(req.Desconto);
        var erroDescontoForma = PagamentoEmLoteRegras.ValidarDescontoNaForma(req.Forma, desconto);
        if (erroDescontoForma is not null) return Resultado.Invalido(erroDescontoForma);

        if (!LancamentosRegras.TentarNormalizarFormaPagamento(req.FormaPagamento, out var formaPagamento))
            return Resultado.Invalido("Forma de pagamento inválida. Use pix, boleto, débito, dinheiro, transferência ou outro.");
        formaPagamento = PagamentoEmLoteRegras.FormaDePagamentoGravada(req.Forma, formaPagamento);

        var agora = DateTime.UtcNow;
        var dataBase = PagamentoEmLoteRegras.DataBase(req.Data, agora);
        var pagoEm = PagamentoEmLoteRegras.PagoEm(req.Data, agora);
        var total = lancs.Sum(l => l.Valor);
        var descricoes = lancs.Select(l => l.Descricao).ToList();
        var erroDesconto = PagamentoEmLoteRegras.ValidarDesconto(desconto, total);
        if (erroDesconto is not null) return Resultado.Invalido(erroDesconto);
        var categorias = new Dictionary<(string, string), CategoriaFinanceira>();

        var divisoes = req.Divisoes ?? [];
        var erroDivisao = PagamentoEmLoteRegras.ValidarDivisao(req.Forma, divisoes.Count, lancs.Count, lancs.FirstOrDefault()?.Modo);
        if (erroDivisao is not null) return Resultado.Invalido(erroDivisao);

        if (req.Forma == PagamentoEmLoteRegras.FormaConta && divisoes.Count > 0)
        {
            var original = lancs[0];

            var partes = new List<(Guid ContaId, decimal Valor)>();
            foreach (var d in divisoes)
            {
                var c = d.ContaBancariaId is { } id ? await financeiro.ObterContaAsync(id, lojaId) : null;
                if (c is null) return Resultado.Invalido("Escolha a conta de cada parte do pagamento.");
                var valor = PagamentoEmLoteRegras.ArredondarValor(d.Valor);
                var erroParte = PagamentoEmLoteRegras.ValidarValorDaParte(valor);
                if (erroParte is not null) return Resultado.Invalido(erroParte);
                partes.Add((c.Id, valor));
            }
            var erroSoma = PagamentoEmLoteRegras.ValidarSomaDasPartes(partes.Select(x => x.Valor), original.Valor);
            if (erroSoma is not null) return Resultado.Invalido(erroSoma);

            var n = partes.Count;
            var descricaoBase = original.Descricao;

            original.Descricao = PagamentoEmLoteRegras.DescricaoDaParte(descricaoBase, 1, n);
            original.Valor = partes[0].Valor;
            original.ContaBancariaId = partes[0].ContaId;
            original.Status = "pago";
            original.PagoEm = pagoEm;
            original.FormaPagamento = formaPagamento;

            for (int i = 1; i < n; i++)
            {
                repositorio.Adicionar(new LancamentoFinanceiro
                {
                    LojaId = lojaId,
                    ContaBancariaId = partes[i].ContaId,
                    Tipo = original.Tipo,
                    Modo = PagamentoEmLoteRegras.ModoAvulsa,
                    Descricao = PagamentoEmLoteRegras.DescricaoDaParte(descricaoBase, i + 1, n),
                    CategoriaId = original.CategoriaId,
                    Valor = partes[i].Valor,
                    Vencimento = original.Vencimento,
                    Status = "pago",
                    PagoEm = pagoEm,
                    FormaPagamento = formaPagamento,
                    Observacao = original.Observacao,
                });
            }

            await AdicionarAjustesNaContaAsync(lojaId, partes[0].ContaId, descricoes, desconto, itens, categorias, dataBase, pagoEm, formaPagamento);
        }
        else if (req.Forma == PagamentoEmLoteRegras.FormaConta)
        {
            var conta = req.ContaBancariaId is { } contaId ? await financeiro.ObterContaAsync(contaId, lojaId) : null;
            if (conta is null) return Resultado.Invalido("Escolha a conta de onde sai o pagamento.");

            foreach (var l in lancs)
            {
                l.ContaBancariaId = conta.Id;
                l.Status = "pago";
                l.PagoEm = pagoEm;
                l.FormaPagamento = formaPagamento;
            }

            await AdicionarAjustesNaContaAsync(lojaId, conta.Id, descricoes, desconto, itens, categorias, dataBase, pagoEm, formaPagamento);
        }
        else if (req.Forma == PagamentoEmLoteRegras.FormaCartao)
        {
            var cartao = req.CartaoId is { } cartaoId ? await repositorio.ObterCartaoAsync(cartaoId, lojaId) : null;
            if (cartao is null) return Resultado.Invalido("Escolha o cartão de crédito.");

            var parcelas = req.Parcelas;
            var erroParcelas = PagamentoEmLoteRegras.ValidarParcelasNoCartao(parcelas);
            if (erroParcelas is not null) return Resultado.Invalido(erroParcelas);

            foreach (var l in lancs)
            {
                var grupoId = parcelas > 1 ? Guid.NewGuid() : (Guid?)null;
                foreach (var p in PagamentoEmLoteRegras.ParcelasDoCartao(l.Descricao, l.Valor, parcelas, dataBase))
                {
                    repositorio.Adicionar(new LancamentoCartao
                    {
                        LojaId = lojaId,
                        CartaoCreditoId = cartao.Id,
                        Descricao = p.Descricao,
                        Valor = p.Valor,
                        DataCompra = p.DataCompra,
                        Modo = p.Parcelada ? "parcelada" : PagamentoEmLoteRegras.ModoAvulsa,
                        GrupoParcelamentoId = grupoId,
                        NumeroParcela = p.NumeroParcela,
                        TotalParcelas = p.TotalParcelas,
                        CategoriaId = l.CategoriaId,
                        Observacao = l.Observacao,
                    });
                }
                repositorio.Remover(l);
            }

            foreach (var item in itens)
            {
                repositorio.Adicionar(new LancamentoCartao
                {
                    LojaId = lojaId,
                    CartaoCreditoId = cartao.Id,
                    Descricao = PagamentoEmLoteRegras.DescricaoDoItem(item.Rotulo, descricoes),
                    Valor = item.Valor,
                    DataCompra = dataBase,
                    Modo = PagamentoEmLoteRegras.ModoAvulsa,
                    CategoriaId = (await CategoriaAsync(lojaId, item.Categoria, "pagar", "💸", categorias)).Id,
                });
            }
        }
        else
        {
            return Resultado.Invalido("Forma de pagamento inválida.");
        }

        await repositorio.SalvarAsync();
        return Resultado.Ok(new { pagos = lancs.Count, total, forma = req.Forma, desconto, acrescimos = itens.Sum(i => i.Valor), valorFinal = PagamentoEmLoteRegras.ValorFinal(total, desconto, itens) });
    }

    // Desconto (entrada) e juros/multa/taxa (saídas) pagos pela conta: um lançamento à parte, já pago, para cada valor maior que zero
    private async Task AdicionarAjustesNaContaAsync(Guid lojaId, Guid contaId, IReadOnlyList<string> descricoes, decimal desconto,
        IReadOnlyList<PagamentoEmLoteRegras.ItemAdicional> itens, Dictionary<(string, string), CategoriaFinanceira> categorias, DateTime dataBase, DateTime pagoEm, string? formaPagamento)
    {
        if (desconto > 0)
            repositorio.Adicionar(AjusteNaConta(lojaId, contaId, "receber", PagamentoEmLoteRegras.DescricaoDoItem("Desconto", descricoes), desconto,
                (await CategoriaAsync(lojaId, PagamentoEmLoteRegras.NomeCategoriaDescontos, "receber", "🏷️", categorias)).Id, dataBase, pagoEm, formaPagamento));

        foreach (var item in itens)
            repositorio.Adicionar(AjusteNaConta(lojaId, contaId, "pagar", PagamentoEmLoteRegras.DescricaoDoItem(item.Rotulo, descricoes), item.Valor,
                (await CategoriaAsync(lojaId, item.Categoria, "pagar", "💸", categorias)).Id, dataBase, pagoEm, formaPagamento));
    }

    private static LancamentoFinanceiro AjusteNaConta(Guid lojaId, Guid contaId, string tipo, string descricao, decimal valor, Guid categoriaId, DateTime dataBase, DateTime pagoEm, string? formaPagamento) =>
        new()
        {
            LojaId = lojaId,
            ContaBancariaId = contaId,
            Tipo = tipo,
            Modo = PagamentoEmLoteRegras.ModoAvulsa,
            Descricao = descricao,
            CategoriaId = categoriaId,
            Valor = valor,
            Vencimento = dataBase,
            Status = "pago",
            PagoEm = pagoEm,
            FormaPagamento = formaPagamento,
        };

    // Mesma categoria usada de novo na mesma requisição (ex.: "Juros" do acréscimo antigo e do campo Juros), para não criar duplicada
    private async Task<CategoriaFinanceira> CategoriaAsync(Guid lojaId, string nome, string tipo, string icone, Dictionary<(string, string), CategoriaFinanceira> categorias)
    {
        if (categorias.TryGetValue((nome, tipo), out var ja)) return ja;
        var categoria = await ObterOuCriarCategoriaAsync(lojaId, nome, tipo, icone);
        categorias[(nome, tipo)] = categoria;
        return categoria;
    }

    // Usa a categoria que a loja já tenha com esse nome (do mesmo tipo, ou "ambos"), reativando se estiver inativa; se não houver, cria
    private async Task<CategoriaFinanceira> ObterOuCriarCategoriaAsync(Guid lojaId, string nomeDaCategoria, string tipo, string icone)
    {
        var nome = FinanceiroRegras.NormalizarNomeCategoria(nomeDaCategoria);
        var existente = (await financeiro.ListarCategoriasDaLojaAsync(lojaId))
            .FirstOrDefault(c => FinanceiroRegras.CategoriaEquivalente(c.Nome, c.Tipo, nome, tipo));
        if (existente is not null)
        {
            if (existente.Ativa) return existente;
            var reativada = await financeiro.ObterCategoriaAsync(existente.Id, lojaId);
            if (reativada is not null)
            {
                reativada.Ativa = true;
                return reativada;
            }
        }

        var nova = new CategoriaFinanceira { LojaId = lojaId, Nome = nomeDaCategoria, Tipo = tipo, Icone = icone };
        financeiro.Adicionar(nova);
        return nova;
    }
}
