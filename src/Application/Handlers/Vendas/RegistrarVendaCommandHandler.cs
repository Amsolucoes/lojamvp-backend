using LojaApi.Application.Carteira;
using LojaApi.Domain.Bonificacoes;
using LojaApi.Domain.Carteira;
using LojaApi.Domain.Produtos;
using LojaApi.Domain.Servicos;
using LojaApi.Domain.Vendas;
using LojaApi.Models;
using LojaApi.Shared.Application;
using LojaApi.src.Models.Funcionarios;
using static LojaApi.Application.Vendas.VendasApoio;

namespace LojaApi.Application.Vendas;

// Registra uma venda do caixa: valida os itens, baixa o estoque, usa plano/crédito/carteira, marca o agendamento como pago e gera a comissão.
// Item marcado como bonificação é um brinde dentro da venda (só o administrador): preço zero, estoque baixado e registro no cliente.
// Kit: vende pelo preço do kit e baixa o estoque de cada item dele (um movimento por item); falta de qualquer item bloqueia a venda dizendo qual.
public class RegistrarVendaCommandHandler(IVendasRepository repositorio, CarteiraService carteira) : ICommandHandler<RegistrarVendaCommand>
{
    public async Task<Resultado<object>> HandleAsync(RegistrarVendaCommand command)
    {
        var (lojaId, req, podeBonificar, usuarioId) = command;

        if (!req.Itens.Any())
            return Resultado.Invalido("A venda deve ter ao menos um item.");

        // Brinde dentro da venda: só o administrador e só produto; o cliente é opcional (sem cadastro, o brinde fica registrado como "Sem cadastro")
        if (req.Itens.Any(i => i.Bonificacao))
        {
            if (!podeBonificar) return Resultado.Proibido("Somente o administrador pode dar bonificação.");
            if (!lojaId.HasValue) return Resultado.Invalido("Loja não encontrada.");
            if (req.Itens.Any(i => i.Bonificacao && (i.ServicoId.HasValue || !i.ProdutoId.HasValue)))
                return Resultado.Invalido("Bonificação só vale para produtos.");
            foreach (var brinde in req.Itens.Where(i => i.Bonificacao))
            {
                var erroQuantidade = BonificacoesRegras.ValidarQuantidade(brinde.Quantidade, brinde.VariacaoId.HasValue);
                if (erroQuantidade is not null) return Resultado.Invalido(erroQuantidade);
            }
        }

        var (dataVendaFinal, erroData) = VendasRegras.DataDaVenda(req.DataVenda, DateTime.UtcNow);
        if (erroData is not null) return Resultado.Invalido(erroData);

        // ── Validação (só itens de produto validam estoque) ────────────
        var usosPlanoNestaVenda = new Dictionary<Guid, int>();
        var kitsDaVenda = new Dictionary<Guid, (string Nome, List<KitItem> Itens)>();
        foreach (var item in req.Itens)
        {
            if (item.ServicoId.HasValue)
            {
                var servico = await repositorio.ObterServicoAsync(item.ServicoId.Value, lojaId);
                if (servico is null) return Resultado.Invalido("Serviço não encontrado.");

                // Serviço usado dentro de um plano: respeita os dias da semana e o limite de usos por mês
                if (item.AssinaturaId.HasValue)
                {
                    var assinaturaUso = await repositorio.ObterAssinaturaAsync(item.AssinaturaId.Value, lojaId);
                    var planoUso = assinaturaUso is null ? null : await repositorio.ObterPlanoAsync(assinaturaUso.PlanoId);
                    if (assinaturaUso is null || planoUso is null)
                        return Resultado.Invalido("Assinatura do plano não encontrada.");

                    var dataUso = dataVendaFinal ?? DateTime.UtcNow;
                    if (!PlanoUsoRegras.DiaPermitido(planoUso.DiasSemanaPermitidos, dataUso))
                        return Resultado.Invalido($"O plano '{planoUso.Nome}' só pode ser usado em: {PlanoUsoRegras.DescreverDias(planoUso.DiasSemanaPermitidos)}.");

                    if (planoUso.LimiteUsosMes.HasValue)
                    {
                        var (inicioMes, fimMes) = PlanoUsoRegras.IntervaloDoMesUtc(dataUso);
                        var jaUsados = await repositorio.ContarConsumosDeAssinaturaAsync(assinaturaUso.Id, inicioMes, fimMes);
                        usosPlanoNestaVenda.TryGetValue(assinaturaUso.Id, out var nestaVenda);
                        if (jaUsados + nestaVenda + 1 > planoUso.LimiteUsosMes.Value)
                            return Resultado.Invalido($"O plano '{planoUso.Nome}' já atingiu o limite de {planoUso.LimiteUsosMes} uso(s) neste mês.");
                        usosPlanoNestaVenda[assinaturaUso.Id] = nestaVenda + 1;
                    }
                }
                continue; // serviço não tem estoque
            }

            if (!item.ProdutoId.HasValue)
                return Resultado.Invalido("Item sem produto nem serviço.");

            var produto = await repositorio.ObterProdutoAsync(item.ProdutoId.Value, lojaId);
            if (produto is null) return Resultado.Invalido($"Produto {item.ProdutoId} não encontrado.");
            if (!produto.Ativo) return Resultado.Invalido($"Produto '{produto.Nome}' está inativo.");

            if (KitsRegras.EhKit(produto.TipoVenda))
            {
                if (item.Bonificacao) return Resultado.Invalido("Bonificação não vale para kit.");
                if (item.VariacaoId.HasValue) return Resultado.Invalido("O kit não tem variações.");
                var erroQuantidadeKit = KitsRegras.ValidarQuantidadeVendida(item.Quantidade);
                if (erroQuantidadeKit != null) return Resultado.Invalido(erroQuantidadeKit);

                if (!kitsDaVenda.ContainsKey(produto.Id))
                {
                    var itensDoKit = await repositorio.ListarComponentesDoKitAsync(produto.Id);
                    if (itensDoKit.Count == 0) return Resultado.Invalido($"O kit '{produto.Nome}' não tem itens cadastrados.");
                    foreach (var componente in itensDoKit.Select(k => k.Componente))
                    {
                        if (!componente.Ativo) return Resultado.Invalido($"O item '{componente.Nome}' do kit '{produto.Nome}' está inativo.");
                        if (componente.Variacoes.Any(v => v.Ativo))
                            return Resultado.Invalido($"O item '{componente.Nome}' do kit '{produto.Nome}' tem variações e não pode ser vendido em kit.");
                    }
                    kitsDaVenda[produto.Id] = (produto.Nome, itensDoKit);
                }
                continue;   // o estoque do kit é o dos itens: conferido abaixo, somando tudo o que a venda leva de cada produto
            }

            if (item.VariacaoId.HasValue)
            {
                var variacao = await repositorio.ObterVariacaoAsync(item.VariacaoId.Value, lojaId);
                if (variacao is null) return Resultado.Invalido("Variação não encontrada.");
                if (variacao.Estoque < item.Quantidade)
                    return Resultado.Invalido($"Estoque insuficiente para '{produto.Nome}' ({variacao.Tamanho}/{variacao.Cor}).");
            }
            else
            {
                if (produto.Estoque < item.Quantidade)
                    return Resultado.Invalido($"Estoque insuficiente para '{produto.Nome}'.");
            }
        }

        // Estoque dos itens dos kits: o que a venda inteira leva de cada produto (kits + itens avulsos do mesmo produto) tem que caber no estoque
        if (kitsDaVenda.Count > 0)
        {
            var demanda = new Dictionary<Guid, decimal>();
            foreach (var item in req.Itens.Where(i => i.ProdutoId.HasValue))
            {
                var consumo = kitsDaVenda.TryGetValue(item.ProdutoId!.Value, out var kit)
                    ? KitsRegras.ConsumoDaVenda(kit.Itens.Select(k => new ComponenteDoKit(k.ComponenteId, k.Quantidade)), item.Quantidade)
                    : item.VariacaoId.HasValue ? [] : [new ComponenteDoKit(item.ProdutoId.Value, item.Quantidade)];
                foreach (var c in consumo) demanda[c.ProdutoId] = demanda.GetValueOrDefault(c.ProdutoId) + c.Quantidade;
            }

            foreach (var item in req.Itens.Where(i => i.ProdutoId.HasValue && kitsDaVenda.ContainsKey(i.ProdutoId!.Value)))
            {
                var kit = kitsDaVenda[item.ProdutoId!.Value];
                foreach (var componente in kit.Itens.Select(k => k.Componente).DistinctBy(p => p.Id))
                    if (componente.Estoque < demanda[componente.Id])
                        return Resultado.Invalido(KitsRegras.MensagemSemEstoque(kit.Nome, componente.Nome, componente.Estoque, demanda[componente.Id]));
            }
        }

        // O cliente da venda tem que ser desta loja
        Cliente? clienteDaVenda = null;
        if (req.ClienteId.HasValue && lojaId.HasValue)
        {
            clienteDaVenda = await repositorio.ObterClienteAsync(req.ClienteId.Value, lojaId);
            if (clienteDaVenda is null) return Resultado.Invalido("Cliente não encontrado.");
        }

        // ── Cria venda ────────────────────────────────────────────────
        // O brinde não custa nada ao cliente: o preço enviado é ignorado
        static decimal PrecoDoItem(ItemVendaRequest i) => i.Bonificacao ? 0m : i.PrecoUnitario;
        decimal total = req.Itens.Sum(i => i.Quantidade * PrecoDoItem(i));
        string? origemNome = null;
        if (req.OrigemVendaId.HasValue)
        {
            var origem = await repositorio.ObterOrigemAsync(req.OrigemVendaId.Value, lojaId);
            origemNome = origem?.Nome;
        }

        Profissional? funcionario = null;
        if (req.FuncionarioId.HasValue)
        {
            funcionario = await repositorio.ObterFuncionarioDaLojaAsync(req.FuncionarioId.Value, lojaId);
            if (funcionario is null) return Resultado.Invalido("Funcionário não encontrado.");
        }
        string? nomeFuncionario = funcionario?.Nome;

        var venda = new Venda
        {
            ClienteId = req.ClienteId,
            Total = total,
            Desconto = req.Desconto,
            TotalFinal = total - req.Desconto,
            FormaPagamento = req.FormaPagamento,
            FormasPagamento = req.FormasPagamento,
            Troco = req.Troco,
            LojaId = lojaId,
            OrigemVendaId = req.OrigemVendaId,
            OrigemNome = origemNome,
            FuncionarioId = req.FuncionarioId,
            NomeFuncionario = nomeFuncionario,
            CreditoUsado = req.CreditoUsado,
        };
        if (dataVendaFinal.HasValue) venda.CriadaEm = dataVendaFinal.Value;

        // ── Carteira: parte (ou a venda toda) fica para o cliente pagar depois ──
        var valorDevido = venda.TotalFinal - (req.CreditoUsado ?? 0);
        var valorCarteira = RegrasCarteira.ValorNaCarteira(req.FormasPagamento, req.FormaPagamento, valorDevido);
        if (valorCarteira > 0)
        {
            if (valorCarteira > valorDevido + 0.01m)
                return Resultado.Invalido("O valor na carteira não pode ser maior que o total da venda.");

            var compra = await carteira.LancarCompraDaVendaAsync(lojaId!.Value, req.ClienteId, venda.Id, valorCarteira, venda.CriadaEm);
            if (!compra.Sucesso) return Resultado.Invalido(compra.Mensagem!);
            venda.ValorCarteira = valorCarteira;
        }

        repositorio.Adicionar(venda);

        // ── Itens ─────────────────────────────────────────────────────
        foreach (var item in req.Itens)
        {
            // Item de SERVIÇO — não baixa estoque, não gera movimento
            if (item.ServicoId.HasValue)
            {
                var servico = await repositorio.ObterServicoAsync(item.ServicoId.Value, lojaId);
                repositorio.Adicionar(new ItemVenda
                {
                    VendaId = venda.Id,
                    ProdutoId = null,
                    ServicoId = servico!.Id,
                    NomeProduto = servico.Nome,
                    Quantidade = item.Quantidade,
                    PrecoUnitario = PrecoDoItem(item),
                    Subtotal = item.Quantidade * PrecoDoItem(item),
                });

                if (item.AgendamentoId.HasValue)
                {
                    var ag = await repositorio.ObterAgendamentoAsync(item.AgendamentoId.Value);
                    if (ag != null && ag.LojaId == lojaId)
                    {
                        ag.Pago = true;
                        ag.VendaId = venda.Id;
                    }
                }

                if (item.AssinaturaId.HasValue)
                {
                    repositorio.Adicionar(new ConsumoPlano
                    {
                        AssinaturaId = item.AssinaturaId.Value,
                        LojaId = lojaId!.Value,
                        ServicoId = servico!.Id,
                        NomeServico = servico.Nome,
                        VendaId = venda.Id,
                    });
                }

                continue;
            }

            // Item de PRODUTO
            var produto = await repositorio.ObterProdutoAsync(item.ProdutoId!.Value, lojaId);

            // Item de KIT — não baixa o kit: baixa cada item dele (e guarda o que baixou, para o estorno)
            if (kitsDaVenda.TryGetValue(item.ProdutoId.Value, out var kitVendido))
            {
                var itemKit = new ItemVenda
                {
                    VendaId = venda.Id,
                    ProdutoId = item.ProdutoId,
                    NomeProduto = produto!.Nome,
                    Quantidade = item.Quantidade,
                    PrecoUnitario = item.PrecoUnitario,
                    Subtotal = item.Quantidade * item.PrecoUnitario,
                    CodigoBarras = produto.CodigoBarras,
                };
                repositorio.Adicionar(itemKit);

                var composicaoDoKit = kitVendido.Itens.Select(k => new ComponenteDoKit(k.ComponenteId, k.Quantidade));
                foreach (var baixa in KitsRegras.ConsumoDaVenda(composicaoDoKit, item.Quantidade))
                {
                    var componente = kitVendido.Itens.First(k => k.ComponenteId == baixa.ProdutoId).Componente;
                    componente.Estoque -= baixa.Quantidade;
                    componente.AtualizadoEm = DateTime.UtcNow;

                    repositorio.Adicionar(new MovimentoEstoque
                    {
                        ProdutoId = componente.Id,
                        Tipo = "saida",
                        Quantidade = baixa.Quantidade,
                        Observacao = KitsRegras.ObservacaoDaVenda(venda.Id, produto.Nome, componente.Nome),
                        LojaId = lojaId,
                    });
                    repositorio.Adicionar(new ItemVendaKitComponente { ItemVendaId = itemKit.Id, ProdutoId = componente.Id, NomeProduto = componente.Nome, Quantidade = baixa.Quantidade });
                }
                continue;
            }

            string nomeProduto = produto!.Nome;
            if (item.VariacaoId.HasValue)
            {
                var variacao = await repositorio.ObterVariacaoAsync(item.VariacaoId.Value, lojaId);
                if (variacao != null)
                {
                    nomeProduto = VendasRegras.NomeDoProdutoComVariacao(produto.Nome, variacao.Tamanho, variacao.Cor);

                    variacao.Estoque -= (int)item.Quantidade;
                    variacao.AtualizadoEm = DateTime.UtcNow;
                }
            }
            else
            {
                produto.Estoque -= item.Quantidade;
                produto.AtualizadoEm = DateTime.UtcNow;
            }

            repositorio.Adicionar(new ItemVenda
            {
                VendaId = venda.Id,
                ProdutoId = item.ProdutoId,
                NomeProduto = nomeProduto,
                Quantidade = item.Quantidade,
                PrecoUnitario = PrecoDoItem(item),
                Subtotal = item.Quantidade * PrecoDoItem(item),
                Bonificacao = item.Bonificacao,
                VariacaoId = item.VariacaoId,
                CodigoBarras = produto.CodigoBarras,
            });

            repositorio.Adicionar(new MovimentoEstoque
            {
                ProdutoId = item.ProdutoId!.Value,
                Tipo = "saida",
                Quantidade = item.Quantidade,
                Observacao = item.Bonificacao
                    ? BonificacoesRegras.ObservacaoDoMovimentoNaVenda(venda.Id, nomeProduto)
                    : $"Venda #{venda.Id.ToString()[..8]} - {nomeProduto}",
                LojaId = lojaId,
            });

            // Brinde: fica registrado no cliente, com o custo do produto
            if (item.Bonificacao)
            {
                repositorio.Adicionar(new Bonificacao
                {
                    LojaId = lojaId!.Value, ClienteId = req.ClienteId, NomeCliente = clienteDaVenda?.Nome ?? BonificacoesRegras.NomeSemCadastro,
                    ProdutoId = item.ProdutoId, VariacaoId = item.VariacaoId, NomeProduto = nomeProduto,
                    Quantidade = item.Quantidade, CustoUnitario = produto.PrecoCusto,
                    VendaId = venda.Id, UsuarioId = usuarioId,
                });
            }
        }

        // Desconta crédito usado do cliente
        if (req.CreditoUsado.HasValue && req.CreditoUsado > 0 && req.ClienteId.HasValue)
        {
            var clienteVenda = await repositorio.ObterClienteAsync(req.ClienteId.Value, lojaId);
            if (clienteVenda != null)
            {
                clienteVenda.CreditoLoja = Math.Max(0, clienteVenda.CreditoLoja - req.CreditoUsado.Value);
            }
        }

        // Comissão do funcionário sobre a venda — só itens que não vieram de um
        // agendamento (esses já geram comissão própria quando o agendamento é
        // concluído; comissionar de novo aqui duplicaria o valor).
        if (funcionario != null && funcionario.ComissaoVendasAtiva && funcionario.ComissaoVendasPercentual is > 0)
        {
            decimal baseComissao = req.Itens
                .Where(i => !i.AgendamentoId.HasValue)
                .Sum(i => i.Quantidade * PrecoDoItem(i));

            if (baseComissao > 0)
            {
                var valorComissaoVenda = VendasRegras.ValorDaComissao(baseComissao, funcionario.ComissaoVendasPercentual.Value);
                repositorio.Adicionar(new ComissaoFuncionario
                {
                    LojaId = lojaId!.Value,
                    ProfissionalId = funcionario.Id,
                    OrigemTipo = "venda",
                    OrigemId = venda.Id,
                    ValorServico = baseComissao,
                    ComissaoPercentual = funcionario.ComissaoVendasPercentual.Value,
                    ValorComissao = valorComissaoVenda,
                });
            }
        }

        await repositorio.SalvarAsync();

        var vendaSalva = await repositorio.ObterVendaCompletaAsync(venda.Id);

        return Resultado.Ok(ParaDto(vendaSalva!));
    }
}
