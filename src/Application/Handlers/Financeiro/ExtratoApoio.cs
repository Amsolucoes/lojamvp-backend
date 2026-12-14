using LojaApi.Domain.Financeiro;
using LojaApi.Models;

namespace LojaApi.Application.Financeiro;

// Passos que os handlers da conciliação bancária compartilham (marcar a decisão na linha, pagar o lançamento, conferir o estado ao desfazer).
internal static class ExtratoApoio
{
    public const string LinhaNaoEncontrada = "Linha do extrato não encontrada.";
    public const string LancamentoNaoEncontrado = "Lançamento não encontrado.";

    public static DateTime DiaDaLinha(ExtratoLinha linha) => LancamentosRegras.AoMeioDia(linha.Data);

    public static void Decidir(ExtratoLinha linha, string situacao, string decisao, Guid? lancamentoId, Guid? usuarioId, string? usuarioNome)
    {
        linha.Status = situacao;
        linha.Decisao = decisao;
        linha.LancamentoId = lancamentoId;
        linha.DecididoEm = DateTime.UtcNow;
        linha.DecididoPorId = usuarioId;
        linha.DecididoPorNome = ExtratoRegras.Truncar(usuarioNome ?? "", 120) is { Length: > 0 } n ? n : null;
    }

    public static void LimparDecisao(ExtratoLinha linha)
    {
        linha.Status = ExtratoRegras.Pendente;
        linha.Decisao = null;
        linha.LancamentoId = null;
        linha.ContaAnteriorId = null;
        linha.LancamentoValor = null;
        linha.LancamentoDescricao = null;
        linha.LancamentoCategoriaId = null;
        linha.LancamentoData = null;
        linha.FaturaCartaoId = null;
        linha.AntecipadoId = null;
        linha.FaturaStatus = null;
        linha.FaturaValorPago = null;
        linha.TransferenciaGrupoId = null;
        linha.DecididoEm = null;
        linha.DecididoPorId = null;
        linha.DecididoPorNome = null;
    }

    public static ExtratoRegras.EstadoDoLancamento Estado(LancamentoFinanceiro l) =>
        new(l.Status, l.PagoEm, l.ContaBancariaId, l.Valor, l.Descricao, l.CategoriaId);

    // Guarda como o lançamento ficou depois da decisão (para o "desfazer" saber se alguém mexeu depois)
    public static void GuardarEstado(ExtratoLinha linha, LancamentoFinanceiro l)
    {
        linha.LancamentoValor = l.Valor;
        linha.LancamentoDescricao = l.Descricao;
        linha.LancamentoCategoriaId = l.CategoriaId;
        linha.LancamentoData = l.PagoEm;
    }

    public static ExtratoRegras.EstadoDoLancamento EstadoGravado(ExtratoLinha linha) =>
        new("pago", linha.LancamentoData ?? DiaDaLinha(linha), linha.ContaBancariaId, linha.LancamentoValor ?? 0m, linha.LancamentoDescricao ?? "", linha.LancamentoCategoriaId);

    // Confirma a linha com um lançamento pendente: o MESMO "pagar/receber" do Financeiro (LancamentoPagamento), na conta do extrato e na data da linha.
    // Devolve a mensagem de erro (nada foi alterado) ou null (linha e lançamento alterados, falta salvar).
    public static string? Conciliar(ExtratoLinha? linha, LancamentoFinanceiro? l, Guid? usuarioId, string? usuarioNome)
    {
        if (linha is null) return LinhaNaoEncontrada;
        var erro = ExtratoRegras.ValidarPodeDecidir(linha.Status);
        if (erro is not null) return erro;
        if (l is null) return LancamentoNaoEncontrado;
        erro = ExtratoRegras.ValidarLancamentoParaConciliar(l.Tipo, l.Status, l.CartaoOrigemId is not null, linha.Valor)
            ?? ExtratoSugestaoRegras.ValidarValorParaConciliar(l.Valor, linha.Valor);
        if (erro is not null) return erro;

        linha.ContaAnteriorId = l.ContaBancariaId;
        l.ContaBancariaId = linha.ContaBancariaId;
        LancamentoPagamento.MarcarComoPago(l, DiaDaLinha(linha));
        Decidir(linha, ExtratoRegras.Conciliada, ExtratoRegras.DecisaoPagou, l.Id, usuarioId, usuarioNome);
        GuardarEstado(linha, l);
        return null;
    }
}
