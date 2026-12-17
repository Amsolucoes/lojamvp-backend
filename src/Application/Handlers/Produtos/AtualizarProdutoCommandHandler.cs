using LojaApi.Domain.Produtos;
using LojaApi.Models;
using LojaApi.Shared.Application;
using static LojaApi.Application.Produtos.ProdutosApoio;

namespace LojaApi.Application.Produtos;

// Atualiza o cadastro de um produto (o estoque só muda pela tela de Estoque).
// Kit: a lista de itens enviada substitui a anterior. Um item de kit ativo não pode ser inativado, e quem tem variações ou vendas não vira kit.
public class AtualizarProdutoCommandHandler(IProdutosRepository repositorio, IArmazenamentoDeFotos fotos) : ICommandHandler<AtualizarProdutoCommand>
{
    public async Task<Resultado<object>> HandleAsync(AtualizarProdutoCommand command)
    {
        var (lojaId, id, req) = command;
        var produto = await repositorio.ObterProdutoCompletoAsync(id);
        if (produto is null || (lojaId.HasValue && produto.LojaId != lojaId)) return Resultado.NaoEncontrado();

        if (!string.IsNullOrWhiteSpace(req.CodigoBarras) && req.CodigoBarras != produto.CodigoBarras
            && await repositorio.CodigoDeBarrasDeProdutoEmUsoAsync(req.CodigoBarras, lojaId, id))
            return Resultado.Conflito($"O código de barras '{req.CodigoBarras}' já está cadastrado em outro produto da sua loja.");

        // Só confere marca e fornecedor quando eles mudam: um produto antigo, com vínculo herdado, continua editável
        var erroReferencia = await ValidarMarcaEFornecedorAsync(repositorio, lojaId,
            req.MarcaId != produto.MarcaId ? req.MarcaId : null,
            req.FornecedorId != produto.FornecedorId ? req.FornecedorId : null);
        if (erroReferencia != null) return Resultado.Invalido(erroReferencia);

        var eraKit = KitsRegras.EhKit(produto.TipoVenda);
        var ehKit = KitsRegras.EhKit(req.TipoVenda);
        var composicao = (req.Componentes ?? []).Select(c => new ComponenteDoKit(c.ProdutoId, c.Quantidade)).ToList();
        Dictionary<Guid, Produto> itensDoKit = [];

        if (ehKit)
        {
            if (!eraKit)
            {
                if (produto.Variacoes.Any(v => v.Ativo)) return Resultado.Invalido("Produto com variações (tamanho/cor) não pode virar kit.");
                if (await repositorio.ProdutoTemVendasAsync(id)) return Resultado.Invalido("Produto que já foi vendido não pode virar kit: crie um kit novo.");
                var kitsDele = await repositorio.NomesDosKitsDoComponenteAsync(id, soAtivos: false);
                if (kitsDele.Count > 0)
                    return Resultado.Invalido($"{KitsRegras.MensagemItemDeKit(produto.Nome, kitsDele, soAtivos: false)} Tire-o do kit antes de transformá-lo em kit.");
            }

            string? erroKit;
            (erroKit, itensDoKit) = await ValidarComponentesDoKitAsync(repositorio, lojaId, id, composicao);
            if (erroKit != null) return Resultado.Invalido(erroKit);
        }
        else if (produto.Ativo && !req.Ativo)
        {
            var kitsAtivos = await repositorio.NomesDosKitsDoComponenteAsync(id, soAtivos: true);
            if (kitsAtivos.Count > 0)
                return Resultado.Invalido($"Não é possível inativar: {KitsRegras.MensagemItemDeKit(produto.Nome, kitsAtivos, soAtivos: true)} Inative o kit antes.");
        }

        if (eraKit || ehKit)
        {
            repositorio.Remover(produto.Componentes.ToList());
            produto.Componentes.Clear();
            for (var i = 0; i < composicao.Count && ehKit; i++)
                repositorio.Adicionar(new KitItem { KitId = id, ComponenteId = composicao[i].ProdutoId, Quantidade = composicao[i].Quantidade, Ordem = i });
            produto.Estoque = 0m;                                       // o kit não tem estoque próprio
        }

        produto.Nome = req.Nome; produto.Descricao = req.Descricao;
        produto.Categoria = req.Categoria;
        produto.PrecoCusto = ehKit ? KitsRegras.CustoDoKit(composicao, cid => itensDoKit[cid].PrecoCusto) : req.PrecoCusto;
        produto.PrecoVenda = req.PrecoVenda; produto.EstoqueMinimo = req.EstoqueMinimo;
        produto.CodigoBarras = req.CodigoBarras; produto.Ativo = req.Ativo;
        produto.TipoVenda = ehKit ? KitsRegras.TipoVenda : req.TipoVenda;
        produto.UnidadeMedida = req.UnidadeMedida;
        produto.MarcaId = req.MarcaId;
        produto.FornecedorId = req.FornecedorId;
        produto.AtualizadoEm = DateTime.UtcNow;

        if (!ehKit) await RecalcularCustoDosKitsAsync(repositorio, [id]);   // se este produto é item de kits, o custo deles acompanha

        await repositorio.SalvarAsync();

        var atualizado = await repositorio.ObterProdutoCompletoAsync(produto.Id);
        return Resultado.Ok(ParaDto(atualizado!, fotos));
    }
}
