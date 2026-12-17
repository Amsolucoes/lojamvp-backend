using LojaApi.Domain.Produtos;
using LojaApi.Models;

namespace LojaApi.Application.Produtos;

// O que vários handlers de Produtos compartilham.
public static class ProdutosApoio
{
    // Mesmo desenho do que a API sempre devolveu: o estoque mostrado soma as variações ativas
    // O kit não tem estoque próprio: mostra quantos kits dá para montar com o estoque atual dos itens
    public static ProdutoDto ParaDto(Produto p, IArmazenamentoDeFotos fotos)
    {
        var ehKit = KitsRegras.EhKit(p.TipoVenda);
        var itens = ehKit ? p.Componentes.OrderBy(k => k.Ordem).ToList() : [];
        var composicao = itens.Select(k => new ComponenteDoKit(k.ComponenteId, k.Quantidade)).ToList();
        var porProduto = itens.GroupBy(k => k.ComponenteId).ToDictionary(g => g.Key, g => g.First().Componente);
        var estoque = ehKit
            ? KitsRegras.EstoqueDoKit(composicao, id => porProduto[id].Estoque)
            : ProdutosRegras.EstoqueExibido(p.Estoque, p.Variacoes.Where(v => v.Ativo).Select(v => v.Estoque));

        return new ProdutoDto(
        p.Id, p.Nome, p.Descricao, p.Categoria,
        p.PrecoCusto, p.PrecoVenda,
        estoque,
        p.EstoqueMinimo,
        p.CodigoBarras, p.Ativo,
        p.CriadoEm, p.AtualizadoEm,
        p.TipoVenda, p.UnidadeMedida,
        p.Variacoes.Where(v => v.Ativo).Select(ParaDto).ToList(),
        p.MarcaId,
        p.Marca?.Nome,
        p.FornecedorId,
        p.Fornecedor?.Nome,
        ehKit ? itens.Select(k => new ComponenteKitDto(k.ComponenteId, k.Componente.Nome, k.Quantidade, k.Componente.PrecoVenda, k.Componente.Estoque)).ToList() : null,
        ehKit ? KitsRegras.SomaDosPrecos(composicao, id => porProduto[id].PrecoVenda) : null,
        fotos.UrlPublica(p.FotoChave),
        fotos.UrlPublica(p.FotoMiniaturaChave)
        );
    }

    public static ProdutoVariacaoDto ParaDto(ProdutoVariacao v) => new(
        v.Id, v.Tamanho, v.Cor, v.OutroCampo, v.CodigoBarras, v.Estoque, v.EstoqueMinimo, v.Ativo);

    public static FornecedorDto ParaDto(Fornecedor f, int qtdProdutos) => new(
        f.Id, f.Nome, f.CnpjCpf, f.Telefone, f.Email,
        f.Endereco, f.Observacoes, f.Ativo, f.CriadoEm, qtdProdutos,
        f.Cep, f.Rua, f.Numero, f.Bairro, f.Cidade, f.Uf);

    // O custo do kit é a soma do custo dos itens: quando o custo de um item muda, os kits que o usam são recalculados (na mesma gravação)
    public static async Task RecalcularCustoDosKitsAsync(IProdutosRepository repositorio, IEnumerable<Guid> produtoIds)
    {
        foreach (var kit in await repositorio.ListarKitsComOsItensAsync(produtoIds))
        {
            var composicao = kit.Componentes.Select(k => new ComponenteDoKit(k.ComponenteId, k.Quantidade)).ToList();
            var custos = kit.Componentes.GroupBy(k => k.ComponenteId).ToDictionary(g => g.Key, g => g.First().Componente.PrecoCusto);
            kit.PrecoCusto = KitsRegras.CustoDoKit(composicao, id => custos[id]);
            kit.AtualizadoEm = DateTime.UtcNow;
        }
    }

    // Confere os itens do kit (mínimo, quantidades, não ser o próprio kit/outro kit/produto com variação/inativo, ser da loja); devolve os produtos achados
    public static async Task<(string? Erro, Dictionary<Guid, Produto> Produtos)> ValidarComponentesDoKitAsync(
        IProdutosRepository repositorio, Guid? lojaId, Guid? kitId, IReadOnlyList<ComponenteDoKit> itens)
    {
        var achados = new Dictionary<Guid, Produto>();
        var erro = KitsRegras.ValidarComposicao(kitId, itens);
        if (erro != null) return (erro, achados);

        var ids = itens.Select(i => i.ProdutoId).Distinct().ToList();
        var produtos = await repositorio.ListarProdutosComVariacoesPorIdsAsync(ids, lojaId);
        foreach (var id in ids)
        {
            var produto = produtos.FirstOrDefault(p => p.Id == id);
            if (produto is null) return ("Produto do kit não encontrado.", achados);
            erro = KitsRegras.ValidarComponente(produto.Nome, produto.TipoVenda, produto.Variacoes.Any(v => v.Ativo), produto.Ativo);
            if (erro != null) return (erro, achados);
            achados[id] = produto;
        }
        return (null, achados);
    }

    // A marca e o fornecedor do produto, quando informados, têm que ser da loja do usuário
    public static async Task<string?> ValidarMarcaEFornecedorAsync(IProdutosRepository repositorio, Guid? lojaId, Guid? marcaId, Guid? fornecedorId)
    {
        if (!lojaId.HasValue) return null;

        if (marcaId.HasValue && await repositorio.ObterMarcaAsync(marcaId.Value, lojaId) is null)
            return "Marca não encontrada.";
        if (fornecedorId.HasValue && await repositorio.ObterFornecedorAsync(fornecedorId.Value, lojaId) is null)
            return "Fornecedor não encontrado.";

        return null;
    }
}
