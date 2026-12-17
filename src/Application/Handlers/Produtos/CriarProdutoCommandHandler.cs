using LojaApi.Domain.Produtos;
using LojaApi.Models;
using LojaApi.Shared.Application;
using static LojaApi.Application.Produtos.ProdutosApoio;

namespace LojaApi.Application.Produtos;

// Cadastra um produto; se já nasce com estoque, registra o movimento de "Estoque inicial".
// Kit: leva a lista de itens (produto + quantidade); não tem estoque próprio e o custo vem da soma dos itens.
public class CriarProdutoCommandHandler(IProdutosRepository repositorio, IArmazenamentoDeFotos fotos) : ICommandHandler<CriarProdutoCommand>
{
    public async Task<Resultado<object>> HandleAsync(CriarProdutoCommand command)
    {
        var (lojaId, req) = command;

        if (!string.IsNullOrWhiteSpace(req.CodigoBarras) && await repositorio.CodigoDeBarrasDeProdutoEmUsoAsync(req.CodigoBarras, lojaId, null))
            return Resultado.Conflito($"O código de barras '{req.CodigoBarras}' já está cadastrado em outro produto da sua loja.");

        var erroReferencia = await ValidarMarcaEFornecedorAsync(repositorio, lojaId, req.MarcaId, req.FornecedorId);
        if (erroReferencia != null) return Resultado.Invalido(erroReferencia);

        var ehKit = KitsRegras.EhKit(req.TipoVenda);
        var composicao = (req.Componentes ?? []).Select(c => new ComponenteDoKit(c.ProdutoId, c.Quantidade)).ToList();
        Dictionary<Guid, Produto> itensDoKit = [];
        if (ehKit)
        {
            string? erroKit;
            (erroKit, itensDoKit) = await ValidarComponentesDoKitAsync(repositorio, lojaId, null, composicao);
            if (erroKit != null) return Resultado.Invalido(erroKit);
        }

        var produto = new Produto
        {
            Nome = req.Nome,
            Descricao = req.Descricao,
            Categoria = req.Categoria,
            PrecoCusto = ehKit ? KitsRegras.CustoDoKit(composicao, id => itensDoKit[id].PrecoCusto) : req.PrecoCusto,
            PrecoVenda = req.PrecoVenda,
            Estoque = ehKit ? 0m : req.Estoque,
            EstoqueMinimo = req.EstoqueMinimo,
            CodigoBarras = req.CodigoBarras,
            Ativo = req.Ativo,
            TipoVenda = ehKit ? KitsRegras.TipoVenda : req.TipoVenda,
            UnidadeMedida = req.UnidadeMedida,
            MarcaId = req.MarcaId,
            FornecedorId = req.FornecedorId,
            LojaId = lojaId,
        };
        repositorio.Adicionar(produto);

        for (var i = 0; i < composicao.Count && ehKit; i++)
            repositorio.Adicionar(new KitItem { KitId = produto.Id, ComponenteId = composicao[i].ProdutoId, Quantidade = composicao[i].Quantidade, Ordem = i });

        if (!ehKit && req.Estoque > 0)
            repositorio.Adicionar(new MovimentoEstoque
            {
                ProdutoId = produto.Id,
                Tipo = "entrada",
                Quantidade = req.Estoque,
                Observacao = "Estoque inicial",
                LojaId = lojaId,
            });

        await repositorio.SalvarAsync();

        var criado = await repositorio.ObterProdutoCompletoAsync(produto.Id);
        return Resultado.Ok(ParaDto(criado!, fotos));
    }
}
