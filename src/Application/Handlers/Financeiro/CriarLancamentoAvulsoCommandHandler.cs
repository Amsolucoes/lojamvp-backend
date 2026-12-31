using LojaApi.Domain.Financeiro;
using LojaApi.Models;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// Cria um lançamento avulso (uma conta a pagar ou a receber só), já paga ou pendente.
public class CriarLancamentoAvulsoCommandHandler(ILancamentosRepository repositorio) : ICommandHandler<CriarLancamentoAvulsoCommand>
{
    public async Task<Resultado<object>> HandleAsync(CriarLancamentoAvulsoCommand command)
    {
        var (lojaIdOuNulo, req) = command;
        if (lojaIdOuNulo is not { } lojaId) return Resultado.Invalido("Loja não encontrada.");

        if (!LancamentosRegras.TentarNormalizarFormaPagamento(req.FormaPagamento, out var forma))
            return Resultado.Invalido(LancamentosRegras.MensagemFormaPagamentoInvalida);
        var formaGravada = LancamentosRegras.FormaGravadaAoCriar(req.JaPago, forma);

        var (erroTags, tags) = TagsRegras.Normalizar(req.Tags);
        if (erroTags != null) return Resultado.Invalido(erroTags);

        var lancamento = new LancamentoFinanceiro
        {
            LojaId = lojaId,
            ContaBancariaId = req.ContaBancariaId,
            Tipo = req.Tipo,
            Modo = "avulsa",
            Descricao = req.Descricao.Trim(),
            CategoriaId = req.CategoriaId,
            Observacao = req.Observacao,
            Valor = req.Valor,
            Vencimento = LancamentosRegras.AoMeioDia(req.Vencimento),
            Status = req.JaPago ? "pago" : "pendente",
            PagoEm = LancamentosRegras.PagoEmAoCriar(req.JaPago, req.Vencimento, DateTime.UtcNow),
            FormaPagamento = formaGravada,
            Tags = [.. tags],
        };
        repositorio.Adicionar(lancamento);
        await repositorio.SalvarAsync();

        return Resultado.Ok(new { lancamento.Id });
    }
}
