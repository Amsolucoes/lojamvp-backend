using LojaApi.Domain.Financeiro;
using LojaApi.Models;
using LojaApi.Shared.Application;
using static LojaApi.Domain.Financeiro.ExtratoCartaoTransferenciaRegras;

namespace LojaApi.Application.Financeiro;

// Liga uma SAÍDA do extrato ao pagamento da fatura de um cartão de crédito, pelo pedido do usuário. O valor pago é o da linha, na conta e na data do extrato.
// Usa a MESMA regra de "Pagar fatura" do Financeiro (PagarFaturaCommandHandler): total, parcial (o resto vira saldo rotativo com juros), parcelado
// (o valor da linha é a entrada e o resto vira parcelas) e a antecipação (um adiantamento na fatura, que continua aberta).
// A linha guarda como a fatura ficou, para o "desfazer" saber se mexeram nela depois.
public class PagarFaturaDoExtratoCommandHandler(IExtratoRepository extrato, ICartoesRepository cartoes, IFaturasRepository faturas, ICommandHandler<PagarFaturaCommand> pagarFatura)
    : ICommandHandler<PagarFaturaDoExtratoCommand>
{
    public async Task<Resultado<object>> HandleAsync(PagarFaturaDoExtratoCommand command)
    {
        var (lojaIdOuNulo, linhaId, req, usuarioId, usuarioNome) = command;
        if (lojaIdOuNulo is not { } lojaId) return Resultado.Invalido("Loja não encontrada.");

        var linha = await extrato.ObterLinhaAsync(linhaId, lojaId);
        if (linha is null) return Resultado.NaoEncontrado(ExtratoApoio.LinhaNaoEncontrada);
        var erro = ExtratoRegras.ValidarPodeDecidir(linha.Status);
        if (erro is not null) return Resultado.Invalido(erro);
        if (linha.Valor >= 0) return Resultado.Invalido("Só uma saída do extrato pode pagar a fatura de um cartão.");
        if (req.Mes is < 1 or > 12 || req.Ano is < 2000 or > 2100) return Resultado.Invalido("Mês da fatura inválido.");

        var cartao = await cartoes.ObterCartaoAsync(req.CartaoId, lojaId);
        if (cartao is null) return Resultado.NaoEncontrado("Cartão não encontrado.");

        var situacao = await FaturaDoExtratoApoio.CalcularAsync(faturas, cartao, req.Ano, req.Mes);
        if (situacao.Fatura is { Status: not "pendente" } existente)
            return Resultado.Invalido($"Esta fatura já está {FaturaDoExtratoApoio.TextoDoStatus(existente.Status)}. Desfaça o pagamento dela em Cartões antes de ligar esta linha.");

        var valor = Math.Abs(linha.Valor);
        erro = ValidarPagamentoDeFatura(req.Modo, valor, situacao.Devido, situacao.TotalDaFatura, situacao.Antecipado, req.TotalParcelas);
        if (erro is not null) return Resultado.Invalido(erro);

        var dia = ExtratoApoio.DiaDaLinha(linha);
        if (req.Modo == ModoAntecipado && dia.Date > DateTime.UtcNow.Date) return Resultado.Invalido("A data não pode ser no futuro.");

        // A fatura precisa existir (e ter id) para a linha poder apontar para ela
        var fatura = situacao.Fatura;
        if (fatura is null)
        {
            fatura = new FaturaCartao
            {
                LojaId = lojaId,
                CartaoCreditoId = cartao.Id,
                MesReferencia = new DateTime(req.Ano, req.Mes, 1, 0, 0, 0, DateTimeKind.Utc),
                Vencimento = situacao.Vencimento,
                Total = situacao.TotalCompras,
            };
            faturas.Adicionar(fatura);
            await extrato.SalvarAsync();
        }

        linha.FaturaCartaoId = fatura.Id;
        ExtratoApoio.Decidir(linha, ExtratoRegras.Conciliada, ExtratoRegras.DecisaoFatura, null, usuarioId, usuarioNome);

        if (req.Modo == ModoAntecipado)
        {
            var antecipado = new PagamentoAntecipadoFatura { LojaId = lojaId, FaturaCartaoId = fatura.Id, ContaBancariaId = linha.ContaBancariaId, Valor = valor, Data = dia, Observacao = "Extrato bancário" };
            faturas.Adicionar(antecipado);
            linha.AntecipadoId = antecipado.Id;
            linha.FaturaStatus = fatura.Status;
            linha.FaturaValorPago = fatura.ValorPago;
            await extrato.SalvarAsync();
            return Resultado.Ok(new { linha.Id, linha.Status, FaturaId = fatura.Id });
        }

        // total / parcial / parcelado: o handler do Financeiro grava a fatura e, no mesmo SaveChanges, esta linha
        (linha.FaturaStatus, linha.FaturaValorPago) = req.Modo switch
        {
            ModoTotal => ("pago", situacao.Devido),
            ModoParcial => ("parcial", valor),
            _ => ("financiada", valor),
        };
        var pedido = new PagarFaturaRequest(req.Modo!, req.Modo == ModoParcial ? valor : null, req.Modo == ModoParcelado ? req.TotalParcelas : null,
            req.Modo == ModoParcelado ? valor : null, req.Modo == ModoParcelado ? req.PrimeiraParcela : null, linha.ContaBancariaId, dia);
        var resultado = await pagarFatura.HandleAsync(new PagarFaturaCommand(lojaId, cartao.Id, req.Ano, req.Mes, pedido));
        if (!resultado.Sucesso) return resultado;
        return Resultado.Ok(new { linha.Id, linha.Status, FaturaId = fatura.Id });
    }
}
