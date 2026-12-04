using LojaApi.Shared.Application;

namespace LojaApi.Application.Vendas;

// Cancela só um item da venda: a venda continua, o item fica riscado com o selo "Cancelado" (dia e quem cancelou), sai do total e do caixa,
// e o estoque volta. Vale em qualquer mês (dá para desfazer). As regras ficam no VendaGestaoService.
public class CancelarItemVendaCommandHandler(IVendasRepository repositorio, VendaGestaoService gestao) : ICommandHandler<CancelarItemVendaCommand>
{
    public async Task<Resultado<object>> HandleAsync(CancelarItemVendaCommand command)
    {
        var (lojaId, vendaId, itemId, usuarioId, usuarioNome) = command;
        if (!lojaId.HasValue) return Resultado.Invalido("Loja não encontrada.");

        var venda = await repositorio.ObterVendaParaGestaoAsync(vendaId);
        if (venda is null || venda.LojaId != lojaId || venda.Excluida) return Resultado.NaoEncontrado();
        var item = venda.Itens.FirstOrDefault(i => i.Id == itemId);
        if (item is null) return Resultado.NaoEncontrado("Item não encontrado nesta venda.");

        var erro = await gestao.CancelarItemAsync(venda, item, lojaId, new QuemFez(usuarioId, usuarioNome));
        if (erro != null) return Resultado.Invalido(erro);

        await repositorio.SalvarAsync();
        return Resultado.Ok(new { mensagem = "Item cancelado. O valor saiu da venda e do caixa, e o estoque voltou." });
    }
}
