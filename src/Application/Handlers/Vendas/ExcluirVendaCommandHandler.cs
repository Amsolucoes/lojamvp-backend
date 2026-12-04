using LojaApi.Shared.Application;

namespace LojaApi.Application.Vendas;

// Exclui uma venda (só do mês atual): ela some das telas e dos relatórios, mas fica guardada (exclusão lógica) para poder ser restaurada em
// "Vendas excluídas". Estorna estoque, agendamento, uso do plano, crédito, carteira e comissão pendente. As regras ficam no VendaGestaoService.
public class ExcluirVendaCommandHandler(IVendasRepository repositorio, VendaGestaoService gestao) : ICommandHandler<ExcluirVendaCommand>
{
    public async Task<Resultado<object>> HandleAsync(ExcluirVendaCommand command)
    {
        var (lojaId, id, usuarioId, usuarioNome) = command;
        var venda = await repositorio.ObterVendaParaGestaoAsync(id);

        if (venda is null || venda.Excluida || (lojaId.HasValue && venda.LojaId != lojaId)) return Resultado.NaoEncontrado();

        var erro = await gestao.ExcluirAsync(venda, lojaId, new QuemFez(usuarioId, usuarioNome), respeitarMesAtual: true);
        if (erro != null) return Resultado.Invalido(erro);

        await repositorio.SalvarAsync();
        return Resultado.Ok(new { mensagem = "Venda excluída. Estoque, agendamento e crédito foram estornados." });
    }
}
