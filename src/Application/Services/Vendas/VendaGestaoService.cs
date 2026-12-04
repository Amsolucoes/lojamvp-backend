using LojaApi.Application.Carteira;
using LojaApi.Domain.Bonificacoes;
using LojaApi.Domain.Carteira;
using LojaApi.Domain.Produtos;
using LojaApi.Domain.Vendas;
using LojaApi.Models;
using LojaApi.src.Models.Funcionarios;

namespace LojaApi.Application.Vendas;

// Quem fez a ação (fica gravado na venda/no item).
public record QuemFez(Guid? UsuarioId, string? Nome);

// Gestão de uma venda já feita: excluir (exclusão lógica, com estorno), restaurar, cancelar só um item e desfazer o cancelamento.
// Cada método primeiro CONFERE tudo e só depois mexe nos dados — se devolver um erro, nada foi alterado (importante nas ações em lote).
// Quem chama salva (SalvarAsync). O estorno/refazer do caixa, estoque, carteira, crédito e comissão acontece aqui, num lugar só.
public class VendaGestaoService(IVendasRepository repositorio, CarteiraService carteira)
{
    private static decimal? RestoOuNulo(decimal valor) => valor > 0 ? valor : null;

    private static string Prefixo(Venda v) => v.Id.ToString()[..8];

    // ── Excluir a venda inteira ─────────────────────────────────────────────

    public async Task<string?> ExcluirAsync(Venda venda, Guid? lojaId, QuemFez quem, bool respeitarMesAtual)
    {
        if (venda.Excluida) return "Esta venda já está excluída.";

        if (respeitarMesAtual && !VendasRegras.PodeExcluirNoMes(venda.CriadaEm, DateTime.UtcNow.Date))
            return "Só é possível excluir vendas do mês atual.";

        if (await repositorio.TemNotaFiscalAutorizadaAsync(venda.Id))
            return "Não é possível excluir: já existe uma nota fiscal autorizada para esta venda. Cancele a nota antes.";

        // Comissão gerada por essa venda: se já foi paga num fechamento, não dá pra excluir sem bagunçar o fechamento
        var comissaoVenda = await repositorio.ObterComissaoDaVendaAsync(venda.Id);
        if (comissaoVenda != null && comissaoVenda.Status != "pendente")
            return "Não é possível excluir: a comissão desta venda já foi paga.";

        // Tira da carteira a parte que o cliente ficou devendo nessa venda (confere o saldo; a partir daqui nada mais recusa)
        var erroCarteira = await carteira.RemoverCompraDaVendaAsync(lojaId ?? Guid.Empty, venda.Id);
        if (erroCarteira != null) return erroCarteira;

        if (comissaoVenda != null) repositorio.Remover(comissaoVenda);

        // O que o restaurar não sabe refazer fica anotado (agendamento e uso de plano são desfeitos na exclusão)
        var agendamentos = await repositorio.ListarAgendamentosDaVendaAsync(venda.Id);
        var usosDePlano = await repositorio.ContarConsumosDePlanoDaVendaAsync(venda.Id);
        if (agendamentos.Count > 0) venda.MotivoSemRestauracao = "Esta venda pagava um agendamento, que voltou a ficar em aberto. Não dá para restaurá-la; faça uma nova venda.";
        else if (usosDePlano > 0) venda.MotivoSemRestauracao = "Esta venda usou um plano do cliente, e o uso foi devolvido. Não dá para restaurá-la; faça uma nova venda.";

        // Estorna estoque (só dos itens que ainda valem: os cancelados já devolveram o deles)
        var brindes = await repositorio.ListarBonificacoesDaVendaAsync(venda.Id);
        var baixasDeKit = await repositorio.ListarBaixasDeKitDaVendaAsync(venda.Id);
        foreach (var item in venda.Itens.Where(i => i.ProdutoId.HasValue && !i.Cancelado))
            await DevolverEstoqueAsync(venda, item, lojaId, baixasDeKit, brindes.ToList(), $"Estorno da venda #{Prefixo(venda)} (excluída) - {item.NomeProduto}", Entrada);
        foreach (var brinde in brindes) repositorio.Remover(brinde);

        foreach (var ag in agendamentos)
        {
            ag.Pago = false;
            ag.VendaId = null;
        }
        await repositorio.RemoverConsumosDePlanoDaVendaAsync(venda.Id);

        // Devolve crédito de loja usado pelo cliente nessa venda
        if (venda.CreditoUsado is > 0 && venda.ClienteId.HasValue)
        {
            var cliente = await repositorio.ObterClienteAsync(venda.ClienteId.Value, null);
            if (cliente != null) cliente.CreditoLoja += venda.CreditoUsado.Value;
            venda.NomeClienteSnapshot = cliente?.Nome;
        }
        else if (venda.ClienteId.HasValue)
        {
            venda.NomeClienteSnapshot = (await repositorio.ObterClienteAsync(venda.ClienteId.Value, null))?.Nome;
        }

        venda.Excluida = true;
        venda.ExcluidaEm = DateTime.UtcNow;
        venda.ExcluidaPorUsuarioId = quem.UsuarioId;
        venda.ExcluidaPorNome = quem.Nome;
        return null;
    }

    // ── Restaurar a venda excluída ──────────────────────────────────────────

    public async Task<string?> RestaurarAsync(Venda venda, Guid? lojaId, QuemFez quem)
    {
        if (!venda.Excluida) return "Esta venda não está excluída.";
        if (!string.IsNullOrWhiteSpace(venda.MotivoSemRestauracao)) return venda.MotivoSemRestauracao;

        var ativos = venda.Itens.Where(i => !i.Cancelado).ToList();
        var (plano, erroEstoque) = await PlanejarBaixaAsync(venda, ativos, lojaId);
        if (erroEstoque != null) return erroEstoque;

        // Crédito de loja que a venda tinha usado volta a ser gasto
        Cliente? cliente = venda.ClienteId.HasValue ? await repositorio.ObterClienteAsync(venda.ClienteId.Value, lojaId) : null;
        var creditoUsado = venda.CreditoUsado ?? 0;
        if (creditoUsado > 0)
        {
            if (cliente is null) return "O cliente desta venda não existe mais, e ela usou crédito de loja.";
            if (cliente.CreditoLoja < creditoUsado)
                return $"O cliente só tem {RegrasCarteira.Dinheiro(cliente.CreditoLoja)} de crédito de loja e esta venda usou {RegrasCarteira.Dinheiro(creditoUsado)}.";
        }

        // Parte que ficou na carteira do cliente volta para o fiado dele (respeita o limite)
        if (venda.ValorCarteira is > 0)
        {
            var compra = await carteira.LancarCompraDaVendaAsync(lojaId ?? Guid.Empty, venda.ClienteId, venda.Id, venda.ValorCarteira.Value, venda.CriadaEm);
            if (!compra.Sucesso) return compra.Mensagem;
        }

        if (creditoUsado > 0) cliente!.CreditoLoja -= creditoUsado;

        await BaixarEstoqueAsync(venda, ativos, lojaId, plano, quem, $"Venda #{Prefixo(venda)} restaurada");
        await RecriarComissaoAsync(venda, lojaId, ativos);

        venda.Excluida = false;
        venda.ExcluidaEm = null;
        venda.ExcluidaPorUsuarioId = null;
        venda.ExcluidaPorNome = null;
        return null;
    }

    // ── Cancelar só um item ─────────────────────────────────────────────────

    public async Task<string?> CancelarItemAsync(Venda venda, ItemVenda item, Guid? lojaId, QuemFez quem)
    {
        if (venda.Excluida) return "Esta venda está excluída. Restaure-a antes de mexer nos itens.";

        var ehProduto = item.ProdutoId.HasValue && !item.ServicoId.HasValue
                        || (!item.ServicoId.HasValue && item.ProdutoId is null);   // produto já excluído do cadastro continua sendo item de produto
        var erro = CancelamentoDeItemRegras.MotivoQueNaoCancela(ehProduto, item.Cancelado, venda.Itens.Count(i => !i.Cancelado));
        if (erro != null) return erro;

        if (await repositorio.TemNotaFiscalAutorizadaAsync(venda.Id))
            return "Não é possível cancelar o item: já existe uma nota fiscal autorizada para esta venda. Cancele a nota antes.";

        var comissao = await repositorio.ObterComissaoDaVendaAsync(venda.Id);
        if (comissao != null && comissao.Status != "pendente")
            return "Não é possível cancelar o item: a comissão desta venda já foi paga.";

        // Quanto o item abate da venda e de onde sai (carteira → formas de pagamento → crédito de loja)
        var (liquido, descontoDoItem) = CancelamentoDeItemRegras.AbatimentoDoItem(item.Subtotal, venda.Total, venda.Desconto);
        var creditoUsado = venda.CreditoUsado ?? 0;
        var pagamentos = CancelamentoDeItemRegras.LerPagamentos(venda.FormasPagamento, venda.FormaPagamento, venda.TotalFinal - creditoUsado);
        var carteiraAbativel = venda.ValorCarteira is > 0 ? await carteira.AbatimentoPossivelDaCompraAsync(lojaId ?? Guid.Empty, venda.Id) : 0m;
        var (novosPagamentos, partes) = CancelamentoDeItemRegras.DistribuirAbatimento(pagamentos, liquido, carteiraAbativel, creditoUsado);
        var daCarteira = partes.Where(p => p.Forma == "carteira").Sum(p => p.Valor);
        var doCredito = partes.Where(p => p.Forma == CancelamentoDeItemRegras.FormaCreditoDaLoja).Sum(p => p.Valor);

        // ── a partir daqui nada recusa ──
        if (daCarteira > 0) await carteira.AbaterCompraDaVendaAsync(lojaId ?? Guid.Empty, venda.Id, daCarteira);
        if (doCredito > 0 && venda.ClienteId.HasValue)
        {
            var cliente = await repositorio.ObterClienteAsync(venda.ClienteId.Value, lojaId);
            if (cliente != null) cliente.CreditoLoja += doCredito;
        }

        venda.Total -= item.Subtotal;
        venda.Desconto -= descontoDoItem;
        venda.TotalFinal -= liquido;
        if (venda.FormasPagamento != null) venda.FormasPagamento = CancelamentoDeItemRegras.PagamentosParaJson(novosPagamentos);
        if (venda.ValorCarteira.HasValue) venda.ValorCarteira = RestoOuNulo(venda.ValorCarteira.Value - daCarteira);
        if (venda.CreditoUsado.HasValue) venda.CreditoUsado = RestoOuNulo(venda.CreditoUsado.Value - doCredito);

        if (item.ProdutoId.HasValue)
        {
            var brindes = await repositorio.ListarBonificacoesDaVendaAsync(venda.Id);
            var baixasDeKit = await repositorio.ListarBaixasDeKitDaVendaAsync(venda.Id);
            await DevolverEstoqueAsync(venda, item, lojaId, baixasDeKit, brindes.ToList(), $"Estorno do item cancelado da venda #{Prefixo(venda)} - {item.NomeProduto}", Entrada);
            if (item.Bonificacao)
            {
                var brinde = brindes.FirstOrDefault(b => b.ProdutoId == item.ProdutoId && b.Quantidade == item.Quantidade);
                if (brinde != null) repositorio.Remover(brinde);
            }
        }

        if (comissao != null)
        {
            comissao.ValorServico = Math.Max(0, comissao.ValorServico - item.Subtotal);
            comissao.ValorComissao = VendasRegras.ValorDaComissao(comissao.ValorServico, comissao.ComissaoPercentual);
        }

        item.Cancelado = true;
        item.CanceladoEm = DateTime.UtcNow;
        item.CanceladoPorUsuarioId = quem.UsuarioId;
        item.CanceladoPorNome = quem.Nome;
        item.CanceladoValor = liquido;
        item.CanceladoDesconto = descontoDoItem;
        item.CanceladoPartes = CancelamentoDeItemRegras.PartesParaJson(partes);
        return null;
    }

    // ── Desfazer o cancelamento do item ─────────────────────────────────────

    public async Task<string?> DesfazerCancelamentoAsync(Venda venda, ItemVenda item, Guid? lojaId, QuemFez quem)
    {
        if (venda.Excluida) return "Esta venda está excluída. Restaure a venda inteira.";
        if (!item.Cancelado) return "Este item não está cancelado.";

        if (await repositorio.TemNotaFiscalAutorizadaAsync(venda.Id))
            return "Não é possível restaurar o item: já existe uma nota fiscal autorizada para esta venda. Cancele a nota antes.";

        var comissao = await repositorio.ObterComissaoDaVendaAsync(venda.Id);
        if (comissao != null && comissao.Status != "pendente")
            return "Não é possível restaurar o item: a comissão desta venda já foi paga.";

        var (plano, erroEstoque) = await PlanejarBaixaAsync(venda, [item], lojaId);
        if (erroEstoque != null) return erroEstoque;

        var partes = CancelamentoDeItemRegras.LerPartes(item.CanceladoPartes);
        var daCarteira = partes.Where(p => p.Forma == "carteira").Sum(p => p.Valor);
        var doCredito = partes.Where(p => p.Forma == CancelamentoDeItemRegras.FormaCreditoDaLoja).Sum(p => p.Valor);

        Cliente? cliente = venda.ClienteId.HasValue ? await repositorio.ObterClienteAsync(venda.ClienteId.Value, lojaId) : null;
        if (doCredito > 0 && (cliente is null || cliente.CreditoLoja < doCredito))
            return "O cliente não tem mais crédito de loja suficiente para refazer este item.";

        if (daCarteira > 0)
        {
            var erroCarteira = await carteira.ReporCompraDaVendaAsync(lojaId ?? Guid.Empty, venda.ClienteId, venda.Id, daCarteira, venda.CriadaEm);
            if (erroCarteira != null) return erroCarteira;
        }

        // ── a partir daqui nada recusa ──
        if (doCredito > 0) cliente!.CreditoLoja -= doCredito;

        var creditoUsado = venda.CreditoUsado ?? 0;
        var pagamentos = CancelamentoDeItemRegras.LerPagamentos(venda.FormasPagamento, venda.FormaPagamento, venda.TotalFinal - creditoUsado);
        venda.Total += item.Subtotal;
        venda.Desconto += item.CanceladoDesconto ?? 0;
        venda.TotalFinal += item.CanceladoValor ?? 0;
        if (venda.FormasPagamento != null) venda.FormasPagamento = CancelamentoDeItemRegras.PagamentosParaJson(CancelamentoDeItemRegras.DevolverPartes(pagamentos, partes));
        if (daCarteira > 0) venda.ValorCarteira = (venda.ValorCarteira ?? 0) + daCarteira;
        if (doCredito > 0) venda.CreditoUsado = creditoUsado + doCredito;

        await BaixarEstoqueAsync(venda, [item], lojaId, plano, quem, $"Item refeito na venda #{Prefixo(venda)}");

        if (comissao != null)
        {
            comissao.ValorServico += item.Subtotal;
            comissao.ValorComissao = VendasRegras.ValorDaComissao(comissao.ValorServico, comissao.ComissaoPercentual);
        }

        item.Cancelado = false;
        item.CanceladoEm = null;
        item.CanceladoPorUsuarioId = null;
        item.CanceladoPorNome = null;
        item.CanceladoValor = null;
        item.CanceladoDesconto = null;
        item.CanceladoPartes = null;
        return null;
    }

    // ── Estoque ─────────────────────────────────────────────────────────────

    private const string Entrada = "entrada";
    private const string Saida = "saida";

    // O que cada item vai tirar do estoque, já conferido: produto (e variação) de cada item, e o item de kit com o que ele tinha baixado.
    private sealed record Baixa(Produto Produto, ProdutoVariacao? Variacao, decimal Quantidade, string Nome);
    private sealed class PlanoDeBaixa
    {
        public Dictionary<Guid, List<Baixa>> PorItem { get; } = [];
        public Dictionary<Guid, Produto> ProdutoReligado { get; } = [];
    }

    private async Task<(PlanoDeBaixa Plano, string? Erro)> PlanejarBaixaAsync(Venda venda, List<ItemVenda> itens, Guid? lojaId)
    {
        var plano = new PlanoDeBaixa();
        var baixasDeKit = await repositorio.ListarBaixasDeKitDaVendaAsync(venda.Id);
        List<ProdutoParaReligar>? candidatos = null;
        var demandaProduto = new Dictionary<Guid, decimal>();
        var demandaVariacao = new Dictionary<Guid, decimal>();

        foreach (var item in itens.Where(i => !i.ServicoId.HasValue))
        {
            var baixas = new List<Baixa>();
            var doKit = baixasDeKit.Where(b => b.ItemVendaId == item.Id).ToList();
            if (doKit.Count > 0)
            {
                foreach (var b in doKit)
                {
                    var componente = b.ProdutoId.HasValue ? await repositorio.ObterProdutoAsync(b.ProdutoId.Value, lojaId) : null;
                    if (componente is null) return (plano, CancelamentoDeItemRegras.MotivoQueNaoRestaura(false, null, b.NomeProduto));
                    baixas.Add(new Baixa(componente, null, b.Quantidade, $"{item.NomeProduto} (item {b.NomeProduto})"));
                    demandaProduto[componente.Id] = demandaProduto.GetValueOrDefault(componente.Id) + b.Quantidade;
                }
            }
            else
            {
                var produto = item.ProdutoId.HasValue ? await repositorio.ObterProdutoAsync(item.ProdutoId.Value, lojaId) : null;
                if (produto is null)
                {
                    // Produto excluído e recriado depois: religa pelo código de barras ou pelo nome
                    candidatos ??= await repositorio.ListarProdutosParaReligarAsync(lojaId ?? Guid.Empty);
                    var achado = ProcurarProdutoRecriado(candidatos, item);
                    produto = achado.HasValue ? await repositorio.ObterProdutoAsync(achado.Value, lojaId) : null;
                    if (produto is null) return (plano, CancelamentoDeItemRegras.MotivoQueNaoRestaura(false, null, CancelamentoDeItemRegras.NomeBase(item.NomeProduto)));
                    plano.ProdutoReligado[item.Id] = produto;
                }

                var variacao = item.VariacaoId.HasValue ? await repositorio.ObterVariacaoAsync(item.VariacaoId.Value, lojaId) : null;
                if (variacao != null && variacao.ProdutoId != produto.Id) variacao = null;
                baixas.Add(new Baixa(produto, variacao, item.Quantidade, item.NomeProduto));
                if (variacao != null) demandaVariacao[variacao.Id] = demandaVariacao.GetValueOrDefault(variacao.Id) + item.Quantidade;
                else demandaProduto[produto.Id] = demandaProduto.GetValueOrDefault(produto.Id) + item.Quantidade;
            }
            plano.PorItem[item.Id] = baixas;
        }

        // Tem estoque para refazer a baixa? (soma tudo o que a venda leva de cada produto/variação)
        foreach (var baixa in plano.PorItem.Values.SelectMany(b => b))
        {
            if (baixa.Variacao is { } v && v.Estoque < demandaVariacao[v.Id])
                return (plano, $"Estoque insuficiente para refazer a baixa de \"{baixa.Nome}\": tem {v.Estoque:0.###} e precisa de {demandaVariacao[v.Id]:0.###}.");
            if (baixa.Variacao is null && baixa.Produto.Estoque < demandaProduto[baixa.Produto.Id])
                return (plano, $"Estoque insuficiente para refazer a baixa de \"{baixa.Nome}\": tem {baixa.Produto.Estoque:0.###} e precisa de {demandaProduto[baixa.Produto.Id]:0.###}.");
        }
        return (plano, null);
    }

    private async Task BaixarEstoqueAsync(Venda venda, List<ItemVenda> itens, Guid? lojaId, PlanoDeBaixa plano, QuemFez quem, string rotulo)
    {
        foreach (var item in itens.Where(i => plano.PorItem.ContainsKey(i.Id)))
        {
            if (plano.ProdutoReligado.TryGetValue(item.Id, out var religado)) item.ProdutoId = religado.Id;

            foreach (var baixa in plano.PorItem[item.Id])
            {
                if (baixa.Variacao != null)
                {
                    baixa.Variacao.Estoque -= (int)baixa.Quantidade;
                    baixa.Variacao.AtualizadoEm = DateTime.UtcNow;
                }
                else
                {
                    baixa.Produto.Estoque -= baixa.Quantidade;
                    baixa.Produto.AtualizadoEm = DateTime.UtcNow;
                }
                repositorio.Adicionar(new MovimentoEstoque
                {
                    ProdutoId = baixa.Produto.Id, Tipo = Saida, Quantidade = baixa.Quantidade,
                    Observacao = $"{rotulo} - {baixa.Nome}", LojaId = lojaId,
                });
            }

            // Brinde: volta a ficar registrado no cliente, com o custo do produto de hoje
            if (item.Bonificacao && item.ProdutoId.HasValue)
            {
                var produto = plano.PorItem[item.Id][0].Produto;
                var nomeCliente = venda.NomeClienteSnapshot ?? (venda.ClienteId.HasValue ? (await repositorio.ObterClienteAsync(venda.ClienteId.Value, lojaId))?.Nome : null);
                repositorio.Adicionar(new Bonificacao
                {
                    LojaId = lojaId ?? Guid.Empty, ClienteId = venda.ClienteId, NomeCliente = nomeCliente ?? BonificacoesRegras.NomeSemCadastro,
                    ProdutoId = item.ProdutoId, VariacaoId = item.VariacaoId, NomeProduto = item.NomeProduto,
                    Quantidade = item.Quantidade, CustoUnitario = produto.PrecoCusto,
                    VendaId = venda.Id, UsuarioId = quem.UsuarioId,
                });
            }
        }
    }

    // Devolve ao estoque o que o item tinha baixado (kit: exatamente o que ficou guardado; brinde antigo: a variação do registro do brinde)
    private async Task DevolverEstoqueAsync(Venda venda, ItemVenda item, Guid? lojaId, List<ItemVendaKitComponente> baixasDeKit,
        List<Bonificacao> brindesPendentes, string observacao, string tipo)
    {
        var baixasDoItem = baixasDeKit.Where(b => b.ItemVendaId == item.Id).ToList();
        if (baixasDoItem.Count > 0)
        {
            foreach (var baixa in baixasDoItem.Where(b => b.ProdutoId.HasValue))
            {
                var componente = await repositorio.ObterProdutoAsync(baixa.ProdutoId!.Value, null);
                if (componente is null) continue;
                componente.Estoque += baixa.Quantidade;
                componente.AtualizadoEm = DateTime.UtcNow;
                repositorio.Adicionar(new MovimentoEstoque
                {
                    ProdutoId = componente.Id, Tipo = tipo, Quantidade = baixa.Quantidade,
                    Observacao = KitsRegras.ObservacaoDoEstorno(venda.Id, item.NomeProduto, baixa.NomeProduto), LojaId = lojaId,
                });
            }
            return;
        }

        var produto = await repositorio.ObterProdutoAsync(item.ProdutoId!.Value, null);
        if (produto is null) return;   // produto já excluído: não há o que devolver

        // Variação vendida: a do item (vendas novas) ou, no brinde antigo, a do registro da bonificação
        ProdutoVariacao? variacao = null;
        if (item.VariacaoId.HasValue)
        {
            variacao = await repositorio.ObterVariacaoAsync(item.VariacaoId.Value, null);
            if (variacao != null && variacao.ProdutoId != produto.Id) variacao = null;
        }
        else if (item.Bonificacao)
        {
            var brinde = brindesPendentes.FirstOrDefault(b => b.ProdutoId == item.ProdutoId && b.Quantidade == item.Quantidade);
            if (brinde != null)
            {
                brindesPendentes.Remove(brinde);
                variacao = brinde.VariacaoId.HasValue ? await repositorio.ObterVariacaoAsync(brinde.VariacaoId.Value, null) : null;
            }
        }

        if (variacao != null)
        {
            variacao.Estoque += (int)item.Quantidade;
            variacao.AtualizadoEm = DateTime.UtcNow;
        }
        else
        {
            produto.Estoque += item.Quantidade;
            produto.AtualizadoEm = DateTime.UtcNow;
        }

        repositorio.Adicionar(new MovimentoEstoque
        {
            ProdutoId = produto.Id, Tipo = tipo, Quantidade = item.Quantidade, Observacao = observacao, LojaId = lojaId,
        });
    }

    // Produto recriado depois de excluído: acha pelo código de barras e, sem ele, pelo nome
    private static Guid? ProcurarProdutoRecriado(List<ProdutoParaReligar> candidatos, ItemVenda item) =>
        candidatos.FirstOrDefault(c => CancelamentoDeItemRegras.ProdutoCorrespondeAoItem(c.Nome, c.CodigoBarras, item.NomeProduto, item.CodigoBarras))?.Id;

    // ── Comissão ────────────────────────────────────────────────────────────

    // A exclusão apagou a comissão pendente; ao restaurar ela é refeita com a regra de hoje do funcionário (a venda não tem agendamento aqui).
    private async Task RecriarComissaoAsync(Venda venda, Guid? lojaId, List<ItemVenda> ativos)
    {
        if (!venda.FuncionarioId.HasValue) return;
        var funcionario = await repositorio.ObterFuncionarioDaLojaAsync(venda.FuncionarioId.Value, lojaId);
        if (funcionario is not { ComissaoVendasAtiva: true } || funcionario.ComissaoVendasPercentual is not > 0) return;

        var baseComissao = ativos.Sum(i => i.Subtotal);
        if (baseComissao <= 0) return;
        repositorio.Adicionar(new ComissaoFuncionario
        {
            LojaId = lojaId ?? Guid.Empty, ProfissionalId = funcionario.Id, OrigemTipo = "venda", OrigemId = venda.Id,
            ValorServico = baseComissao, ComissaoPercentual = funcionario.ComissaoVendasPercentual.Value,
            ValorComissao = VendasRegras.ValorDaComissao(baseComissao, funcionario.ComissaoVendasPercentual.Value),
        });
    }
}
