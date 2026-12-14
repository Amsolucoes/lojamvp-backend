using LojaApi.Domain.Financeiro;
using LojaApi.Models;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// Liga uma linha do extrato a uma transferência entre duas contas da loja, pelo pedido do usuário.
// Sem grupo informado: registra a transferência (uma saída e uma entrada, no mesmo grupo, como em Contas → Transferir), na data da linha.
// Com o grupo de uma transferência que JÁ foi registrada (ex.: pelo extrato da outra conta): só liga a linha, sem mexer nos saldos (não conta duas vezes).
public class RegistrarTransferenciaDoExtratoCommandHandler(IExtratoRepository extrato, IFinanceiroRepository financeiro) : ICommandHandler<RegistrarTransferenciaDoExtratoCommand>
{
    public async Task<Resultado<object>> HandleAsync(RegistrarTransferenciaDoExtratoCommand command)
    {
        var (lojaIdOuNulo, linhaId, req, usuarioId, usuarioNome) = command;
        if (lojaIdOuNulo is not { } lojaId) return Resultado.Invalido("Loja não encontrada.");

        var linha = await extrato.ObterLinhaAsync(linhaId, lojaId);
        if (linha is null) return Resultado.NaoEncontrado(ExtratoApoio.LinhaNaoEncontrada);
        var erro = ExtratoRegras.ValidarPodeDecidir(linha.Status) ?? ExtratoRegras.ValidarValorDaLinha(linha.Valor);
        if (erro is not null) return Resultado.Invalido(erro);

        if (req.ContaOutraId == linha.ContaBancariaId) return Resultado.Invalido("Escolha a outra conta: ela precisa ser diferente da conta deste extrato.");
        var outra = await financeiro.ObterContaAsync(req.ContaOutraId, lojaId);
        var daLinha = await financeiro.ObterContaAsync(linha.ContaBancariaId, lojaId);
        if (outra is null || daLinha is null) return Resultado.NaoEncontrado("Conta não encontrada.");

        var valor = Math.Abs(linha.Valor);
        var saiu = linha.Valor < 0;   // saída do extrato: o dinheiro foi desta conta para a outra

        if (req.TransferenciaGrupoId is { } grupoId)
        {
            var ajustes = await extrato.ListarAjustesDoGrupoAsync(grupoId, lojaId);
            var tipoDaLinha = saiu ? "saida" : "entrada";
            var ladoDaLinha = ajustes.FirstOrDefault(a => a.ContaBancariaId == linha.ContaBancariaId && a.Tipo == tipoDaLinha && a.Valor == valor);
            var ladoDaOutra = ajustes.FirstOrDefault(a => a.ContaBancariaId == outra.Id && a.Tipo == (saiu ? "entrada" : "saida") && a.Valor == valor);
            if (ladoDaLinha is null || ladoDaOutra is null || ajustes.Count != 2)
                return Resultado.Invalido("Essa transferência não combina com esta linha (conta, sentido ou valor diferentes).");
            if ((await extrato.ListarLadosDeTransferenciaLigadosAsync([grupoId], lojaId, linha.Id)).Contains((grupoId, linha.ContaBancariaId)))
                return Resultado.Invalido("Essa transferência já está ligada a outra linha do extrato.");

            linha.TransferenciaGrupoId = grupoId;
            ExtratoApoio.Decidir(linha, ExtratoRegras.Conciliada, ExtratoRegras.DecisaoTransferenciaJaRegistrada, null, usuarioId, usuarioNome);
            await extrato.SalvarAsync();
            return Resultado.Ok(new { linha.Id, linha.Status, TransferenciaGrupoId = grupoId });
        }

        var grupo = Guid.NewGuid();
        var (origem, destino) = saiu ? (daLinha, outra) : (outra, daLinha);
        var data = ExtratoApoio.DiaDaLinha(linha);
        financeiro.Adicionar(new AjusteContaBancaria
        {
            LojaId = lojaId, ContaBancariaId = origem.Id, Tipo = "saida", Valor = valor, TransferenciaGrupoId = grupo, CriadoEm = data,
            Observacao = FinanceiroRegras.ObservacaoDaTransferencia("para", destino.Nome, "extrato bancário"),
        });
        financeiro.Adicionar(new AjusteContaBancaria
        {
            LojaId = lojaId, ContaBancariaId = destino.Id, Tipo = "entrada", Valor = valor, TransferenciaGrupoId = grupo, CriadoEm = data,
            Observacao = FinanceiroRegras.ObservacaoDaTransferencia("de", origem.Nome, "extrato bancário"),
        });

        linha.TransferenciaGrupoId = grupo;
        ExtratoApoio.Decidir(linha, ExtratoRegras.Conciliada, ExtratoRegras.DecisaoTransferiu, null, usuarioId, usuarioNome);
        await extrato.SalvarAsync();
        return Resultado.Ok(new { linha.Id, linha.Status, TransferenciaGrupoId = grupo });
    }
}
