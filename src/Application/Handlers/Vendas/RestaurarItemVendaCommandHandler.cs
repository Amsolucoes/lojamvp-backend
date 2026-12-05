using LojaApi.Shared.Application;

namespace LojaApi.Application.Vendas;

// Desfaz o cancelamento de um item: o valor volta para a venda e para o caixa (nas mesmas formas de pagamento de onde saiu) e o estoque é baixado de novo.
public class RestaurarItemVendaCommandHandler(IVendasRepository repositorio, VendaGestaoService gestao) : ICommandHandler<RestaurarItemVendaCommand>
{
    public async Task<Resultado<object>> HandleAsync(RestaurarItemVendaCommand command)
    {
        var (lojaId, vendaId, itemId, usuarioId, usuarioNome) = command;
        if (!lojaId.HasValue) return Resultado.Invalido("Loja não encontrada.");

        var venda = await repositorio.ObterVendaParaGestaoAsync(vendaId);
        if (venda is null || venda.LojaId != lojaId) return Resultado.NaoEncontrado();
        var item = venda.Itens.FirstOrDefault(i => i.Id == itemId);
        if (item is null) return Resultado.NaoEncontrado("Item não encontrado nesta venda.");

        var erro = await gestao.DesfazerCancelamentoAsync(venda, item, lojaId, new QuemFez(usuarioId, usuarioNome));
        if (erro != null) return Resultado.Invalido(erro);

        await repositorio.SalvarAsync();
        return Resultado.Ok(new { mensagem = "Item restaurado. O valor voltou para a venda e para o caixa, e o estoque foi baixado de novo." });
    }
}
