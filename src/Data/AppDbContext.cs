using LojaApi.Models;
using LojaApi.src.Models;
using LojaApi.src.Models.Etiquetas;
using LojaApi.src.Models.Fiscal;
using LojaApi.src.Models.Funcionarios;
using LojaApi.src.Models.OrdemServico;
using Microsoft.EntityFrameworkCore;
using LojaApi.Domain.Chacara;
using LojaApi.Domain.Bonificacoes;
using LojaApi.Domain.Carteira;

namespace LojaApi.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Produto> Produtos => Set<Produto>();
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<Venda> Vendas => Set<Venda>();
    public DbSet<ItemVenda> ItensVenda => Set<ItemVenda>();
    public DbSet<OrigemVenda> OrigensVenda => Set<OrigemVenda>();
    public DbSet<MovimentoEstoque> Movimentos => Set<MovimentoEstoque>();
    public DbSet<Loja> Lojas => Set<Loja>();
    public DbSet<UsuarioLoja> UsuariosLoja => Set<UsuarioLoja>();
    public DbSet<Pagamento> Pagamentos => Set<Pagamento>();
    public DbSet<PerfilLoja> PerfisLoja => Set<PerfilLoja>();
    public DbSet<CategoriaPerfilLoja> CategoriasPerfilLoja => Set<CategoriaPerfilLoja>();
    public DbSet<CampoExtraPerfil> CamposExtrasPerfil => Set<CampoExtraPerfil>();
    public DbSet<CategoriaLoja> CategoriasLoja => Set<CategoriaLoja>();
    public DbSet<CampoExtraLoja> CamposExtrasLoja => Set<CampoExtraLoja>();
    public DbSet<ProdutoVariacao> ProdutoVariacoes => Set<ProdutoVariacao>();
    public DbSet<KitItem> KitItens => Set<KitItem>();
    public DbSet<ItemVendaKitComponente> ItensVendaKitComponentes => Set<ItemVendaKitComponente>();
    public DbSet<Troca> Trocas => Set<Troca>();
    public DbSet<ItemTroca> ItensTroca => Set<ItemTroca>();
    public DbSet<Servico> Servicos => Set<Servico>();
    public DbSet<Agendamento> Agendamentos => Set<Agendamento>();
    public DbSet<ServicoPerfilLoja> ServicosPerfilLoja => Set<ServicoPerfilLoja>();
    public DbSet<Plano> Planos => Set<Plano>();
    public DbSet<AssinaturaCliente> AssinaturasCliente => Set<AssinaturaCliente>();
    public DbSet<PagamentoPlano> PagamentosPlano => Set<PagamentoPlano>();
    public DbSet<ConsumoPlano> ConsumosPlano => Set<ConsumoPlano>();
    public DbSet<ContaBancaria> ContasBancarias => Set<ContaBancaria>();
    public DbSet<LancamentoFixo> LancamentosFixos => Set<LancamentoFixo>();
    public DbSet<LancamentoFinanceiro> LancamentosFinanceiros => Set<LancamentoFinanceiro>();
    public DbSet<AjusteContaBancaria> AjustesContaBancaria => Set<AjusteContaBancaria>();
    public DbSet<AssinaturaPush> AssinaturasPush => Set<AssinaturaPush>();
    public DbSet<ConfirmacaoEmail> ConfirmacoesEmail => Set<ConfirmacaoEmail>();
    public DbSet<PlanejamentoFinanceiro> PlanejamentosFinanceiros => Set<PlanejamentoFinanceiro>();
    public DbSet<PlanejamentoCategoria> PlanejamentoCategorias => Set<PlanejamentoCategoria>();
    public DbSet<MetaPlanejamento> MetasPlanejamento => Set<MetaPlanejamento>();
    public DbSet<ExtratoImportacao> ExtratoImportacoes => Set<ExtratoImportacao>();
    public DbSet<ExtratoLinha> ExtratoLinhas => Set<ExtratoLinha>();
    public DbSet<CategoriaFinanceira> CategoriasFinanceiras => Set<CategoriaFinanceira>();
    public DbSet<CartaoCredito> CartoesCredito => Set<CartaoCredito>();
    public DbSet<LancamentoCartao> LancamentosCartao => Set<LancamentoCartao>();
    public DbSet<FaturaCartao> FaturasCartao => Set<FaturaCartao>();
    public DbSet<PagamentoAntecipadoFatura> PagamentosAntecipadosFatura => Set<PagamentoAntecipadoFatura>();
    public DbSet<CartaoLancamentoFixo> CartaoLancamentosFixos => Set<CartaoLancamentoFixo>();
    public DbSet<Turma> Turmas => Set<Turma>();
    public DbSet<MatriculaTurma> MatriculasTurma => Set<MatriculaTurma>();
    public DbSet<SessaoTurma> SessoesTurma => Set<SessaoTurma>();
    public DbSet<InscricaoSessao> InscricoesSessao => Set<InscricaoSessao>();
    public DbSet<ModuloPreco> ModulosPreco => Set<ModuloPreco>();
    public DbSet<Profissional> Profissionais => Set<Profissional>();
    public DbSet<Seguradora> Seguradoras => Set<Seguradora>();
    public DbSet<Oportunidade> Oportunidades => Set<Oportunidade>();
    public DbSet<Apolice> Apolices => Set<Apolice>();
    public DbSet<NfProdutoMapeamento> NfProdutoMapeamentos => Set<NfProdutoMapeamento>();
    public DbSet<NfImportada> NfsImportadas => Set<NfImportada>();
    public DbSet<VideoAjuda> VideosAjuda => Set<VideoAjuda>();
    public DbSet<CategoriaVideoAjuda> CategoriasVideoAjuda => Set<CategoriaVideoAjuda>();
    public DbSet<MovimentoCarteira> MovimentosCarteira => Set<MovimentoCarteira>();
    public DbSet<Bonificacao> Bonificacoes => Set<Bonificacao>();
    public DbSet<Reserva> Reservas => Set<Reserva>();
    public DbSet<ConfiguracaoPrecoChacara> ConfiguracoesPrecoChacara => Set<ConfiguracaoPrecoChacara>();
    public DbSet<FaixaPrecoChacara> FaixasPrecoChacara => Set<FaixaPrecoChacara>();
    public DbSet<HorarioChacara> HorariosChacara => Set<HorarioChacara>();
    public DbSet<FotoChacara> FotosChacara => Set<FotoChacara>();
    public DbSet<InfoChacara> InfosChacara => Set<InfoChacara>();
    public DbSet<PeriodoEspecialChacara> PeriodosEspeciaisChacara => Set<PeriodoEspecialChacara>();
    public DbSet<ComissaoServicoProfissional> ComissoesServicoProfissional => Set<ComissaoServicoProfissional>();
    public DbSet<ComissaoFuncionario> ComissoesFuncionario => Set<ComissaoFuncionario>();
    public DbSet<FechamentoComissao> FechamentosComissao => Set<FechamentoComissao>();
    public DbSet<ProdutoAcessorio> ProdutosAcessorio => Set<ProdutoAcessorio>();
    public DbSet<PedidoAcessorio> PedidosAcessorio => Set<PedidoAcessorio>();
    public DbSet<ItemPedidoAcessorio> ItensPedidoAcessorio => Set<ItemPedidoAcessorio>();
    public DbSet<MovimentoCaixa> MovimentosCaixa => Set<MovimentoCaixa>();
    public DbSet<ComunicadoEnviado> ComunicadosEnviados => Set<ComunicadoEnviado>();
    public DbSet<CategoriaAcessorio> CategoriasAcessorio => Set<CategoriaAcessorio>();
    public DbSet<AvaliacaoAcessorio> AvaliacoesAcessorio => Set<AvaliacaoAcessorio>();
    public DbSet<AvaliacaoChacara> AvaliacoesChacara => Set<AvaliacaoChacara>();
    public DbSet<ConfiguracaoEtiqueta> ConfiguracoesEtiqueta => Set<ConfiguracaoEtiqueta>();
    public DbSet<Marca> Marcas => Set<Marca>();
    public DbSet<Fornecedor> Fornecedores => Set<Fornecedor>();
    public DbSet<ConfiguracaoFiscal> ConfiguracoesFiscais => Set<ConfiguracaoFiscal>();
    public DbSet<EmissaoFiscal> EmissoesFiscais => Set<EmissaoFiscal>();
    public DbSet<ChecklistCategoria> ChecklistCategorias => Set<ChecklistCategoria>();
    public DbSet<ChecklistItem> ChecklistItens => Set<ChecklistItem>();
    public DbSet<OrcamentoServico> OrcamentosServico => Set<OrcamentoServico>();
    public DbSet<ItemOrcamentoServico> ItensOrcamentoServico => Set<ItemOrcamentoServico>();
    public DbSet<MecanicoOrcamento> MecanicosOrcamento => Set<MecanicoOrcamento>();
    public DbSet<ChecklistRespostaItem> ChecklistRespostasItem => Set<ChecklistRespostaItem>();
    public DbSet<ItemPatrimonio> ItensPatrimonio => Set<ItemPatrimonio>();
    public DbSet<ContagemPatrimonio> ContagensPatrimonio => Set<ContagemPatrimonio>();
    public DbSet<ItemContagemPatrimonio> ItensContagemPatrimonio => Set<ItemContagemPatrimonio>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        // Índices únicos
        mb.Entity<Usuario>().HasIndex(u => u.Email).IsUnique();
        mb.Entity<Produto>()
            .HasIndex(p => new { p.LojaId, p.CodigoBarras })
            .IsUnique()
            .HasDatabaseName("ix_produtos_codigo_barras")
            .HasFilter("codigo_barras IS NOT NULL AND codigo_barras <> ''");

        mb.Entity<Produto>()
            .HasOne(p => p.Marca).WithMany()
            .HasForeignKey(p => p.MarcaId).OnDelete(DeleteBehavior.SetNull);

        mb.Entity<Marca>()
            .HasIndex(m => new { m.LojaId, m.Nome });

        mb.Entity<Produto>()
            .HasOne(p => p.Fornecedor).WithMany(f => f.Produtos)
            .HasForeignKey(p => p.FornecedorId).OnDelete(DeleteBehavior.SetNull);

        mb.Entity<Fornecedor>()
            .HasIndex(f => new { f.LojaId, f.Nome });

        mb.Entity<ConfiguracaoFiscal>()
            .HasIndex(c => c.LojaId)
            .IsUnique();

        mb.Entity<EmissaoFiscal>()
            .HasOne(e => e.Venda).WithMany()
            .HasForeignKey(e => e.VendaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<EmissaoFiscal>()
            .HasIndex(e => new { e.LojaId, e.VendaId });

        // Venda excluída (exclusão lógica) some de todas as consultas; os dependentes seguem o mesmo filtro.
        // Para enxergá-la: IgnoreQueryFilters() (só "Vendas excluídas", restaurar e a exclusão da loja).
        mb.Entity<Venda>().HasQueryFilter(v => !v.Excluida);
        mb.Entity<ItemVenda>().HasQueryFilter(i => !i.Venda.Excluida);
        mb.Entity<ItemVendaKitComponente>().HasQueryFilter(c => !c.ItemVenda.Venda.Excluida);
        mb.Entity<EmissaoFiscal>().HasQueryFilter(e => !e.Venda.Excluida);

        // Relacionamentos
        mb.Entity<ItemVenda>()
            .HasOne(i => i.Venda)
            .WithMany(v => v.Itens)
            .HasForeignKey(i => i.VendaId)
            .OnDelete(DeleteBehavior.Cascade);

        mb.Entity<ItemVenda>()
            .HasOne(i => i.Produto).WithMany(p => p.ItensVenda)
            .HasForeignKey(i => i.ProdutoId).OnDelete(DeleteBehavior.SetNull);

        mb.Entity<ItemVenda>()
            .HasOne(i => i.Servico).WithMany()
            .HasForeignKey(i => i.ServicoId).OnDelete(DeleteBehavior.SetNull);

        mb.Entity<MovimentoEstoque>()
            .HasOne(m => m.Produto)
            .WithMany(p => p.Movimentos)
            .HasForeignKey(m => m.ProdutoId)
            .OnDelete(DeleteBehavior.Cascade);

        mb.Entity<Venda>()
            .HasOne(v => v.Cliente)
            .WithMany(c => c.Vendas)
            .HasForeignKey(v => v.ClienteId)
            .OnDelete(DeleteBehavior.SetNull);

        // ── Carteira do cliente (fiado) ─────────────────────────────
        mb.Entity<MovimentoCarteira>().HasOne<Loja>().WithMany()
            .HasForeignKey(m => m.LojaId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<MovimentoCarteira>().HasOne<Cliente>().WithMany()
            .HasForeignKey(m => m.ClienteId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<MovimentoCarteira>().HasOne<Venda>().WithMany()
            .HasForeignKey(m => m.VendaId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<MovimentoCarteira>().HasIndex(m => new { m.LojaId, m.ClienteId });

        // ── Bonificação (brinde dado ao cliente) ────────────────────
        // O histórico e o custo sobrevivem à exclusão do cliente e do produto (a chave vira nula); sai junto só com a loja ou com a venda
        mb.Entity<Bonificacao>().HasOne<Loja>().WithMany()
            .HasForeignKey(b => b.LojaId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<Bonificacao>().HasOne<Cliente>().WithMany()
            .HasForeignKey(b => b.ClienteId).OnDelete(DeleteBehavior.SetNull);
        mb.Entity<Bonificacao>().HasOne<Produto>().WithMany()
            .HasForeignKey(b => b.ProdutoId).OnDelete(DeleteBehavior.SetNull);
        mb.Entity<Bonificacao>().HasOne<Venda>().WithMany()
            .HasForeignKey(b => b.VendaId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<Bonificacao>().HasIndex(b => new { b.LojaId, b.ClienteId });
        mb.Entity<Bonificacao>().HasIndex(b => new { b.LojaId, b.CriadoEm });

        mb.Entity<Loja>().HasIndex(l => l.Email).IsUnique();
        mb.Entity<Loja>().HasIndex(l => l.SchemaNome).IsUnique();

        mb.Entity<UsuarioLoja>()
            .HasOne(ul => ul.Loja).WithMany(l => l.Usuarios)
            .HasForeignKey(ul => ul.LojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<UsuarioLoja>()
            .HasOne(ul => ul.Usuario).WithMany()
            .HasForeignKey(ul => ul.UsuarioId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<Pagamento>()
            .HasOne(p => p.Loja).WithMany(l => l.Pagamentos)
            .HasForeignKey(p => p.LojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<CategoriaPerfilLoja>()
            .HasOne(c => c.PerfilLoja).WithMany(p => p.Categorias)
            .HasForeignKey(c => c.PerfilLojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<ServicoPerfilLoja>()
            .HasOne(s => s.PerfilLoja).WithMany(p => p.Servicos)
            .HasForeignKey(s => s.PerfilLojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<CampoExtraPerfil>()
            .HasOne(c => c.PerfilLoja).WithMany(p => p.CamposExtras)
            .HasForeignKey(c => c.PerfilLojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<CategoriaLoja>()
            .HasOne(c => c.Loja).WithMany()
            .HasForeignKey(c => c.LojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<CampoExtraLoja>()
            .HasOne(c => c.Loja).WithMany()
            .HasForeignKey(c => c.LojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<ProdutoVariacao>()
            .HasOne(v => v.Produto).WithMany(p => p.Variacoes)
            .HasForeignKey(v => v.ProdutoId).OnDelete(DeleteBehavior.Cascade);

        // ── Kit promocional ──
        // O kit leva a composição junto na exclusão; um produto que é item de kit não pode ser excluído (Restrict)
        mb.Entity<KitItem>()
            .HasOne(k => k.Kit).WithMany(p => p.Componentes)
            .HasForeignKey(k => k.KitId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<KitItem>()
            .HasOne(k => k.Componente).WithMany()
            .HasForeignKey(k => k.ComponenteId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<KitItem>().HasIndex(k => k.KitId);
        mb.Entity<KitItem>().HasIndex(k => k.ComponenteId);

        // O que a venda do kit baixou: sai junto com o item da venda; o histórico sobrevive à exclusão do produto (a chave vira nula)
        mb.Entity<ItemVendaKitComponente>()
            .HasOne(c => c.ItemVenda).WithMany()
            .HasForeignKey(c => c.ItemVendaId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<ItemVendaKitComponente>()
            .HasOne<Produto>().WithMany()
            .HasForeignKey(c => c.ProdutoId).OnDelete(DeleteBehavior.SetNull);
        mb.Entity<ItemVendaKitComponente>().HasIndex(c => c.ItemVendaId);

        mb.Entity<Cliente>()
            .Property(c => c.DataNascimento)
            .HasColumnType("date");

        mb.Entity<Troca>()
            .HasOne(t => t.Cliente).WithMany()
            .HasForeignKey(t => t.ClienteId).OnDelete(DeleteBehavior.Restrict);

        mb.Entity<ItemTroca>()
            .HasOne(i => i.Troca).WithMany(t => t.Itens)
            .HasForeignKey(i => i.TrocaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<Servico>()
            .HasOne(s => s.Loja).WithMany()
            .HasForeignKey(s => s.LojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<Agendamento>()
            .HasOne(a => a.Loja).WithMany()
            .HasForeignKey(a => a.LojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<Agendamento>()
            .HasOne(a => a.Servico).WithMany()
            .HasForeignKey(a => a.ServicoId).OnDelete(DeleteBehavior.Restrict);

        mb.Entity<Agendamento>()
            .HasOne(a => a.Cliente).WithMany()
            .HasForeignKey(a => a.ClienteId).OnDelete(DeleteBehavior.SetNull);

        mb.Entity<Agendamento>()
            .Property(a => a.DataHora)
            .HasColumnType("timestamp without time zone");

        mb.Entity<Agendamento>()
            .HasOne(a => a.Venda).WithMany()
            .HasForeignKey(a => a.VendaId).OnDelete(DeleteBehavior.SetNull);

        mb.Entity<Loja>()
            .HasIndex(l => l.Slug)
            .IsUnique();

        mb.Entity<ConsumoPlano>()
            .HasOne<AssinaturaCliente>()
            .WithMany()
            .HasForeignKey(c => c.AssinaturaId)
            .OnDelete(DeleteBehavior.Cascade);

        mb.Entity<ContaBancaria>()
            .HasOne(c => c.Loja).WithMany()
            .HasForeignKey(c => c.LojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<CategoriaFinanceira>()
            .HasOne<Loja>().WithMany()
            .HasForeignKey(c => c.LojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<LancamentoFixo>()
            .HasOne(l => l.Categoria).WithMany()
            .HasForeignKey(l => l.CategoriaId).OnDelete(DeleteBehavior.SetNull);

        mb.Entity<LancamentoFinanceiro>()
            .HasOne(l => l.Categoria).WithMany()
            .HasForeignKey(l => l.CategoriaId).OnDelete(DeleteBehavior.SetNull);

        mb.Entity<AjusteContaBancaria>()
            .HasOne(a => a.ContaBancaria).WithMany()
            .HasForeignKey(a => a.ContaBancariaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<AssinaturaPush>()
            .HasIndex(a => a.Endpoint).IsUnique();

        // Confirmação de e-mail: só o hash do token fica no banco; sai junto com o usuário
        mb.Entity<ConfirmacaoEmail>()
            .HasOne(c => c.Usuario).WithMany()
            .HasForeignKey(c => c.UsuarioId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<ConfirmacaoEmail>().HasIndex(c => c.TokenHash).IsUnique();
        mb.Entity<ConfirmacaoEmail>().HasIndex(c => new { c.UsuarioId, c.CriadoEm });
        mb.Entity<ConfirmacaoEmail>().HasIndex(c => new { c.Ip, c.CriadoEm });

        // Conciliação bancária (extrato OFX): a mesma movimentação nunca entra duas vezes na mesma conta da loja
        mb.Entity<ExtratoImportacao>()
            .HasOne(i => i.ContaBancaria).WithMany()
            .HasForeignKey(i => i.ContaBancariaId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<ExtratoImportacao>().HasIndex(i => new { i.LojaId, i.ContaBancariaId, i.CriadoEm });
        mb.Entity<ExtratoLinha>()
            .HasOne(l => l.Importacao).WithMany()
            .HasForeignKey(l => l.ImportacaoId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<ExtratoLinha>().HasIndex(l => new { l.LojaId, l.ContaBancariaId, l.FitId }).IsUnique();
        mb.Entity<ExtratoLinha>().HasIndex(l => new { l.LojaId, l.ContaBancariaId, l.Status, l.Data });
        mb.Entity<ExtratoLinha>().HasIndex(l => l.LancamentoId);
        mb.Entity<ExtratoLinha>().HasIndex(l => l.TransferenciaGrupoId);

        mb.Entity<PlanejamentoFinanceiro>()
            .HasIndex(p => p.LojaId).IsUnique();

        mb.Entity<PlanejamentoCategoria>()
            .HasIndex(p => new { p.LojaId, p.CategoriaId, p.Tipo }).IsUnique();

        mb.Entity<CartaoCredito>()
            .HasOne(c => c.ContaBancaria).WithMany()
            .HasForeignKey(c => c.ContaBancariaId).OnDelete(DeleteBehavior.Restrict);

        mb.Entity<LancamentoCartao>()
            .HasOne(l => l.CartaoCredito).WithMany()
            .HasForeignKey(l => l.CartaoCreditoId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<LancamentoCartao>()
            .HasOne(l => l.Categoria).WithMany()
            .HasForeignKey(l => l.CategoriaId).OnDelete(DeleteBehavior.SetNull);

        mb.Entity<FaturaCartao>()
            .HasOne(f => f.CartaoCredito).WithMany()
            .HasForeignKey(f => f.CartaoCreditoId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<FaturaCartao>()
            .HasOne(f => f.ContaBancaria).WithMany()
            .HasForeignKey(f => f.ContaBancariaId).OnDelete(DeleteBehavior.SetNull);

        mb.Entity<PagamentoAntecipadoFatura>()
           .HasOne(p => p.FaturaCartao).WithMany()
           .HasForeignKey(p => p.FaturaCartaoId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<PagamentoAntecipadoFatura>()
            .HasOne(p => p.ContaBancaria).WithMany()
            .HasForeignKey(p => p.ContaBancariaId).OnDelete(DeleteBehavior.Restrict);

        mb.Entity<CartaoLancamentoFixo>()
            .HasOne(c => c.CartaoCredito).WithMany()
            .HasForeignKey(c => c.CartaoCreditoId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<CartaoLancamentoFixo>()
            .HasOne(c => c.Categoria).WithMany()
            .HasForeignKey(c => c.CategoriaId).OnDelete(DeleteBehavior.SetNull);

        mb.Entity<MatriculaTurma>()
            .HasOne(m => m.Turma).WithMany()
            .HasForeignKey(m => m.TurmaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<SessaoTurma>()
            .HasOne(s => s.Turma).WithMany()
            .HasForeignKey(s => s.TurmaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<InscricaoSessao>()
            .HasOne(i => i.SessaoTurma).WithMany()
            .HasForeignKey(i => i.SessaoTurmaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<Oportunidade>()
            .HasOne(o => o.Seguradora).WithMany()
            .HasForeignKey(o => o.SeguradoraId).OnDelete(DeleteBehavior.SetNull);

        mb.Entity<Apolice>()
            .HasOne(a => a.Seguradora).WithMany()
            .HasForeignKey(a => a.SeguradoraId).OnDelete(DeleteBehavior.Restrict);

        mb.Entity<NfProdutoMapeamento>()
            .HasIndex(m => new { m.LojaId, m.CnpjFornecedor, m.CodigoFornecedor })
            .IsUnique();

        mb.Entity<NfProdutoMapeamento>()
            .HasOne(m => m.Produto).WithMany()
            .HasForeignKey(m => m.ProdutoId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<NfImportada>()
            .HasIndex(n => new { n.LojaId, n.ChaveAcesso })
            .IsUnique()
            .HasDatabaseName("ix_nfs_importadas_chave_acesso")
            .HasFilter("chave_acesso IS NOT NULL AND chave_acesso <> '' AND NOT desfeita");

        mb.Entity<NfImportada>()
            .HasOne(n => n.Fornecedor).WithMany()
            .HasForeignKey(n => n.FornecedorId).OnDelete(DeleteBehavior.SetNull);

        mb.Entity<NfImportada>()
            .Property(n => n.Origem)
            .HasDefaultValue("xml");

        mb.Entity<Reserva>()
            .HasOne<Loja>().WithMany()
            .HasForeignKey(r => r.LojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<Reserva>()
            .HasIndex(r => new { r.LojaId, r.DataInicio, r.DataFim });

        mb.Entity<AvaliacaoChacara>()
            .HasOne(a => a.Reserva).WithMany()
            .HasForeignKey(a => a.ReservaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<AvaliacaoChacara>()
            .HasIndex(a => a.ReservaId)
            .IsUnique();

        mb.Entity<ConfiguracaoEtiqueta>()
            .HasIndex(c => c.LojaId); // não é mais único — permite vários modelos por loja

        mb.Entity<Reserva>()
            .Property(r => r.Valor)
            .HasColumnType("decimal(10,2)");

        mb.Entity<ConfiguracaoPrecoChacara>()
            .HasOne<Loja>().WithMany()
            .HasForeignKey(c => c.LojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<ConfiguracaoPrecoChacara>()
            .HasIndex(c => c.LojaId)
            .IsUnique();

        mb.Entity<FaixaPrecoChacara>()
            .HasOne<Loja>().WithMany()
            .HasForeignKey(f => f.LojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<FaixaPrecoChacara>()
            .HasIndex(f => new { f.LojaId, f.PessoasAte });

        mb.Entity<FaixaPrecoChacara>()
            .Property(f => f.ValorDiariaSemana).HasColumnType("decimal(10,2)");
        mb.Entity<FaixaPrecoChacara>()
            .Property(f => f.ValorDiariaFimSemana).HasColumnType("decimal(10,2)");
        mb.Entity<FaixaPrecoChacara>()
            .Property(f => f.ValorPacote2DiasFimSemana).HasColumnType("decimal(10,2)");

        mb.Entity<HorarioChacara>()
            .HasOne<Loja>().WithMany()
            .HasForeignKey(h => h.LojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<HorarioChacara>()
            .HasIndex(h => new { h.LojaId, h.Tipo, h.Hora })
            .IsUnique();

        mb.Entity<HorarioChacara>()
            .Property(h => h.Ajuste).HasColumnType("decimal(10,2)");

        mb.Entity<FotoChacara>()
            .HasOne<Loja>().WithMany()
            .HasForeignKey(f => f.LojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<FotoChacara>()
            .HasIndex(f => new { f.LojaId, f.Ordem });

        mb.Entity<InfoChacara>()
            .HasOne<Loja>().WithMany()
            .HasForeignKey(i => i.LojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<InfoChacara>()
            .HasIndex(i => i.LojaId)
            .IsUnique();

        mb.Entity<PeriodoEspecialChacara>()
            .HasOne<Loja>().WithMany()
            .HasForeignKey(p => p.LojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<PeriodoEspecialChacara>()
            .HasIndex(p => new { p.LojaId, p.DataInicio, p.DataFim });

        mb.Entity<PeriodoEspecialChacara>()
            .Property(p => p.ValorTotal)
            .HasColumnType("decimal(10,2)");

        mb.Entity<ComissaoServicoProfissional>()
            .HasIndex(c => new { c.ProfissionalId, c.ServicoId })
            .IsUnique();

        mb.Entity<ComissaoServicoProfissional>()
            .HasOne(c => c.Profissional).WithMany(p => p.ComissoesPorServico)
            .HasForeignKey(c => c.ProfissionalId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<ComissaoFuncionario>()
            .HasOne(c => c.Profissional).WithMany()
            .HasForeignKey(c => c.ProfissionalId).OnDelete(DeleteBehavior.Restrict);

        mb.Entity<ComissaoFuncionario>()
            .HasOne(c => c.Agendamento).WithMany()
            .HasForeignKey(c => c.AgendamentoId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Cascade);

        mb.Entity<ComissaoFuncionario>()
            .HasIndex(c => new { c.OrigemTipo, c.OrigemId });

        mb.Entity<FechamentoComissao>()
            .HasOne(f => f.Profissional).WithMany()
            .HasForeignKey(f => f.ProfissionalId).OnDelete(DeleteBehavior.Restrict);

        mb.Entity<ItemPedidoAcessorio>()
            .HasOne(i => i.Pedido).WithMany(p => p.Itens)
            .HasForeignKey(i => i.PedidoId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<ItemPedidoAcessorio>()
            .HasOne(i => i.Produto).WithMany()
            .HasForeignKey(i => i.ProdutoId).OnDelete(DeleteBehavior.Restrict);

        mb.Entity<AvaliacaoAcessorio>()
            .HasOne(a => a.Produto).WithMany()
            .HasForeignKey(a => a.ProdutoId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<AvaliacaoAcessorio>()
            .HasOne(a => a.Pedido).WithMany()
            .HasForeignKey(a => a.PedidoId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<AvaliacaoAcessorio>()
            .HasIndex(a => new { a.PedidoId, a.ProdutoId })
            .IsUnique(); // um pedido só pode avaliar cada produto uma vez

        mb.Entity<MovimentoCaixa>()
            .HasOne(m => m.Loja).WithMany()
            .HasForeignKey(m => m.LojaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<MovimentoCaixa>()
            .HasOne(m => m.OrigemVenda).WithMany()
            .HasForeignKey(m => m.OrigemVendaId).OnDelete(DeleteBehavior.SetNull);

        // ── Ordem de Serviço ────────────────────────────────────────
        mb.Entity<ChecklistItem>()
            .HasOne(i => i.Categoria).WithMany(c => c.Itens)
            .HasForeignKey(i => i.CategoriaId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<ItemOrcamentoServico>()
            .HasOne(i => i.Orcamento).WithMany(o => o.Itens)
            .HasForeignKey(i => i.OrcamentoId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<ItemOrcamentoServico>()
            .HasOne(i => i.Produto).WithMany()
            .HasForeignKey(i => i.ProdutoId).OnDelete(DeleteBehavior.SetNull);

        mb.Entity<MecanicoOrcamento>()
            .HasOne(m => m.Orcamento).WithMany(o => o.Mecanicos)
            .HasForeignKey(m => m.OrcamentoId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<MecanicoOrcamento>()
            .HasOne(m => m.Profissional).WithMany()
            .HasForeignKey(m => m.ProfissionalId).OnDelete(DeleteBehavior.Restrict);

        mb.Entity<ChecklistRespostaItem>()
            .HasOne(r => r.Orcamento).WithMany(o => o.ChecklistRespostas)
            .HasForeignKey(r => r.OrcamentoId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<ChecklistRespostaItem>()
            .HasOne(r => r.ChecklistItem).WithMany()
            .HasForeignKey(r => r.ChecklistItemId).OnDelete(DeleteBehavior.Restrict);

        mb.Entity<OrcamentoServico>()
            .HasIndex(o => new { o.LojaId, o.Status });

        mb.Entity<OrcamentoServico>()
            .HasIndex(o => new { o.LojaId, o.Placa });

        // ── Patrimônio ──────────────────────────────────────────────
        mb.Entity<ItemPatrimonio>()
            .HasIndex(i => new { i.LojaId, i.Ativo });

        mb.Entity<ContagemPatrimonio>()
            .HasIndex(c => new { c.LojaId, c.DataContagem });

        mb.Entity<ItemContagemPatrimonio>()
            .HasOne(i => i.Contagem).WithMany(c => c.Itens)
            .HasForeignKey(i => i.ContagemId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<ItemContagemPatrimonio>()
            .HasOne(i => i.ItemPatrimonio).WithMany()
            .HasForeignKey(i => i.ItemPatrimonioId).OnDelete(DeleteBehavior.Restrict);

        // Snake_case para PostgreSQL
        foreach (var entity in mb.Model.GetEntityTypes())
        {
            entity.SetTableName(ToSnakeCase(entity.GetTableName()!));
            foreach (var prop in entity.GetProperties())
                prop.SetColumnName(ToSnakeCase(prop.GetColumnName()!));
            foreach (var key in entity.GetKeys())
                key.SetName(ToSnakeCase(key.GetName()!));
            foreach (var fk in entity.GetForeignKeys())
                fk.SetConstraintName(ToSnakeCase(fk.GetConstraintName()!));
            foreach (var idx in entity.GetIndexes())
                idx.SetDatabaseName(ToSnakeCase(idx.GetDatabaseName()!));
        }

        // Entidades dos módulos (namespace LojaApi.Domain.*): nome da FK determinístico. O EF percorre os tipos em ordem alfabética
        // do nome completo e, no laço acima, o nome padrão da FK depende de a tabela da outra ponta já ter sido renomeada ou não;
        // então mover o namespace de uma entidade mudaria o nome no modelo (e geraria ruído numa futura migration).
        // O padrão abaixo reproduz os nomes que já existem no banco: f_k_<tabela>_<tabela principal>_<colunas>.
        // Exceção histórica: este nome já nasceu com dois sublinhados e é o que está no banco.
        var nomesHistoricosDeFk = new Dictionary<string, string>
        {
            ["avaliacoes_chacara|reservas"] = "f_k_avaliacoes_chacara__reservas_reserva_id",
        };
        foreach (var entity in mb.Model.GetEntityTypes().Where(e => e.ClrType.Namespace?.StartsWith("LojaApi.Domain.") == true))
            foreach (var fk in entity.GetForeignKeys())
            {
                var tabela = entity.GetTableName();
                var principal = fk.PrincipalEntityType.GetTableName();
                fk.SetConstraintName(nomesHistoricosDeFk.TryGetValue($"{tabela}|{principal}", out var historico)
                    ? historico
                    : $"f_k_{tabela}_{principal}_{string.Join("_", fk.Properties.Select(p => p.GetColumnName()))}");
            }

        // Seed — usuário admin padrão
        mb.Entity<Usuario>().HasData(new Usuario
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000001"),
            Nome = "Administrador",
            Email = "admin@loja.com",
            SenhaHash = BCrypt.Net.BCrypt.HashPassword("admin123"),
            Role = "admin",
            Ativo = true,
            CriadoEm = DateTime.UtcNow,
            EmailConfirmadoEm = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        });

        mb.Entity<Usuario>().HasData(new Usuario
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000002"),
            Nome = "Super Admin",
            Email = "superadmin@suaempresa.com",
            SenhaHash = "$2a$11$pJv1QqzqQHz4rG17gLCUoORPXG8/9fS3mtJpTuULzEYV/qc7heetu",
            Role = "superadmin",
            Ativo = true,
            CriadoEm = DateTime.UtcNow,
            EmailConfirmadoEm = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        });

        // ── Perfil: Loja personalizada (em branco) ────────────────────────
        var perfilBranco = Guid.Parse("10000000-0000-0000-0000-000000000009");
        mb.Entity<PerfilLoja>().HasData(new PerfilLoja
        {
            Id = perfilBranco,
            Nome = "Começar do zero",
            Descricao = "Loja em branco — você cria suas próprias categorias",
            Icone = "🏬",
            Ativo = true,
            TipoPlanoAplica = "loja",
            CriadoEm = DateTime.UtcNow,
        });

        // ── Perfil: Semi Joias e Maquiagem ────────────────────────────────
        var perfilJoias = Guid.Parse("10000000-0000-0000-0000-000000000001");
        mb.Entity<PerfilLoja>().HasData(new PerfilLoja
        {
            Id = perfilJoias,
            Nome = "Semi Joias e Maquiagem",
            Descricao = "Para lojas de semi joias, bijuterias e maquiagem",
            Icone = "💍",
            Ativo = true,
            CriadoEm = DateTime.UtcNow,
        });
        mb.Entity<CategoriaPerfilLoja>().HasData(
            new CategoriaPerfilLoja { Id = Guid.Parse("11000000-0000-0000-0000-000000000001"), PerfilLojaId = perfilJoias, Nome = "Semi Joias", Ordem = 0 },
            new CategoriaPerfilLoja { Id = Guid.Parse("11000000-0000-0000-0000-000000000002"), PerfilLojaId = perfilJoias, Nome = "Maquiagem", Ordem = 1 },
            new CategoriaPerfilLoja { Id = Guid.Parse("11000000-0000-0000-0000-000000000003"), PerfilLojaId = perfilJoias, Nome = "Acessórios", Ordem = 2 },
            new CategoriaPerfilLoja { Id = Guid.Parse("11000000-0000-0000-0000-000000000004"), PerfilLojaId = perfilJoias, Nome = "Outro", Ordem = 3 }
        );

        // ── Perfil: Vestuário ─────────────────────────────────────────────
        var perfilVest = Guid.Parse("10000000-0000-0000-0000-000000000002");
        mb.Entity<PerfilLoja>().HasData(new PerfilLoja
        {
            Id = perfilVest,
            Nome = "Vestuário",
            Descricao = "Para lojas de roupas e moda",
            Icone = "👕",
            Ativo = true,
            CriadoEm = DateTime.UtcNow,
        });
        mb.Entity<CategoriaPerfilLoja>().HasData(
            new CategoriaPerfilLoja { Id = Guid.Parse("12000000-0000-0000-0000-000000000001"), PerfilLojaId = perfilVest, Nome = "Camiseta", Ordem = 0, TipoTamanho = "letra" },
            new CategoriaPerfilLoja { Id = Guid.Parse("12000000-0000-0000-0000-000000000002"), PerfilLojaId = perfilVest, Nome = "Calça Jeans", Ordem = 1, TipoTamanho = "numero" },
            new CategoriaPerfilLoja { Id = Guid.Parse("12000000-0000-0000-0000-000000000003"), PerfilLojaId = perfilVest, Nome = "Vestido", Ordem = 2, TipoTamanho = "letra" },
            new CategoriaPerfilLoja { Id = Guid.Parse("12000000-0000-0000-0000-000000000004"), PerfilLojaId = perfilVest, Nome = "Bermuda", Ordem = 3, TipoTamanho = "numero" },
            new CategoriaPerfilLoja { Id = Guid.Parse("12000000-0000-0000-0000-000000000005"), PerfilLojaId = perfilVest, Nome = "Blusa", Ordem = 4, TipoTamanho = "letra" },
            new CategoriaPerfilLoja { Id = Guid.Parse("12000000-0000-0000-0000-000000000006"), PerfilLojaId = perfilVest, Nome = "Casaco", Ordem = 5, TipoTamanho = "letra" },
            new CategoriaPerfilLoja { Id = Guid.Parse("12000000-0000-0000-0000-000000000007"), PerfilLojaId = perfilVest, Nome = "Outro", Ordem = 6, TipoTamanho = "letra" }
        );
        mb.Entity<CampoExtraPerfil>().HasData(
            new CampoExtraPerfil
            {
                Id = Guid.Parse("13000000-0000-0000-0000-000000000001"),
                PerfilLojaId = perfilVest,
                Chave = "tamanho",
                Label = "Tamanho",
                Tipo = "lista",
                Opcoes = "PP,P,M,G,GG,XG",
                Obrigatorio = true,
                Ordem = 0,
            },
            new CampoExtraPerfil
            {
                Id = Guid.Parse("13000000-0000-0000-0000-000000000002"),
                PerfilLojaId = perfilVest,
                Chave = "cor",
                Label = "Cor",
                Tipo = "texto",
                Obrigatorio = false,
                Ordem = 1,
            }
        );

        // ── Perfil: Calçados ──────────────────────────────────────────────
        var perfilCalc = Guid.Parse("10000000-0000-0000-0000-000000000003");
        mb.Entity<PerfilLoja>().HasData(new PerfilLoja
        {
            Id = perfilCalc,
            Nome = "Calçados",
            Descricao = "Para lojas de sapatos, tênis e sandálias",
            Icone = "👟",
            Ativo = true,
            CriadoEm = DateTime.UtcNow,
        });
        mb.Entity<CategoriaPerfilLoja>().HasData(
            new CategoriaPerfilLoja { Id = Guid.Parse("14000000-0000-0000-0000-000000000001"), PerfilLojaId = perfilCalc, Nome = "Tênis", Ordem = 0 },
            new CategoriaPerfilLoja { Id = Guid.Parse("14000000-0000-0000-0000-000000000002"), PerfilLojaId = perfilCalc, Nome = "Sandália", Ordem = 1 },
            new CategoriaPerfilLoja { Id = Guid.Parse("14000000-0000-0000-0000-000000000003"), PerfilLojaId = perfilCalc, Nome = "Bota", Ordem = 2 },
            new CategoriaPerfilLoja { Id = Guid.Parse("14000000-0000-0000-0000-000000000004"), PerfilLojaId = perfilCalc, Nome = "Sapato", Ordem = 3 },
            new CategoriaPerfilLoja { Id = Guid.Parse("14000000-0000-0000-0000-000000000005"), PerfilLojaId = perfilCalc, Nome = "Chinelo", Ordem = 4 }
        );
        mb.Entity<CampoExtraPerfil>().HasData(
            new CampoExtraPerfil
            {
                Id = Guid.Parse("15000000-0000-0000-0000-000000000001"),
                PerfilLojaId = perfilCalc,
                Chave = "numero",
                Label = "Número",
                Tipo = "lista",
                Opcoes = "33,34,35,36,37,38,39,40,41,42,43,44,45",
                Obrigatorio = true,
                Ordem = 0,
            },
            new CampoExtraPerfil
            {
                Id = Guid.Parse("15000000-0000-0000-0000-000000000002"),
                PerfilLojaId = perfilCalc,
                Chave = "cor",
                Label = "Cor",
                Tipo = "texto",
                Obrigatorio = false,
                Ordem = 1,
            }
        );

        // ── Perfil: Pet Shop ──────────────────────────────────────────────
        var perfilPet = Guid.Parse("10000000-0000-0000-0000-000000000004");
        mb.Entity<PerfilLoja>().HasData(new PerfilLoja
        {
            Id = perfilPet,
            Nome = "Pet Shop",
            Descricao = "Para pet shops: ração a granel, petiscos, acessórios e mais",
            Icone = "🐾",
            Ativo = true,
            CriadoEm = DateTime.UtcNow,
        });
        mb.Entity<CategoriaPerfilLoja>().HasData(
            new CategoriaPerfilLoja { Id = Guid.Parse("16000000-0000-0000-0000-000000000001"), PerfilLojaId = perfilPet, Nome = "Ração", Ordem = 0 },
            new CategoriaPerfilLoja { Id = Guid.Parse("16000000-0000-0000-0000-000000000002"), PerfilLojaId = perfilPet, Nome = "Petiscos", Ordem = 1 },
            new CategoriaPerfilLoja { Id = Guid.Parse("16000000-0000-0000-0000-000000000003"), PerfilLojaId = perfilPet, Nome = "Brinquedos", Ordem = 2 },
            new CategoriaPerfilLoja { Id = Guid.Parse("16000000-0000-0000-0000-000000000004"), PerfilLojaId = perfilPet, Nome = "Higiene", Ordem = 3 },
            new CategoriaPerfilLoja { Id = Guid.Parse("16000000-0000-0000-0000-000000000005"), PerfilLojaId = perfilPet, Nome = "Acessórios", Ordem = 4 },
            new CategoriaPerfilLoja { Id = Guid.Parse("16000000-0000-0000-0000-000000000006"), PerfilLojaId = perfilPet, Nome = "Medicamentos", Ordem = 5 }
        );

        // ── Perfil: Conveniência ──────────────────────────────────────────
        var perfilConv = Guid.Parse("10000000-0000-0000-0000-000000000005");
        mb.Entity<PerfilLoja>().HasData(new PerfilLoja
        {
            Id = perfilConv,
            Nome = "Conveniência",
            Descricao = "Para lojas de conveniência, mercadinhos e similares",
            Icone = "🏪",
            Ativo = true,
            CriadoEm = DateTime.UtcNow,
        });
        mb.Entity<CategoriaPerfilLoja>().HasData(
            new CategoriaPerfilLoja { Id = Guid.Parse("17000000-0000-0000-0000-000000000001"), PerfilLojaId = perfilConv, Nome = "Bebidas", Ordem = 0 },
            new CategoriaPerfilLoja { Id = Guid.Parse("17000000-0000-0000-0000-000000000002"), PerfilLojaId = perfilConv, Nome = "Salgados", Ordem = 1 },
            new CategoriaPerfilLoja { Id = Guid.Parse("17000000-0000-0000-0000-000000000003"), PerfilLojaId = perfilConv, Nome = "Doces", Ordem = 2 },
            new CategoriaPerfilLoja { Id = Guid.Parse("17000000-0000-0000-0000-000000000004"), PerfilLojaId = perfilConv, Nome = "Cigarros", Ordem = 3 },
            new CategoriaPerfilLoja { Id = Guid.Parse("17000000-0000-0000-0000-000000000005"), PerfilLojaId = perfilConv, Nome = "Higiene", Ordem = 4 },
            new CategoriaPerfilLoja { Id = Guid.Parse("17000000-0000-0000-0000-000000000006"), PerfilLojaId = perfilConv, Nome = "Limpeza", Ordem = 5 },
            new CategoriaPerfilLoja { Id = Guid.Parse("17000000-0000-0000-0000-000000000007"), PerfilLojaId = perfilConv, Nome = "Mercearia", Ordem = 6 }
        );

        // ── Perfil: Material de Construção ─────────────────────────────────
        var perfilMat = Guid.Parse("10000000-0000-0000-0000-000000000006");
        mb.Entity<PerfilLoja>().HasData(new PerfilLoja
        {
            Id = perfilMat,
            Nome = "Material de Construção",
            Descricao = "Para lojas de materiais de construção e ferragens",
            Icone = "🧱",
            Ativo = true,
            CriadoEm = DateTime.UtcNow,
        });
        mb.Entity<CategoriaPerfilLoja>().HasData(
            new CategoriaPerfilLoja { Id = Guid.Parse("18000000-0000-0000-0000-000000000001"), PerfilLojaId = perfilMat, Nome = "Cimento e Argamassa", Ordem = 0 },
            new CategoriaPerfilLoja { Id = Guid.Parse("18000000-0000-0000-0000-000000000002"), PerfilLojaId = perfilMat, Nome = "Tijolos e Blocos", Ordem = 1 },
            new CategoriaPerfilLoja { Id = Guid.Parse("18000000-0000-0000-0000-000000000003"), PerfilLojaId = perfilMat, Nome = "Tintas", Ordem = 2 },
            new CategoriaPerfilLoja { Id = Guid.Parse("18000000-0000-0000-0000-000000000004"), PerfilLojaId = perfilMat, Nome = "Hidráulica", Ordem = 3 },
            new CategoriaPerfilLoja { Id = Guid.Parse("18000000-0000-0000-0000-000000000005"), PerfilLojaId = perfilMat, Nome = "Elétrica", Ordem = 4 },
            new CategoriaPerfilLoja { Id = Guid.Parse("18000000-0000-0000-0000-000000000006"), PerfilLojaId = perfilMat, Nome = "Ferramentas", Ordem = 5 },
            new CategoriaPerfilLoja { Id = Guid.Parse("18000000-0000-0000-0000-000000000007"), PerfilLojaId = perfilMat, Nome = "Madeiras", Ordem = 6 }
        );

        // ── Perfil: Oficina / Auto Peças ─────────────────────────────────────
        var perfilOficina = Guid.Parse("10000000-0000-0000-0000-000000000007");
        mb.Entity<PerfilLoja>().HasData(new PerfilLoja
        {
            Id = perfilOficina,
            Nome = "Oficina / Auto Peças",
            Descricao = "Para oficinas mecânicas e lojas de autopeças, pneus e acessórios",
            Icone = "🔧",
            Ativo = true,
            CriadoEm = DateTime.UtcNow,
        });
        mb.Entity<CategoriaPerfilLoja>().HasData(
            new CategoriaPerfilLoja { Id = Guid.Parse("19000000-0000-0000-0000-000000000001"), PerfilLojaId = perfilOficina, Nome = "Peças e Autopeças", Ordem = 0 },
            new CategoriaPerfilLoja { Id = Guid.Parse("19000000-0000-0000-0000-000000000002"), PerfilLojaId = perfilOficina, Nome = "Óleo e Lubrificantes", Ordem = 1 },
            new CategoriaPerfilLoja { Id = Guid.Parse("19000000-0000-0000-0000-000000000003"), PerfilLojaId = perfilOficina, Nome = "Pneus e Rodas", Ordem = 2 },
            new CategoriaPerfilLoja { Id = Guid.Parse("19000000-0000-0000-0000-000000000004"), PerfilLojaId = perfilOficina, Nome = "Baterias", Ordem = 3 },
            new CategoriaPerfilLoja { Id = Guid.Parse("19000000-0000-0000-0000-000000000005"), PerfilLojaId = perfilOficina, Nome = "Acessórios", Ordem = 4 },
            new CategoriaPerfilLoja { Id = Guid.Parse("19000000-0000-0000-0000-000000000006"), PerfilLojaId = perfilOficina, Nome = "Ferramentas", Ordem = 5 },
            new CategoriaPerfilLoja { Id = Guid.Parse("19000000-0000-0000-0000-000000000007"), PerfilLojaId = perfilOficina, Nome = "Outro", Ordem = 6 }
        );

        // ══════════════ PERFIS DE SERVIÇO ══════════════

        // ── Banho e Tosa (puro) ───────────────────────────────────────────
        var perfilBanho = Guid.Parse("20000000-0000-0000-0000-000000000001");
        mb.Entity<PerfilLoja>().HasData(new PerfilLoja
        {
            Id = perfilBanho,
            Nome = "Banho e Tosa",
            Descricao = "Para banho e tosa: agenda, serviços e caixa",
            Icone = "🐾",
            Ativo = true,
            TipoPlanoAplica = "servicos",
            CriadoEm = DateTime.UtcNow,
        });
        // ── Banho e Tosa + Loja ───────────────────────────────────────────
        var perfilBanhoLoja = Guid.Parse("20000000-0000-0000-0000-000000000002");
        mb.Entity<PerfilLoja>().HasData(new PerfilLoja
        {
            Id = perfilBanhoLoja,
            Nome = "Banho e Tosa + Loja",
            Descricao = "Banho e tosa com venda de produtos",
            Icone = "🐾",
            Ativo = true,
            TipoPlanoAplica = "loja_modulos",
            CriadoEm = DateTime.UtcNow,
        });

        // ── Barbearia (puro) ──────────────────────────────────────────────
        var perfilBarber = Guid.Parse("20000000-0000-0000-0000-000000000003");
        mb.Entity<PerfilLoja>().HasData(new PerfilLoja
        {
            Id = perfilBarber,
            Nome = "Barbearia",
            Descricao = "Para barbearias: agenda, serviços e caixa",
            Icone = "💈",
            Ativo = true,
            TipoPlanoAplica = "servicos",
            CriadoEm = DateTime.UtcNow,
        });
        // ── Barbearia + Loja ──────────────────────────────────────────────
        var perfilBarberLoja = Guid.Parse("20000000-0000-0000-0000-000000000004");
        mb.Entity<PerfilLoja>().HasData(new PerfilLoja
        {
            Id = perfilBarberLoja,
            Nome = "Barbearia + Loja",
            Descricao = "Barbearia com venda de produtos",
            Icone = "💈",
            Ativo = true,
            TipoPlanoAplica = "loja_modulos",
            CriadoEm = DateTime.UtcNow,
        });

        // ── Salão de Beleza (puro) ────────────────────────────────────────
        var perfilSalao = Guid.Parse("20000000-0000-0000-0000-000000000005");
        mb.Entity<PerfilLoja>().HasData(new PerfilLoja
        {
            Id = perfilSalao,
            Nome = "Salão de Beleza",
            Descricao = "Para salões: agenda, serviços e caixa",
            Icone = "💇",
            Ativo = true,
            TipoPlanoAplica = "servicos",
            CriadoEm = DateTime.UtcNow,
        });
        // ── Salão de Beleza + Loja ────────────────────────────────────────
        var perfilSalaoLoja = Guid.Parse("20000000-0000-0000-0000-000000000006");
        mb.Entity<PerfilLoja>().HasData(new PerfilLoja
        {
            Id = perfilSalaoLoja,
            Nome = "Salão de Beleza + Loja",
            Descricao = "Salão com venda de produtos",
            Icone = "💇",
            Ativo = true,
            TipoPlanoAplica = "loja_modulos",
            CriadoEm = DateTime.UtcNow,
        });

        // ── Financeiro Puro (sem loja) ─────────────────────────────────────
        var perfilFinanceiro = Guid.Parse("20000000-0000-0000-0000-000000000007");
        mb.Entity<PerfilLoja>().HasData(new PerfilLoja
        {
            Id = perfilFinanceiro,
            Nome = "Financeiro Puro",
            Descricao = "Controle financeiro pessoal ou do seu negócio — sem loja, sem estoque",
            Icone = "💰",
            Ativo = true,
            TipoPlanoAplica = "financeiro",
            CriadoEm = DateTime.UtcNow,
        });

        // ── Corretora (funil de vendas, seguradoras/operadoras, apólices) ──
        // TipoPlanoAplica próprio ("corretora"), não "loja" — assim o sistema não libera
        // Produtos/Caixa/Estoque pra loja que é só corretora. A promoção das 10 primeiras
        // continua valendo do mesmo jeito (ver AuthController.Signup, independe desse valor).
        var perfilCorretora = Guid.Parse("20000000-0000-0000-0000-000000000008");
        mb.Entity<PerfilLoja>().HasData(new PerfilLoja
        {
            Id = perfilCorretora,
            Nome = "Corretora",
            Descricao = "Funil de vendas, operadoras e comissões para corretores de seguro/planos",
            Icone = "📋",
            Ativo = true,
            TipoPlanoAplica = "corretora",
            CriadoEm = DateTime.UtcNow,
        });

        // ── Pilates / Turmas (aulas em grupo) ───────────────────────────────
        var perfilTurmas = Guid.Parse("20000000-0000-0000-0000-000000000009");
        mb.Entity<PerfilLoja>().HasData(new PerfilLoja
        {
            Id = perfilTurmas,
            Nome = "Pilates / Aulas em grupo",
            Descricao = "Matrícula fixa, agenda semanal, chamada e controle de faltas",
            Icone = "🧘",
            Ativo = true,
            TipoPlanoAplica = "turmas",
            CriadoEm = DateTime.UtcNow,
        });

        var perfilChacara = Guid.Parse("20000000-0000-0000-0000-00000000000a");
        mb.Entity<PerfilLoja>().HasData(new PerfilLoja
        {
            Id = perfilChacara,
            Nome = "Chácara / Temporada",
            Descricao = "Reservas com pagamento online, contrato automático e aviso de check-out",
            Icone = "🏡",
            Ativo = true,
            TipoPlanoAplica = "chacara",
            CriadoEm = DateTime.UtcNow,
        });

        // ══════════════ SERVIÇOS PRÉ-DEFINIDOS DOS PERFIS ══════════════
        mb.Entity<ServicoPerfilLoja>().HasData(
            // ── Banho e Tosa (puro) — 21A ──
            new ServicoPerfilLoja { Id = Guid.Parse("21a00000-0000-0000-0000-000000000001"), PerfilLojaId = perfilBanho, Nome = "Banho (porte pequeno)", Categoria = "Banho", Preco = 40m, DuracaoMin = 60, Ordem = 0 },
            new ServicoPerfilLoja { Id = Guid.Parse("21a00000-0000-0000-0000-000000000002"), PerfilLojaId = perfilBanho, Nome = "Banho (porte médio)", Categoria = "Banho", Preco = 55m, DuracaoMin = 75, Ordem = 1 },
            new ServicoPerfilLoja { Id = Guid.Parse("21a00000-0000-0000-0000-000000000003"), PerfilLojaId = perfilBanho, Nome = "Banho (porte grande)", Categoria = "Banho", Preco = 75m, DuracaoMin = 90, Ordem = 2 },
            new ServicoPerfilLoja { Id = Guid.Parse("21a00000-0000-0000-0000-000000000004"), PerfilLojaId = perfilBanho, Nome = "Tosa higiênica", Categoria = "Tosa", Preco = 35m, DuracaoMin = 45, Ordem = 3 },
            new ServicoPerfilLoja { Id = Guid.Parse("21a00000-0000-0000-0000-000000000005"), PerfilLojaId = perfilBanho, Nome = "Tosa completa", Categoria = "Tosa", Preco = 70m, DuracaoMin = 90, Ordem = 4 },

            // ── Banho e Tosa + Loja — 21B ──
            new ServicoPerfilLoja { Id = Guid.Parse("21b00000-0000-0000-0000-000000000001"), PerfilLojaId = perfilBanhoLoja, Nome = "Banho (porte pequeno)", Categoria = "Banho", Preco = 40m, DuracaoMin = 60, Ordem = 0 },
            new ServicoPerfilLoja { Id = Guid.Parse("21b00000-0000-0000-0000-000000000002"), PerfilLojaId = perfilBanhoLoja, Nome = "Banho (porte médio)", Categoria = "Banho", Preco = 55m, DuracaoMin = 75, Ordem = 1 },
            new ServicoPerfilLoja { Id = Guid.Parse("21b00000-0000-0000-0000-000000000003"), PerfilLojaId = perfilBanhoLoja, Nome = "Banho (porte grande)", Categoria = "Banho", Preco = 75m, DuracaoMin = 90, Ordem = 2 },
            new ServicoPerfilLoja { Id = Guid.Parse("21b00000-0000-0000-0000-000000000004"), PerfilLojaId = perfilBanhoLoja, Nome = "Tosa higiênica", Categoria = "Tosa", Preco = 35m, DuracaoMin = 45, Ordem = 3 },
            new ServicoPerfilLoja { Id = Guid.Parse("21b00000-0000-0000-0000-000000000005"), PerfilLojaId = perfilBanhoLoja, Nome = "Tosa completa", Categoria = "Tosa", Preco = 70m, DuracaoMin = 90, Ordem = 4 },

            // ── Barbearia (puro) — 21C ──
            new ServicoPerfilLoja { Id = Guid.Parse("21c00000-0000-0000-0000-000000000001"), PerfilLojaId = perfilBarber, Nome = "Corte de cabelo", Categoria = "Cabelo", Preco = 35m, DuracaoMin = 30, Ordem = 0 },
            new ServicoPerfilLoja { Id = Guid.Parse("21c00000-0000-0000-0000-000000000002"), PerfilLojaId = perfilBarber, Nome = "Barba", Categoria = "Barba", Preco = 25m, DuracaoMin = 30, Ordem = 1 },
            new ServicoPerfilLoja { Id = Guid.Parse("21c00000-0000-0000-0000-000000000003"), PerfilLojaId = perfilBarber, Nome = "Corte + Barba", Categoria = "Combo", Preco = 55m, DuracaoMin = 60, Ordem = 2 },
            new ServicoPerfilLoja { Id = Guid.Parse("21c00000-0000-0000-0000-000000000004"), PerfilLojaId = perfilBarber, Nome = "Pezinho / acabamento", Categoria = "Acabamento", Preco = 15m, DuracaoMin = 15, Ordem = 3 },
            new ServicoPerfilLoja { Id = Guid.Parse("21c00000-0000-0000-0000-000000000005"), PerfilLojaId = perfilBarber, Nome = "Sobrancelha masculina", Categoria = "Sobrancelha", Preco = 15m, DuracaoMin = 15, Ordem = 4 },

            // ── Barbearia + Loja — 21D ──
            new ServicoPerfilLoja { Id = Guid.Parse("21d00000-0000-0000-0000-000000000001"), PerfilLojaId = perfilBarberLoja, Nome = "Corte de cabelo", Categoria = "Cabelo", Preco = 35m, DuracaoMin = 30, Ordem = 0 },
            new ServicoPerfilLoja { Id = Guid.Parse("21d00000-0000-0000-0000-000000000002"), PerfilLojaId = perfilBarberLoja, Nome = "Barba", Categoria = "Barba", Preco = 25m, DuracaoMin = 30, Ordem = 1 },
            new ServicoPerfilLoja { Id = Guid.Parse("21d00000-0000-0000-0000-000000000003"), PerfilLojaId = perfilBarberLoja, Nome = "Corte + Barba", Categoria = "Combo", Preco = 55m, DuracaoMin = 60, Ordem = 2 },
            new ServicoPerfilLoja { Id = Guid.Parse("21d00000-0000-0000-0000-000000000004"), PerfilLojaId = perfilBarberLoja, Nome = "Pezinho / acabamento", Categoria = "Acabamento", Preco = 15m, DuracaoMin = 15, Ordem = 3 },
            new ServicoPerfilLoja { Id = Guid.Parse("21d00000-0000-0000-0000-000000000005"), PerfilLojaId = perfilBarberLoja, Nome = "Sobrancelha masculina", Categoria = "Sobrancelha", Preco = 15m, DuracaoMin = 15, Ordem = 4 },

            // ── Salão de Beleza (puro) — 21E ──
            new ServicoPerfilLoja { Id = Guid.Parse("21e00000-0000-0000-0000-000000000001"), PerfilLojaId = perfilSalao, Nome = "Corte feminino", Categoria = "Cabelo", Preco = 60m, DuracaoMin = 60, Ordem = 0 },
            new ServicoPerfilLoja { Id = Guid.Parse("21e00000-0000-0000-0000-000000000002"), PerfilLojaId = perfilSalao, Nome = "Escova", Categoria = "Cabelo", Preco = 45m, DuracaoMin = 45, Ordem = 1 },
            new ServicoPerfilLoja { Id = Guid.Parse("21e00000-0000-0000-0000-000000000003"), PerfilLojaId = perfilSalao, Nome = "Coloração / tintura", Categoria = "Química", Preco = 120m, DuracaoMin = 120, Ordem = 2 },
            new ServicoPerfilLoja { Id = Guid.Parse("21e00000-0000-0000-0000-000000000004"), PerfilLojaId = perfilSalao, Nome = "Manicure", Categoria = "Unhas", Preco = 35m, DuracaoMin = 45, Ordem = 3 },
            new ServicoPerfilLoja { Id = Guid.Parse("21e00000-0000-0000-0000-000000000005"), PerfilLojaId = perfilSalao, Nome = "Pedicure", Categoria = "Unhas", Preco = 40m, DuracaoMin = 45, Ordem = 4 },

            // ── Salão de Beleza + Loja — 21F ──
            new ServicoPerfilLoja { Id = Guid.Parse("21f00000-0000-0000-0000-000000000001"), PerfilLojaId = perfilSalaoLoja, Nome = "Corte feminino", Categoria = "Cabelo", Preco = 60m, DuracaoMin = 60, Ordem = 0 },
            new ServicoPerfilLoja { Id = Guid.Parse("21f00000-0000-0000-0000-000000000002"), PerfilLojaId = perfilSalaoLoja, Nome = "Escova", Categoria = "Cabelo", Preco = 45m, DuracaoMin = 45, Ordem = 1 },
            new ServicoPerfilLoja { Id = Guid.Parse("21f00000-0000-0000-0000-000000000003"), PerfilLojaId = perfilSalaoLoja, Nome = "Coloração / tintura", Categoria = "Química", Preco = 120m, DuracaoMin = 120, Ordem = 2 },
            new ServicoPerfilLoja { Id = Guid.Parse("21f00000-0000-0000-0000-000000000004"), PerfilLojaId = perfilSalaoLoja, Nome = "Manicure", Categoria = "Unhas", Preco = 35m, DuracaoMin = 45, Ordem = 3 },
            new ServicoPerfilLoja { Id = Guid.Parse("21f00000-0000-0000-0000-000000000005"), PerfilLojaId = perfilSalaoLoja, Nome = "Pedicure", Categoria = "Unhas", Preco = 40m, DuracaoMin = 45, Ordem = 4 }
        );

        mb.Entity<CategoriaAcessorio>().HasData(
            new CategoriaAcessorio { Id = Guid.Parse("22222222-2222-2222-2222-222222222201"), Nome = "Leitor de código de barras", Chave = "leitor_codigo_barras", Ordem = 0 },
            new CategoriaAcessorio { Id = Guid.Parse("22222222-2222-2222-2222-222222222202"), Nome = "Impressora fiscal", Chave = "impressora_fiscal", Ordem = 1 },
            new CategoriaAcessorio { Id = Guid.Parse("22222222-2222-2222-2222-222222222203"), Nome = "Impressora de etiquetas", Chave = "impressora_etiquetas", Ordem = 2 },
            new CategoriaAcessorio { Id = Guid.Parse("22222222-2222-2222-2222-222222222204"), Nome = "Outro", Chave = "outro", Ordem = 3 }
        );

        mb.Entity<ModuloPreco>().HasData(
            new ModuloPreco { Id = Guid.Parse("11111111-1111-1111-1111-111111111101"), Chave = "servicos", Nome = "Serviços e Agenda", Valor = 0, DisponivelParaAtivar = true },
            new ModuloPreco { Id = Guid.Parse("11111111-1111-1111-1111-111111111102"), Chave = "financeiro", Nome = "Financeiro (Contas a Pagar/Receber)", Valor = 29.90m, DisponivelParaAtivar = true },
            new ModuloPreco { Id = Guid.Parse("11111111-1111-1111-1111-111111111103"), Chave = "turmas", Nome = "Turmas (aulas em grupo)", Valor = 39.90m, DisponivelParaAtivar = true },
            new ModuloPreco { Id = Guid.Parse("11111111-1111-1111-1111-111111111104"), Chave = "etiquetas", Nome = "Impressão de etiquetas", Valor = 29.90m, DisponivelParaAtivar = true },
            new ModuloPreco { Id = Guid.Parse("11111111-1111-1111-1111-111111111105"), Chave = "nf", Nome = "Importação de NF", Valor = 29.90m, DisponivelParaAtivar = true },
            new ModuloPreco { Id = Guid.Parse("11111111-1111-1111-1111-111111111106"), Chave = "chacara_reservas", Nome = "Reservas (Chácara/Temporada)", Valor = 39.90m, DisponivelParaAtivar = true },
            new ModuloPreco { Id = Guid.Parse("11111111-1111-1111-1111-111111111107"), Chave = "funcionarios", Nome = "Funcionários (comissão e pagamento)", Valor = 39.90m, DisponivelParaAtivar = true },
            new ModuloPreco { Id = Guid.Parse("11111111-1111-1111-1111-111111111108"), Chave = "cupom_nao_fiscal", Nome = "Cupom não fiscal (impressora térmica)", Valor = 29.90m, DisponivelParaAtivar = true },
            new ModuloPreco { Id = Guid.Parse("11111111-1111-1111-1111-111111111109"), Chave = "ordem_servico", Nome = "Ordem de Serviço (oficina/auto peças)", Valor = 49.90m, DisponivelParaAtivar = true },
            new ModuloPreco { Id = Guid.Parse("11111111-1111-1111-1111-111111111110"), Chave = "nfce", Nome = "Emissão de Nota Fiscal (NFC-e)", Valor = 59.90m, DisponivelParaAtivar = false }
        );
    }

    private static string ToSnakeCase(string name)
    {
        return string.Concat(name.Select((c, i) =>
            i > 0 && char.IsUpper(c) ? "_" + char.ToLower(c) : char.ToLower(c).ToString()));
    }
}
