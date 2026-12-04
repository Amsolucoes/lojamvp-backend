using LojaApi.Domain.Vendas;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Vendas;

// Vendas que têm um produto (itens ainda não cancelados), paginadas: é o que impede excluir o produto e o que a pessoa resolve na tela.
public class ListarVendasDoProdutoQueryHandler(IVendasRepository repositorio) : IQueryHandler<ListarVendasDoProdutoQuery>
{
    private const int TamanhoMaximo = 100;

    public async Task<Resultado<object>> HandleAsync(ListarVendasDoProdutoQuery query)
    {
        var (lojaId, produtoId, pagina, tamanho) = query;
        if (!lojaId.HasValue) return Resultado.Invalido("Loja não encontrada.");
        if (await repositorio.ObterProdutoAsync(produtoId, lojaId) is null) return Resultado.NaoEncontrado();

        pagina = Math.Max(1, pagina);
        tamanho = Math.Clamp(tamanho, 1, TamanhoMaximo);
        var (itens, total) = await repositorio.ListarItensDoProdutoNasVendasAsync(lojaId.Value, produtoId, pagina, tamanho);

        var linhas = itens.Select(i =>
        {
            var ativos = i.Venda.Itens.Count(x => !x.Cancelado);
            var motivo = CancelamentoDeItemRegras.MotivoQueNaoCancela(ehProduto: true, jaCancelado: false, ativos);
            return new VendaDoProdutoDto(
                i.VendaId, i.Venda.CriadaEm, i.Venda.Cliente?.Nome, i.Venda.FormaPagamento, i.Venda.TotalFinal,
                i.Id, i.NomeProduto, i.Quantidade, i.PrecoUnitario, i.Subtotal,
                ativos, motivo is null, motivo);
        }).ToList();

        return Resultado.Ok(new PaginaDeVendasDoProduto(linhas, total, pagina, tamanho));
    }
}
