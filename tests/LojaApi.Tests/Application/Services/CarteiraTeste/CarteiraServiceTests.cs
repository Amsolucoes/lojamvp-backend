using LojaApi.Application.Carteira;
using LojaApi.Domain.Carteira;
using LojaApi.Models;
using LojaApi.Shared.Application;
using LojaApi.Tests.Suporte.Falsos;

namespace LojaApi.Tests.Application.Services.CarteiraTeste;

// Service da carteira do cliente, testado com repositório em memória (sem banco, sem HTTP).
public class CarteiraServiceTests
{
    private readonly RepositorioCarteiraFalso _repo = new();
    private readonly Guid _loja = Guid.NewGuid();
    private CarteiraService Servico() => new(_repo);

    private Cliente NovoCliente(decimal? limite = null, Guid? loja = null)
    {
        var c = new Cliente { LojaId = loja ?? _loja, Nome = "Maria", Telefone = "67999990000", LimiteCarteira = limite };
        _repo.Clientes.Add(c);
        return c;
    }

    private MovimentoCarteira Compra(Cliente c, decimal valor, Guid? venda = null)
    {
        var m = MovimentoCarteira.DeCompra(_loja, c.Id, venda ?? Guid.NewGuid(), valor, DateTime.UtcNow);
        _repo.Movimentos.Add(m);
        return m;
    }

    private static ReceberCarteiraRequest Recebimento(decimal valor = 50m, string forma = "pix", Guid? conta = null) =>
        new(valor, forma, null, null, conta);

    // ── Compra vinda da venda (quem salva é o repository de Vendas) ───────────

    [Fact]
    public async Task Compra_da_venda_sem_cliente_e_recusada_e_nao_deixa_rastro()
    {
        var r = await Servico().LancarCompraDaVendaAsync(_loja, null, Guid.NewGuid(), 100m, DateTime.UtcNow);

        Assert.Equal(TipoResultado.Invalido, r.Tipo);
        Assert.Equal("Selecione um cliente para vender na carteira.", r.Mensagem);
        Assert.Empty(_repo.Movimentos);
    }

    [Fact]
    public async Task Compra_da_venda_de_cliente_inexistente_ou_de_outra_loja_e_recusada()
    {
        var deOutraLoja = NovoCliente(loja: Guid.NewGuid());

        var inexistente = await Servico().LancarCompraDaVendaAsync(_loja, Guid.NewGuid(), Guid.NewGuid(), 100m, DateTime.UtcNow);
        var alheio = await Servico().LancarCompraDaVendaAsync(_loja, deOutraLoja.Id, Guid.NewGuid(), 100m, DateTime.UtcNow);

        Assert.Equal(("Cliente não encontrado.", "Cliente não encontrado."), (inexistente.Mensagem, alheio.Mensagem));
        Assert.Empty(_repo.Movimentos);
    }

    [Fact]
    public async Task Compra_da_venda_acima_do_limite_e_recusada()
    {
        var c = NovoCliente(limite: 150m);
        Compra(c, 100m);

        var r = await Servico().LancarCompraDaVendaAsync(_loja, c.Id, Guid.NewGuid(), 60m, DateTime.UtcNow);

        Assert.Equal(TipoResultado.Invalido, r.Tipo);
        Assert.Single(_repo.Movimentos);
    }

    [Fact]
    public async Task Compra_da_venda_dentro_do_limite_fica_pendente_no_repositorio_sem_salvar()
    {
        var c = NovoCliente(limite: 150m);
        var venda = Guid.NewGuid();

        var r = await Servico().LancarCompraDaVendaAsync(_loja, c.Id, venda, 150m, DateTime.UtcNow);

        Assert.Equal(TipoResultado.Ok, r.Tipo);
        var compra = Assert.Single(_repo.Movimentos);
        Assert.Equal((c.Id, venda, 150m, true), (compra.ClienteId, compra.VendaId, compra.Valor, compra.EhCompra()));
        Assert.Same(compra, r.Valor);
        Assert.Equal(0, _repo.Salvamentos);   // a venda salva tudo junto, na mesma transação
    }

    // ── Excluir a venda ──────────────────────────────────────────────────────

    [Fact]
    public async Task Excluir_venda_sem_compra_na_carteira_nao_faz_nada()
    {
        Assert.Null(await Servico().RemoverCompraDaVendaAsync(_loja, Guid.NewGuid()));
    }

    [Fact]
    public async Task Excluir_venda_remove_a_compra_do_repositorio_sem_salvar()
    {
        var c = NovoCliente();
        var venda = Guid.NewGuid();
        var compra = Compra(c, 100m, venda);

        var erro = await Servico().RemoverCompraDaVendaAsync(_loja, venda);

        Assert.Null(erro);
        Assert.DoesNotContain(compra, _repo.Movimentos);
        Assert.Equal(0, _repo.Salvamentos);
    }

    [Fact]
    public async Task Excluir_venda_ja_paga_em_parte_e_recusado_e_a_compra_continua()
    {
        var c = NovoCliente();
        var venda = Guid.NewGuid();
        var compra = Compra(c, 100m, venda);
        _repo.Movimentos.Add(MovimentoCarteira.DePagamento(_loja, c.Id, 30m, "pix", null, DateTime.UtcNow, Guid.NewGuid()));

        var erro = await Servico().RemoverCompraDaVendaAsync(_loja, venda);

        Assert.StartsWith("Não é possível excluir: esta venda foi lançada na carteira", erro);
        Assert.Contains(compra, _repo.Movimentos);
    }

    // ── Receber e desfazer ───────────────────────────────────────────────────

    [Fact]
    public async Task Receber_sem_loja_ou_de_cliente_inexistente_nao_grava_nada()
    {
        var c = NovoCliente();
        Compra(c, 100m);

        var semLoja = await Servico().ReceberAsync(null, c.Id, Recebimento());
        var inexistente = await Servico().ReceberAsync(_loja, Guid.NewGuid(), Recebimento());

        Assert.Equal((TipoResultado.Invalido, "Loja não encontrada."), (semLoja.Tipo, semLoja.Mensagem));
        Assert.Equal((TipoResultado.NaoEncontrado, "Cliente não encontrado."), (inexistente.Tipo, inexistente.Mensagem));
        Assert.Equal(0, _repo.Salvamentos);
        Assert.Empty(_repo.Entradas);
    }

    [Fact]
    public async Task Receber_grava_o_pagamento_e_a_entrada_no_caixa_e_salva_uma_vez()
    {
        var c = NovoCliente();
        Compra(c, 100m);

        var r = await Servico().ReceberAsync(_loja, c.Id, Recebimento(40m, "dinheiro"));

        Assert.Equal(TipoResultado.Ok, r.Tipo);
        var entrada = Assert.Single(_repo.Entradas);
        Assert.Equal(("entrada", 40m), (entrada.Tipo, entrada.Valor));
        Assert.Null(entrada.ContaBancariaId);
        var pagamento = Assert.Single(_repo.Movimentos, m => !m.EhCompra());
        Assert.Equal((40m, "dinheiro", entrada.Id, DateTimeKind.Utc), (pagamento.Valor, pagamento.FormaPagamento, pagamento.MovimentoCaixaId!.Value, pagamento.Data.Kind));
        Assert.Equal(12, pagamento.Data.Hour);
        Assert.Equal(1, _repo.Salvamentos);
        Assert.Empty(_repo.Ajustes);
    }

    [Fact]
    public async Task Receber_numa_conta_da_loja_espelha_a_entrada_na_conta_e_numa_conta_alheia_ignora()
    {
        var c = NovoCliente();
        Compra(c, 200m);
        var conta = new ContaBancaria { LojaId = _loja, Nome = "Pix" };
        var alheia = new ContaBancaria { LojaId = Guid.NewGuid(), Nome = "Outra" };
        _repo.Contas.AddRange([conta, alheia]);

        await Servico().ReceberAsync(_loja, c.Id, Recebimento(60m, "pix", conta.Id));
        await Servico().ReceberAsync(_loja, c.Id, Recebimento(40m, "pix", alheia.Id));

        var ajuste = Assert.Single(_repo.Ajustes);
        Assert.Equal((conta.Id, "entrada", 60m), (ajuste.ContaBancariaId, ajuste.Tipo, ajuste.Valor));
        var comConta = Assert.Single(_repo.Entradas, e => e.ContaBancariaId.HasValue);
        Assert.Equal((conta.Id, ajuste.Id), (comConta.ContaBancariaId!.Value, comConta.AjusteContaBancariaId!.Value));
        Assert.Equal(2, _repo.Entradas.Count);
    }

    [Fact]
    public async Task Receber_mais_que_o_saldo_e_recusado_e_nao_salva()
    {
        var c = NovoCliente();
        Compra(c, 100m);

        var r = await Servico().ReceberAsync(_loja, c.Id, Recebimento(100.01m));

        Assert.Equal(TipoResultado.Invalido, r.Tipo);
        Assert.Equal(0, _repo.Salvamentos);
        Assert.Empty(_repo.Entradas);
    }

    [Fact]
    public async Task Desfazer_recebimento_remove_pagamento_entrada_e_ajuste_e_salva()
    {
        var c = NovoCliente();
        Compra(c, 100m);
        var conta = new ContaBancaria { LojaId = _loja, Nome = "Pix" };
        _repo.Contas.Add(conta);
        var recebido = await Servico().ReceberAsync(_loja, c.Id, Recebimento(100m, "pix", conta.Id));
        var pagamentoId = (Guid)recebido.Valor!.GetType().GetProperty("id")!.GetValue(recebido.Valor)!;
        var ajusteId = Assert.Single(_repo.Ajustes).Id;
        var salvamentosAntes = _repo.Salvamentos;

        var r = await Servico().DesfazerRecebimentoAsync(_loja, c.Id, pagamentoId);

        Assert.Equal(TipoResultado.Ok, r.Tipo);
        Assert.Empty(_repo.Entradas);
        Assert.Equal([ajusteId], _repo.AjustesExcluidos);
        Assert.DoesNotContain(_repo.Movimentos, m => m.Id == pagamentoId);
        Assert.Equal(salvamentosAntes + 1, _repo.Salvamentos);
    }

    [Fact]
    public async Task Desfazer_recebimento_inexistente_ou_de_uma_compra_nao_acha()
    {
        var c = NovoCliente();
        var compra = Compra(c, 100m);

        var inexistente = await Servico().DesfazerRecebimentoAsync(_loja, c.Id, Guid.NewGuid());
        var daCompra = await Servico().DesfazerRecebimentoAsync(_loja, c.Id, compra.Id);
        var semLoja = await Servico().DesfazerRecebimentoAsync(null, c.Id, compra.Id);

        Assert.Equal((TipoResultado.NaoEncontrado, "Recebimento não encontrado."), (inexistente.Tipo, inexistente.Mensagem));
        Assert.Equal(TipoResultado.NaoEncontrado, daCompra.Tipo);
        Assert.Equal(TipoResultado.Invalido, semLoja.Tipo);
        Assert.Contains(compra, _repo.Movimentos);
    }

    // ── Receber escolhendo as compras ────────────────────────────────────────

    private MovimentoCarteira CompraNoDia(Cliente c, decimal valor, int diasAtras)
    {
        var m = MovimentoCarteira.DeCompra(_loja, c.Id, Guid.NewGuid(), valor, DateTime.UtcNow.Date.AddDays(-diasAtras));
        _repo.Movimentos.Add(m);
        return m;
    }

    private static T Ler<T>(object? o, string nome) => (T)o!.GetType().GetProperty(nome)!.GetValue(o)!;

    private async Task<List<(Guid VendaId, decimal EmAberto)>> EmAbertoAsync(Cliente c)
    {
        var r = await Servico().ObterAsync(_loja, c.Id);
        return Ler<IEnumerable<object>>(r.Valor, "emAberto").Select(x => (Ler<Guid>(x, "VendaId"), Ler<decimal>(x, "EmAberto"))).ToList();
    }

    [Fact]
    public async Task Receber_escolhendo_compras_abate_so_elas_e_guarda_a_escolha_no_pagamento()
    {
        var c = NovoCliente();
        var velha = CompraNoDia(c, 100m, 10); var b = CompraNoDia(c, 50m, 5); var d = CompraNoDia(c, 70m, 2);

        var r = await Servico().ReceberAsync(_loja, c.Id, Recebimento(120m) with { VendasIds = [d.VendaId!.Value, b.VendaId!.Value] });

        Assert.Equal(TipoResultado.Ok, r.Tipo);
        var pagamento = Assert.Single(_repo.Movimentos, m => !m.EhCompra());
        Assert.Equal([d.VendaId!.Value, b.VendaId!.Value], pagamento.VendasIds);
        Assert.Equal([(velha.VendaId!.Value, 100m)], await EmAbertoAsync(c));   // a mais antiga continua devendo, as 2 escolhidas quitaram
        Assert.Equal(1, _repo.Salvamentos);
    }

    [Fact]
    public async Task Receber_sem_escolher_continua_pagando_as_mais_antigas_primeiro()
    {
        var c = NovoCliente();
        var velha = CompraNoDia(c, 100m, 10); var nova = CompraNoDia(c, 50m, 2);

        await Servico().ReceberAsync(_loja, c.Id, Recebimento(120m));

        Assert.Null(Assert.Single(_repo.Movimentos, m => !m.EhCompra()).VendasIds);
        Assert.Equal([(nova.VendaId!.Value, 30m)], await EmAbertoAsync(c));
        Assert.NotNull(velha);
    }

    [Fact]
    public async Task Receber_com_lista_vazia_e_igual_a_sem_escolha()
    {
        var c = NovoCliente();
        CompraNoDia(c, 100m, 10); var nova = CompraNoDia(c, 50m, 2);

        await Servico().ReceberAsync(_loja, c.Id, Recebimento(100m) with { VendasIds = [] });

        Assert.Null(Assert.Single(_repo.Movimentos, m => !m.EhCompra()).VendasIds);
        Assert.Equal([(nova.VendaId!.Value, 50m)], await EmAbertoAsync(c));
    }

    [Fact]
    public async Task Receber_parte_de_uma_compra_escolhida_deixa_o_resto_nela()
    {
        var c = NovoCliente();
        CompraNoDia(c, 100m, 10); var b = CompraNoDia(c, 80m, 2);

        await Servico().ReceberAsync(_loja, c.Id, Recebimento(30m) with { VendasIds = [b.VendaId!.Value] });

        Assert.Equal(2, (await EmAbertoAsync(c)).Count);
        Assert.Equal(50m, (await EmAbertoAsync(c)).Single(x => x.VendaId == b.VendaId).EmAberto);
    }

    [Fact]
    public async Task Receber_mais_que_o_que_falta_nas_escolhidas_e_recusado_e_nao_grava_nada()
    {
        var c = NovoCliente();
        CompraNoDia(c, 100m, 10); var b = CompraNoDia(c, 50m, 2);

        var r = await Servico().ReceberAsync(_loja, c.Id, Recebimento(50.01m) with { VendasIds = [b.VendaId!.Value] });

        Assert.Equal(TipoResultado.Invalido, r.Tipo);
        Assert.Equal("O valor passa do que falta nas compras escolhidas (R$ 50,00). Diminua o valor ou marque mais compras.", r.Mensagem);
        Assert.Equal(0, _repo.Salvamentos);
        Assert.Empty(_repo.Entradas);
        Assert.DoesNotContain(_repo.Movimentos, m => !m.EhCompra());
    }

    [Fact]
    public async Task Receber_escolhendo_compra_ja_quitada_de_outro_cliente_ou_inexistente_e_recusado()
    {
        var c = NovoCliente(); var outro = NovoCliente();
        var minha = CompraNoDia(c, 100m, 5); CompraNoDia(c, 40m, 4);
        var doOutro = CompraNoDia(outro, 100m, 3);
        await Servico().ReceberAsync(_loja, c.Id, Recebimento(100m) with { VendasIds = [minha.VendaId!.Value] });   // quita a "minha"
        var salvamentos = _repo.Salvamentos;

        var quitada = await Servico().ReceberAsync(_loja, c.Id, Recebimento(10m) with { VendasIds = [minha.VendaId!.Value] });
        var alheia = await Servico().ReceberAsync(_loja, c.Id, Recebimento(10m) with { VendasIds = [doOutro.VendaId!.Value] });
        var inexistente = await Servico().ReceberAsync(_loja, c.Id, Recebimento(10m) with { VendasIds = [Guid.NewGuid()] });

        Assert.All(new[] { quitada, alheia, inexistente }, x => Assert.Equal(
            (TipoResultado.Invalido, "Uma das compras escolhidas não está em aberto para este cliente."), (x.Tipo, x.Mensagem)));
        Assert.Equal(salvamentos, _repo.Salvamentos);
    }

    [Fact]
    public async Task Receber_escolhendo_continua_respeitando_o_saldo_e_a_forma()
    {
        var c = NovoCliente();
        var a = CompraNoDia(c, 100m, 2);

        var semValor = await Servico().ReceberAsync(_loja, c.Id, Recebimento(0m) with { VendasIds = [a.VendaId!.Value] });
        var formaRuim = await Servico().ReceberAsync(_loja, c.Id, Recebimento(10m, "cheque") with { VendasIds = [a.VendaId!.Value] });

        Assert.Equal(TipoResultado.Invalido, semValor.Tipo);
        Assert.Equal("Forma de pagamento inválida.", formaRuim.Mensagem);
        Assert.Equal(0, _repo.Salvamentos);
    }

    [Fact]
    public async Task Desfazer_um_recebimento_escolhido_devolve_a_divida_nas_compras_certas()
    {
        var c = NovoCliente();
        var a = CompraNoDia(c, 100m, 10); var b = CompraNoDia(c, 50m, 5); var d = CompraNoDia(c, 70m, 2);
        var r = await Servico().ReceberAsync(_loja, c.Id, Recebimento(120m) with { VendasIds = [b.VendaId!.Value, d.VendaId!.Value] });
        var id = Ler<Guid>(r.Valor, "id");
        Assert.Equal([(a.VendaId!.Value, 100m)], await EmAbertoAsync(c));

        var desfeito = await Servico().DesfazerRecebimentoAsync(_loja, c.Id, id);

        Assert.Equal(TipoResultado.Ok, desfeito.Tipo);
        Assert.Equal(220m, Ler<decimal>(desfeito.Valor, "saldo"));
        Assert.Equal([(a.VendaId.Value, 100m), (b.VendaId.Value, 50m), (d.VendaId.Value, 70m)], await EmAbertoAsync(c));
    }

    [Fact]
    public async Task Pagamentos_antigos_sem_escolha_dao_o_mesmo_em_aberto_de_sempre()
    {
        var c = NovoCliente();
        var a = CompraNoDia(c, 100m, 10); var b = CompraNoDia(c, 50m, 5);
        _repo.Movimentos.Add(MovimentoCarteira.DePagamento(_loja, c.Id, 130m, "pix", null, DateTime.UtcNow.Date.AddHours(12), Guid.NewGuid()));

        Assert.Equal([(b.VendaId!.Value, 20m)], await EmAbertoAsync(c));
        Assert.NotNull(a);
    }

    [Fact]
    public async Task Movimentacao_mostra_o_que_cada_recebimento_escolhido_abateu()
    {
        var c = NovoCliente();
        var a = CompraNoDia(c, 100m, 10); var b = CompraNoDia(c, 50m, 5);
        await Servico().ReceberAsync(_loja, c.Id, Recebimento(50m) with { VendasIds = [b.VendaId!.Value] });

        var r = await Servico().MovimentacaoAsync(_loja);

        var vendas = Ler<IEnumerable<object>>(r.Valor, "vendas").ToList();
        Assert.Equal(100m, Ler<decimal>(vendas.Single(v => Ler<Guid>(v, "vendaId") == a.VendaId), "emAberto"));
        Assert.Equal(0m, Ler<decimal>(vendas.Single(v => Ler<Guid>(v, "vendaId") == b.VendaId), "emAberto"));
        var abateu = Ler<IEnumerable<object>>(Ler<IEnumerable<object>>(r.Valor, "recebimentos").Single(), "abateu").Single();
        Assert.Equal(b.VendaId, Ler<Guid>(abateu, "vendaId"));
    }

    [Fact]
    public async Task Excluir_venda_escolhida_num_recebimento_e_bloqueado_ate_desfazer_o_recebimento()
    {
        var c = NovoCliente();
        CompraNoDia(c, 100m, 10); var b = CompraNoDia(c, 50m, 5);
        var r = await Servico().ReceberAsync(_loja, c.Id, Recebimento(50m) with { VendasIds = [b.VendaId!.Value] });

        var bloqueada = await Servico().RemoverCompraDaVendaAsync(_loja, b.VendaId.Value);
        Assert.Contains("foi escolhida num recebimento", bloqueada);
        Assert.Contains(b, _repo.Movimentos);

        await Servico().DesfazerRecebimentoAsync(_loja, c.Id, Ler<Guid>(r.Valor, "id"));
        Assert.Null(await Servico().RemoverCompraDaVendaAsync(_loja, b.VendaId.Value));
        Assert.DoesNotContain(b, _repo.Movimentos);
    }

    [Fact]
    public async Task Excluir_venda_em_aberto_continua_permitido_mesmo_com_recebimento_escolhido_de_outra()
    {
        var c = NovoCliente();
        var velha = CompraNoDia(c, 100m, 10); var b = CompraNoDia(c, 50m, 5);
        await Servico().ReceberAsync(_loja, c.Id, Recebimento(50m) with { VendasIds = [b.VendaId!.Value] });

        Assert.Null(await Servico().RemoverCompraDaVendaAsync(_loja, velha.VendaId!.Value));
        Assert.Empty(await EmAbertoAsync(c));
    }

    // ── Limite ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Definir_limite_grava_e_salva_e_limite_negativo_nao_salva()
    {
        var c = NovoCliente();

        var ok = await Servico().DefinirLimiteAsync(_loja, c.Id, new DefinirLimiteCarteiraRequest(300m));
        var negativo = await Servico().DefinirLimiteAsync(_loja, c.Id, new DefinirLimiteCarteiraRequest(-1m));

        Assert.Equal(TipoResultado.Ok, ok.Tipo);
        Assert.Equal((300m, 1), (c.LimiteCarteira, _repo.Salvamentos));
        Assert.Equal(TipoResultado.Invalido, negativo.Tipo);
    }
}
