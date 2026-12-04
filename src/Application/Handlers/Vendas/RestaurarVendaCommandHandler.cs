using LojaApi.Shared.Application;

namespace LojaApi.Application.Vendas;

// Restaura uma venda excluída: refaz a baixa de estoque, o lançamento no caixa (a venda volta com as mesmas formas de pagamento), a carteira, o crédito e a comissão.
// Só dá se o produto de cada item ainda existir (ou tiver sido recriado) e houver estoque.
public class RestaurarVendaCommandHandler(IVendasRepository repositorio, VendaGestaoService gestao) : ICommandHandler<RestaurarVendaCommand>
{
    public async Task<Resultado<object>> HandleAsync(RestaurarVendaCommand command)
    {
        var (lojaId, id, usuarioId, usuarioNome) = command;
        if (!lojaId.HasValue) return Resultado.Invalido("Loja não encontrada.");

        var venda = await repositorio.ObterVendaParaGestaoAsync(id);
        if (venda is null || venda.LojaId != lojaId) return Resultado.NaoEncontrado();

        var erro = await gestao.RestaurarAsync(venda, lojaId, new QuemFez(usuarioId, usuarioNome));
        if (erro != null) return Resultado.Invalido(erro);

        await repositorio.SalvarAsync();
        return Resultado.Ok(new { mensagem = "Venda restaurada. O estoque e o caixa foram refeitos como estavam." });
    }
}
