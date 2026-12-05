using LojaApi.Domain.Vendas;
using LojaApi.Models;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Vendas;

// "Vendas excluídas" do Fluxo de Caixa: as vendas excluídas e as que têm item cancelado, com filtro de período (data da venda) e pesquisa
// (produto, código de barras, descrição). Diz o que dá para restaurar e, quando não dá, o motivo (ex.: o produto não existe mais).
public class ListarVendasExcluidasQueryHandler(IVendasRepository repositorio) : IQueryHandler<ListarVendasExcluidasQuery>
{
    private const int TamanhoMaximo = 100;

    public async Task<Resultado<object>> HandleAsync(ListarVendasExcluidasQuery query)
    {
        var (lojaId, de, ate, busca, pagina, tamanho) = query;
        if (!lojaId.HasValue) return Resultado.Invalido("Loja não encontrada.");

        pagina = Math.Max(1, pagina);
        tamanho = Math.Clamp(tamanho, 1, TamanhoMaximo);
        var (vendas, total) = await repositorio.ListarVendasExcluidasAsync(lojaId.Value, de, ate, busca, pagina, tamanho);

        // Produto recriado depois de excluído também vale (o restaurar religa pelo código ou pelo nome)
        var precisaProcurar = vendas.Any(v => v.Itens.Any(i => !i.ProdutoId.HasValue && !i.ServicoId.HasValue));
        var candidatos = precisaProcurar ? await repositorio.ListarProdutosParaReligarAsync(lojaId.Value) : [];

        var linhas = vendas.Select(v => ParaDto(v, candidatos)).ToList();
        return Resultado.Ok(new PaginaDeVendasExcluidas(linhas, total, pagina, tamanho));
    }

    private static VendaExcluidaDto ParaDto(Venda v, List<ProdutoParaReligar> candidatos)
    {
        var itens = v.Itens.OrderBy(i => i.Cancelado).ThenBy(i => i.NomeProduto).Select(i =>
        {
            var existe = i.ServicoId.HasValue || i.ProdutoId.HasValue || Religavel(candidatos, i);
            var motivo = CancelamentoDeItemRegras.MotivoQueNaoRestaura(existe, v.MotivoSemRestauracao, NomeBase(i.NomeProduto));
            return new ItemExcluidoDto(
                i.Id, i.ProdutoId, i.NomeProduto, i.CodigoBarras, i.Quantidade, i.PrecoUnitario, i.Subtotal, i.ServicoId.HasValue,
                i.Cancelado, i.CanceladoEm, i.CanceladoPorNome, existe, i.Cancelado && !v.Excluida && existe, i.Cancelado && !v.Excluida ? motivo : null);
        }).ToList();

        // A venda inteira só volta se todos os itens que valem ainda tiverem produto
        var ativos = v.Itens.Where(i => !i.Cancelado).ToList();
        var faltando = ativos.FirstOrDefault(i => !(i.ServicoId.HasValue || i.ProdutoId.HasValue || Religavel(candidatos, i)));
        var motivoVenda = v.Excluida
            ? CancelamentoDeItemRegras.MotivoQueNaoRestaura(faltando is null, v.MotivoSemRestauracao, faltando is null ? null : NomeBase(faltando.NomeProduto))
            : null;

        return new VendaExcluidaDto(
            v.Id, v.Excluida ? "excluida" : "item_cancelado", v.CriadaEm, v.NomeClienteSnapshot,
            v.Total, v.Desconto, v.TotalFinal, v.FormaPagamento, v.FormasPagamento,
            v.ExcluidaEm, v.ExcluidaPorNome, v.Excluida && motivoVenda is null, motivoVenda, itens);
    }

    private static bool Religavel(List<ProdutoParaReligar> candidatos, ItemVenda item) =>
        candidatos.Any(c => CancelamentoDeItemRegras.ProdutoCorrespondeAoItem(c.Nome, c.CodigoBarras, item.NomeProduto, item.CodigoBarras));

    private static string NomeBase(string nomeDoItem) => CancelamentoDeItemRegras.NomeBase(nomeDoItem);
}
