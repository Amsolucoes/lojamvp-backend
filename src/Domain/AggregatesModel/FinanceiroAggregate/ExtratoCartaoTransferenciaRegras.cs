using System.Globalization;

namespace LojaApi.Domain.Financeiro;

public sealed record CartaoParaSugerir(Guid Id, string Nome);

// Um lado de uma transferência entre contas já registrada (ajuste de entrada ou saída da conta)
public sealed record AjusteCandidato(Guid Id, Guid GrupoId, Guid LojaId, Guid ContaBancariaId, string Tipo, decimal Valor, DateTime Data, string? Observacao);

public sealed record TransferenciaExistente(Guid GrupoId, decimal Valor, DateTime Data, string? Observacao);

// Regras puras de duas ligações do extrato com o Financeiro: pagamento de fatura de cartão de crédito e transferência entre contas da loja.
public static class ExtratoCartaoTransferenciaRegras
{
    public const string ModoTotal = "total";
    public const string ModoParcial = "parcial";
    public const string ModoParcelado = "parcelado";
    public const string ModoAntecipado = "antecipado";
    public static readonly string[] Modos = [ModoTotal, ModoParcial, ModoParcelado, ModoAntecipado];

    public const int JanelaDaTransferenciaEmDias = 7;

    // Palavras que não identificam um cartão sozinhas ("Visa", "Cartão de crédito"...)
    private static readonly HashSet<string> PalavrasGenericasDeCartao =
    [
        "cartao", "credito", "debito", "card", "visa", "master", "mastercard", "elo", "amex", "hipercard", "platinum", "gold", "black", "banco", "de", "da", "do",
    ];

    // ── Qual cartão a linha parece pagar ─────────────────────────────────────

    // Só saída. O cartão aparece no texto do extrato (ex.: "Pix enviado - Mercado pago instituicao" para o cartão "Mercado Pago"):
    // todas as palavras que identificam o cartão estão na descrição. Se mais de um cartão serve, ganha o de mais palavras; empate = nenhum.
    public static CartaoParaSugerir? CartaoSugerido(string? descricao, decimal valorDaLinha, IEnumerable<CartaoParaSugerir> cartoes)
    {
        if (valorDaLinha >= 0) return null;
        var palavras = ExtratoRegras.NormalizarTexto(descricao).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        if (palavras.Count == 0) return null;

        var achados = new List<(CartaoParaSugerir Cartao, int Peso)>();
        foreach (var c in cartoes)
        {
            var todas = ExtratoRegras.NormalizarTexto(c.Nome).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => p.Length >= 3).ToList();
            var identificam = todas.Where(p => !PalavrasGenericasDeCartao.Contains(p)).ToList();
            if (identificam.Count == 0) continue;
            if (identificam.All(palavras.Contains)) achados.Add((c, identificam.Count));
        }
        if (achados.Count == 0) return null;
        var melhor = achados.Max(a => a.Peso);
        var melhores = achados.Where(a => a.Peso == melhor).ToList();
        return melhores.Count == 1 ? melhores[0].Cartao : null;
    }

    // ── Qual fatura ──────────────────────────────────────────────────────────

    // A fatura cujo vencimento é o mais perto da data do pagamento (olhando o mês anterior, o do pagamento e o seguinte)
    public static (int Ano, int Mes) MesSugeridoDaFatura(int diaVencimento, DateTime dataDoPagamento)
    {
        var baseMes = new DateTime(dataDoPagamento.Year, dataDoPagamento.Month, 1);
        (int Ano, int Mes, int Dias)? melhor = null;
        foreach (var delta in new[] { -1, 0, 1 })
        {
            var m = baseMes.AddMonths(delta);
            var venc = CartaoRegras.VencimentoDaFatura(diaVencimento, m.Year, m.Month);
            var dias = Math.Abs((venc.Date - dataDoPagamento.Date).Days);
            if (melhor is null || dias < melhor.Value.Dias) melhor = (m.Year, m.Month, dias);
        }
        return (melhor!.Value.Ano, melhor.Value.Mes);
    }

    // ── Validação do pagamento ───────────────────────────────────────────────

    private static string Dinheiro(decimal v) => "R$ " + v.ToString("N2", new CultureInfo("pt-BR"));

    // valorAbs: o valor do extrato. devido: o que falta pagar da fatura (compras - adiantado + parcelas que vencem no mês).
    // totalDaFatura (compras + parcelas de financiamento do mês, como a tela mostra) e jaAntecipado só importam para a antecipação.
    public static string? ValidarPagamentoDeFatura(string? modo, decimal valorAbs, decimal devido, decimal totalDaFatura, decimal jaAntecipado, int? parcelas)
    {
        if (modo is null || !Modos.Contains(modo)) return "Escolha como a fatura foi paga: total, parcelado, parte do valor ou antecipação.";
        if (valorAbs <= 0) return "O valor do extrato precisa ser maior que zero.";

        switch (modo)
        {
            case ModoTotal:
                if (devido <= 0) return "Esta fatura não tem nada a pagar.";
                return Math.Abs(devido - valorAbs) <= ExtratoSugestaoRegras.ToleranciaMinima ? null
                    : $"O valor do extrato ({Dinheiro(valorAbs)}) é diferente do total da fatura ({Dinheiro(devido)}). Escolha parcelar o resto, pagar só uma parte ou antecipação.";
            case ModoParcial:
                return valorAbs < devido ? null : $"Para pagar só uma parte, o valor do extrato ({Dinheiro(valorAbs)}) tem que ser menor que o total da fatura ({Dinheiro(devido)}).";
            case ModoParcelado:
                if (valorAbs >= devido) return $"Para parcelar o resto, o valor do extrato ({Dinheiro(valorAbs)}) tem que ser menor que o total da fatura ({Dinheiro(devido)}): ele é a entrada.";
                return parcelas is >= FaturaRegras.MinParcelasDoFinanciamento and <= FaturaRegras.MaxParcelasDoFinanciamento ? null : "Escolha entre 2 e 24 parcelas.";
            default:
                return FaturaRegras.AdiantamentoDentroDoTotal(jaAntecipado, valorAbs, totalDaFatura) ? null : "O valor adiantado não pode ultrapassar o total da fatura.";
        }
    }

    // ── Transferência já registrada ──────────────────────────────────────────

    // A linha é a "ponta" de uma transferência que o usuário já registrou (pelo outro extrato, ou à mão): mesma conta, mesmo valor, lado certo
    // (saída do extrato = saída da conta) e data perto. Cada transferência tem dois lados (uma conta e a outra), e cada lado liga a uma linha só:
    // os lados já ligados (grupo + conta) ficam de fora.
    public static TransferenciaExistente? TransferenciaJaRegistrada(LinhaParaSugerir linha, IEnumerable<AjusteCandidato> ajustes, IReadOnlySet<(Guid GrupoId, Guid ContaId)> ladosJaLigados)
    {
        if (linha.Valor == 0) return null;
        var tipo = linha.Valor < 0 ? "saida" : "entrada";
        var valor = Math.Abs(linha.Valor);
        return ajustes
            .Where(a => a.LojaId == linha.LojaId && a.ContaBancariaId == linha.ContaBancariaId && a.Tipo == tipo && a.Valor == valor && !ladosJaLigados.Contains((a.GrupoId, a.ContaBancariaId)))
            .Select(a => (A: a, Dias: Math.Abs(ExtratoSugestaoRegras.DiasEntre(a.Data, linha.Data))))
            .Where(x => x.Dias <= JanelaDaTransferenciaEmDias)
            .OrderBy(x => x.Dias).ThenBy(x => x.A.Id)
            .Select(x => new TransferenciaExistente(x.A.GrupoId, x.A.Valor, x.A.Data, x.A.Observacao))
            .FirstOrDefault();
    }
}
