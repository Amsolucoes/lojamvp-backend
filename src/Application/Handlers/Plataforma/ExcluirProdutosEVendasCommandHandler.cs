using LojaApi.Application.Produtos;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Plataforma;

// Apaga produtos, vendas, trocas e ajustes de caixa da loja (mantém clientes, usuários e a loja).
public class ExcluirProdutosEVendasCommandHandler(IAdminRepository repositorio, IFotosDeProdutos fotos) : ICommandHandler<ExcluirProdutosEVendasCommand>
{
    public async Task<Resultado<object>> HandleAsync(ExcluirProdutosEVendasCommand command)
    {
        if (!await repositorio.LojaExisteAsync(command.Id)) return Resultado.NaoEncontrado();

        // As chaves das fotos são lidas antes de apagar os produtos; os arquivos saem do R2 depois (se falhar, a limpeza continua valendo)
        var fotosDaLoja = await fotos.LerAsync(command.Id, null);
        await repositorio.ExcluirProdutosEVendasAsync(command.Id);
        await fotos.ApagarArquivosAsync(command.Id, fotosDaLoja, limparColunas: false);
        return Resultado.Ok(new MensagemDto("Produtos, vendas, trocas e ajustes de caixa foram removidos. Clientes e usuários foram mantidos."));
    }
}
