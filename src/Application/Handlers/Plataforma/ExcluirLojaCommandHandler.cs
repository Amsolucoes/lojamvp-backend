using LojaApi.Application.Produtos;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Plataforma;

// Apaga a loja e todos os dados dela (e os usuários que só pertenciam a ela), numa transação: se algo ficar preso, nada é apagado.
public class ExcluirLojaCommandHandler(IAdminRepository repositorio, IFotosDeProdutos fotos) : ICommandHandler<ExcluirLojaCommand>
{
    public async Task<Resultado<object>> HandleAsync(ExcluirLojaCommand command)
    {
        if (!await repositorio.LojaExisteAsync(command.Id)) return Resultado.NaoEncontrado();

        var fotosDaLoja = await fotos.LerAsync(command.Id, null);   // antes de apagar: depois as chaves somem junto com os produtos
        var (ok, erro) = await repositorio.ExcluirLojaComTodosOsDadosAsync(command.Id);
        if (ok) await fotos.ApagarArquivosAsync(command.Id, fotosDaLoja, limparColunas: false);
        return ok
            ? Resultado.Ok(new MensagemDto("Loja e todos os dados foram removidos."))
            : Resultado.Falha(erro!);
    }
}
