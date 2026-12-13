namespace LojaApi.Domain.Financeiro;

public sealed record LinhaParaSugerir(Guid LojaId, Guid ContaBancariaId, DateTime Data, decimal Valor, string Descricao);

public sealed record LancamentoCandidato(Guid Id, Guid LojaId, string Tipo, string Status, string Descricao, decimal Valor, DateTime Vencimento,
    Guid? ContaBancariaId, DateTime? PagoEm, bool NaoAfetaSaldo = false, bool VeioDeCartao = false);

public sealed record CandidatoSugerido(Guid LancamentoId, int Pontos, string Motivo, bool ValorDiferente);

// Resultado para uma linha: até 3 candidatos pendentes (melhor primeiro), um possível "já lançado" e a dica (fatura de cartão / transferência).
public sealed record SugestaoDaLinha(IReadOnlyList<CandidatoSugerido> Candidatos, CandidatoSugerido? JaLancado, string? Dica, bool Ambigua);

// Sugere com qual lançamento do Financeiro cada linha do extrato se parece. Só sugere: quem confirma é o usuário.
public static class ExtratoSugestaoRegras
{
    public const int JanelaDeDias = 7;
    public const int JanelaJaLancadoDias = 3;
    public const int MaxCandidatos = 3;
    public const decimal ToleranciaMinima = 1.00m;   // R$ — diferença aceita como "valor diferente" (sugestão fraca)
    public const decimal ToleranciaPercentual = 0.01m;

    public const string DicaFaturaCartao = "fatura_cartao";
    public const string DicaTransferencia = "transferencia";
    public const string TextoDicaFaturaCartao = "Parece pagamento de fatura de cartão";
    public const string TextoDicaTransferencia = "Parece transferência entre contas suas";

    private static readonly HashSet<string> PalavrasSemValor =
    [
        "de", "da", "do", "das", "dos", "em", "para", "com", "por", "sem", "the", "pix", "ted", "doc", "pgto", "pagto", "pagamento", "pag", "compra",
        "debito", "credito", "transferencia", "transf", "enviado", "recebido", "envio", "recebimento", "tarifa", "conta", "banco", "ref", "nr", "num",
    ];

    private static readonly string[] FrasesFatura =
    [
        "fatura", "pagamento cartao", "pgto cartao", "pagto cartao", "pag cartao", "cartao de credito", "cartao credito", "pagamento de fatura", "pag fatura",
    ];

    private static readonly string[] FrasesTransferencia =
    [
        "mesma titularidade", "transferencia propria", "transf propria", "entre contas", "transf entre contas", "transferencia entre contas", "transf mesma titular",
    ];

    public static string? DicaDaDescricao(string? descricao)
    {
        var n = ExtratoRegras.NormalizarTexto(descricao);
        if (FrasesFatura.Any(f => ContemFrase(n, f))) return DicaFaturaCartao;
        if (FrasesTransferencia.Any(f => ContemFrase(n, f))) return DicaTransferencia;
        return null;
    }

    public static string TextoDaDica(string? dica) => dica switch
    {
        DicaFaturaCartao => TextoDicaFaturaCartao,
        DicaTransferencia => TextoDicaTransferencia,
        _ => "",
    };

    private static bool ContemFrase(string normalizado, string frase) => (" " + normalizado + " ").Contains(" " + frase + " ", StringComparison.Ordinal);

    public static SugestaoDaLinha Sugerir(LinhaParaSugerir linha, IEnumerable<LancamentoCandidato> lancamentos)
    {
        var dica = DicaDaDescricao(linha.Descricao);
        if (linha.Valor == 0) return new SugestaoDaLinha([], null, dica, false);

        var tipoEsperado = ExtratoRegras.TipoDoLancamento(linha.Valor);
        var valorAbs = Math.Abs(linha.Valor);
        var doMesmoLugar = lancamentos.Where(l => l.LojaId == linha.LojaId && l.Tipo == tipoEsperado).ToList();

        var candidatos = new List<(CandidatoSugerido Item, int Dias, DateTime Vencimento)>();
        // Linhas que parecem fatura/transferência não casam sozinhas: o usuário decide
        if (dica is null)
        {
            foreach (var l in doMesmoLugar.Where(l => l.Status == "pendente" && !l.VeioDeCartao))
            {
                if (l.ContaBancariaId is { } conta && conta != linha.ContaBancariaId) continue;
                var dias = DiasEntre(l.Vencimento, linha.Data);
                if (Math.Abs(dias) > JanelaDeDias) continue;

                var diferenca = l.Valor - valorAbs;
                var igual = diferenca == 0;
                if (!igual && Math.Abs(diferenca) > Tolerancia(valorAbs)) continue;

                var pontos = igual ? 100 : 40;
                pontos += 30 - 4 * Math.Abs(dias);
                if (l.ContaBancariaId == linha.ContaBancariaId) pontos += 10;
                var parecido = TextoParecido(linha.Descricao, l.Descricao);
                pontos += parecido ? 20 : 0;

                var motivo = (igual ? "mesmo valor" : $"valor diferente ({DinheiroTexto(Math.Abs(diferenca))} a {(diferenca > 0 ? "mais" : "menos")} no lançamento)")
                    + ", " + TextoDoVencimento(dias) + (parecido ? ", descrição parecida" : "");
                candidatos.Add((new CandidatoSugerido(l.Id, pontos, motivo, !igual), Math.Abs(dias), l.Vencimento));
            }
        }

        var ordenados = candidatos.OrderByDescending(c => c.Item.Pontos).ThenBy(c => c.Dias).ThenBy(c => c.Vencimento).ThenBy(c => c.Item.LancamentoId).ToList();
        var top = ordenados.Take(MaxCandidatos).Select(c => c.Item).ToList();
        var ambigua = top.Count >= 2 && top[0].Pontos == top[1].Pontos;

        return new SugestaoDaLinha(top, JaLancado(linha, doMesmoLugar), dica, ambigua);
    }

    // Já existe um lançamento PAGO, na mesma conta, com o mesmo valor e data próxima: provavelmente já foi lançado à mão
    private static CandidatoSugerido? JaLancado(LinhaParaSugerir linha, List<LancamentoCandidato> doMesmoTipo)
    {
        var valorAbs = Math.Abs(linha.Valor);
        var achados = doMesmoTipo
            .Where(l => l.Status == "pago" && !l.NaoAfetaSaldo && l.ContaBancariaId == linha.ContaBancariaId && l.Valor == valorAbs)
            .Select(l => (L: l, Dias: DiasEntre(l.PagoEm ?? l.Vencimento, linha.Data)))
            .Where(x => Math.Abs(x.Dias) <= JanelaJaLancadoDias)
            .OrderBy(x => Math.Abs(x.Dias)).ThenBy(x => x.L.Id)
            .ToList();
        if (achados.Count == 0) return null;
        var (melhor, dias) = achados[0];
        var quando = dias == 0 ? "no mesmo dia" : $"{Math.Abs(dias)} dia{(Math.Abs(dias) == 1 ? "" : "s")} {(dias < 0 ? "antes" : "depois")}";
        return new CandidatoSugerido(melhor.Id, 100 - 10 * Math.Abs(dias), $"já existe um lançamento pago do mesmo valor, {quando}", false);
    }

    // dias de (data do lançamento) em relação à data da linha: negativo = o lançamento é ANTES da linha
    public static int DiasEntre(DateTime lancamento, DateTime linha) => (int)(lancamento.Date - linha.Date).TotalDays;

    private static string TextoDoVencimento(int dias) => dias switch
    {
        0 => "vence no mesmo dia",
        < 0 => $"vence {-dias} dia{(dias == -1 ? "" : "s")} antes",
        _ => $"vence {dias} dia{(dias == 1 ? "" : "s")} depois",
    };

    private static decimal Tolerancia(decimal valorAbs) => Math.Max(ToleranciaMinima, Math.Round(valorAbs * ToleranciaPercentual, 2));

    // O servidor também confere na hora de confirmar: valor igual ou dentro da tolerância (o lançamento NÃO muda de valor ao ser pago)
    public static string? ValidarValorParaConciliar(decimal valorDoLancamento, decimal valorDaLinha)
    {
        var abs = Math.Abs(valorDaLinha);
        if (Math.Abs(valorDoLancamento - abs) <= Tolerancia(abs)) return null;
        return $"O valor do lançamento ({DinheiroTexto(valorDoLancamento)}) é bem diferente do valor do extrato ({DinheiroTexto(abs)}). Corrija o valor do lançamento no Financeiro ou use \"Criar lançamento\".";
    }

    private static string DinheiroTexto(decimal v) => "R$ " + v.ToString("N2", new System.Globalization.CultureInfo("pt-BR"));

    // Palavras úteis em comum (sem acento/caixa, sem palavras genéricas como "pix" ou "pagamento")
    public static bool TextoParecido(string? a, string? b) => PalavrasEmComum(a, b) >= 1;

    public static int PalavrasEmComum(string? a, string? b)
    {
        var ta = Palavras(a);
        var tb = Palavras(b);
        return ta.Intersect(tb).Count();
    }

    private static HashSet<string> Palavras(string? texto) =>
        ExtratoRegras.NormalizarTexto(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.Length >= 3 && !PalavrasSemValor.Contains(p) && !p.All(char.IsDigit)).ToHashSet();
}
