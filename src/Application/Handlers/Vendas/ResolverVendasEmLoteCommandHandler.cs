using LojaApi.Shared.Application;

namespace LojaApi.Application.Vendas;

// Resolve várias vendas de uma vez (para poder excluir um produto): "excluir" cada venda inteira ou "cancelar-item" (o item do produto em cada venda).
// Cada venda é tratada e salva sozinha: se uma não puder (ex.: nota fiscal autorizada), as outras seguem e o motivo vem na lista de resultados.
public class ResolverVendasEmLoteCommandHandler(IVendasRepository repositorio, VendaGestaoService gestao) : ICommandHandler<ResolverVendasEmLoteCommand>
{
    private const int MaximoPorVez = 200;

    public async Task<Resultado<object>> HandleAsync(ResolverVendasEmLoteCommand command)
    {
        var (lojaId, acao, produtoId, vendaIds, usuarioId, usuarioNome) = command;
        if (!lojaId.HasValue) return Resultado.Invalido("Loja não encontrada.");
        if (acao != "excluir" && acao != "cancelar-item") return Resultado.Invalido("Ação inválida.");
        if (acao == "cancelar-item" && !produtoId.HasValue) return Resultado.Invalido("Informe o produto.");
        if (vendaIds is null || vendaIds.Count == 0) return Resultado.Invalido("Selecione ao menos uma venda.");
        if (vendaIds.Distinct().Count() > MaximoPorVez) return Resultado.Invalido($"Selecione no máximo {MaximoPorVez} vendas por vez.");

        var quem = new QuemFez(usuarioId, usuarioNome);
        var vendas = (await repositorio.ObterVendasParaGestaoAsync(lojaId.Value, vendaIds)).ToDictionary(v => v.Id);
        var resultados = new List<ResultadoDaVendaEmLote>();

        foreach (var id in vendaIds.Distinct())
        {
            if (!vendas.TryGetValue(id, out var venda) || venda.Excluida)
            {
                resultados.Add(new(id, false, "Venda não encontrada."));
                continue;
            }

            var erro = acao == "excluir"
                ? await gestao.ExcluirAsync(venda, lojaId, quem, respeitarMesAtual: false)
                : await CancelarItensDoProdutoAsync(venda, produtoId!.Value, lojaId, quem);

            if (erro != null) { resultados.Add(new(id, false, erro)); continue; }

            await repositorio.SalvarAsync();
            resultados.Add(new(id, true, acao == "excluir" ? "Venda excluída." : "Item cancelado."));
        }

        var feitas = resultados.Count(r => r.Sucesso);
        return Resultado.Ok(new { feitas, falhas = resultados.Count - feitas, resultados });
    }

    // Cancela, na venda, todo item (ainda ativo) que é o produto ou um kit que baixou o produto
    private async Task<string?> CancelarItensDoProdutoAsync(LojaApi.Models.Venda venda, Guid produtoId, Guid? lojaId, QuemFez quem)
    {
        var baixasDeKit = await repositorio.ListarBaixasDeKitDaVendaAsync(venda.Id);
        var itens = venda.Itens.Where(i => !i.Cancelado && (i.ProdutoId == produtoId || baixasDeKit.Any(b => b.ItemVendaId == i.Id && b.ProdutoId == produtoId))).ToList();
        if (itens.Count == 0) return "Esta venda não tem mais esse produto.";

        // Confere antes de mexer: a venda não pode ficar sem nenhum item (nesse caso é para excluir a venda). Senão o 1º item seria alterado e o 2º recusado.
        if (itens.Count >= venda.Itens.Count(i => !i.Cancelado))
            return "Este é o único item da venda. Exclua a venda inteira.";

        foreach (var item in itens)
        {
            var erro = await gestao.CancelarItemAsync(venda, item, lojaId, quem);
            if (erro != null) return erro;
        }
        return null;
    }
}
