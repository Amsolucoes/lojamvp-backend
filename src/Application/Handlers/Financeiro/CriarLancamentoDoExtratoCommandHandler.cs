using LojaApi.Domain.Financeiro;
using LojaApi.Models;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// Cria, a partir da linha do extrato, um lançamento JÁ pago/recebido na conta do extrato: tipo pelo sinal, valor em módulo, na data da linha,
// com a categoria que o usuário escolheu (opcional) e a descrição da linha (ou a que ele digitou).
public class CriarLancamentoDoExtratoCommandHandler(IExtratoRepository extrato, ILancamentosRepository lancamentos, IFinanceiroRepository financeiro) : ICommandHandler<CriarLancamentoDoExtratoCommand>
{
    public async Task<Resultado<object>> HandleAsync(CriarLancamentoDoExtratoCommand command)
    {
        var (lojaIdOuNulo, linhaId, req, usuarioId, usuarioNome) = command;
        if (lojaIdOuNulo is not { } lojaId) return Resultado.Invalido("Loja não encontrada.");

        var linha = await extrato.ObterLinhaAsync(linhaId, lojaId);
        if (linha is null) return Resultado.NaoEncontrado(ExtratoApoio.LinhaNaoEncontrada);
        var erro = ExtratoRegras.ValidarPodeDecidir(linha.Status) ?? ExtratoRegras.ValidarValorDaLinha(linha.Valor);
        if (erro is not null) return Resultado.Invalido(erro);

        var tipo = ExtratoRegras.TipoDoLancamento(linha.Valor);
        if (req.CategoriaId is { } categoriaId)
        {
            var categoria = await financeiro.ObterCategoriaAsync(categoriaId, lojaId);
            if (categoria is null || !categoria.Ativa) return Resultado.Invalido("Categoria não encontrada.");
            if (categoria.Tipo != "ambos" && categoria.Tipo != tipo)
                return Resultado.Invalido(tipo == "pagar" ? "Escolha uma categoria de despesa para esta saída." : "Escolha uma categoria de receita para esta entrada.");
        }

        var descricao = string.IsNullOrWhiteSpace(req.Descricao) ? linha.Descricao : req.Descricao;
        descricao = ExtratoRegras.Truncar(descricao.Trim(), 150);
        if (descricao.Length == 0) descricao = "Movimentação do extrato";

        // O extrato mostra o dia em que o banco lançou (ex.: débito de sábado cai na segunda). O usuário pode informar o dia real.
        var dia = req.Data is { } informada ? LancamentosRegras.AoMeioDia(informada) : ExtratoApoio.DiaDaLinha(linha);
        if (req.Data is not null && (dia.Year < 2000 || dia.Date > DateTime.UtcNow.Date.AddDays(1))) return Resultado.Invalido("Data inválida: use uma data de 2000 em diante e que não seja futura.");
        var lancamento = new LancamentoFinanceiro
        {
            LojaId = lojaId,
            ContaBancariaId = linha.ContaBancariaId,
            Tipo = tipo,
            Modo = "avulsa",
            Descricao = descricao,
            CategoriaId = req.CategoriaId,
            Valor = Math.Abs(linha.Valor),
            Vencimento = dia,
        };
        LancamentoPagamento.MarcarComoPago(lancamento, dia);
        lancamentos.Adicionar(lancamento);

        ExtratoApoio.Decidir(linha, ExtratoRegras.Criada, ExtratoRegras.DecisaoCriou, lancamento.Id, usuarioId, usuarioNome);
        ExtratoApoio.GuardarEstado(linha, lancamento);
        await extrato.SalvarAsync();

        return Resultado.Ok(new { linha.Id, linha.Status, LancamentoId = lancamento.Id });
    }
}
