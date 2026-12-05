namespace LojaApi.Domain.Produtos;

// Um item da composição do kit: qual produto e quantas unidades dele entram em cada kit.
public record ComponenteDoKit(Guid ProdutoId, decimal Quantidade);

// Regras puras do kit promocional (sem banco): o kit é um produto de tipo de venda "kit", sem estoque próprio.
// O estoque dele é virtual (quantos kits dá para montar) e vender um kit baixa o estoque de cada componente.
public static class KitsRegras
{
    public const string TipoVenda = "kit";
    public const int MinimoDeItens = 2;

    public static bool EhKit(string? tipoVenda) => string.Equals(tipoVenda, TipoVenda, StringComparison.OrdinalIgnoreCase);

    // ── Composição ──

    // Pelo menos 2 linhas (o mesmo produto pode repetir), cada uma com quantidade inteira maior que zero, sem o próprio kit dentro dele
    public static string? ValidarComposicao(Guid? kitId, IReadOnlyList<ComponenteDoKit> itens)
    {
        if (itens.Count < MinimoDeItens) return "O kit precisa ter pelo menos 2 itens.";
        if (itens.Any(i => !QuantidadeInteiraPositiva(i.Quantidade)))
            return "A quantidade de cada item do kit deve ser um número inteiro maior que zero.";
        if (kitId.HasValue && itens.Any(i => i.ProdutoId == kitId.Value)) return "O kit não pode conter ele mesmo.";
        return null;
    }

    // O produto escolhido como item: não pode ser outro kit, ter variações (o estoque seria ambíguo) nem estar inativo
    public static string? ValidarComponente(string nome, string tipoVenda, bool temVariacoesAtivas, bool ativo)
    {
        if (EhKit(tipoVenda)) return $"'{nome}' é um kit e não pode ser item de outro kit.";
        if (temVariacoesAtivas) return $"'{nome}' tem variações (tamanho/cor) e não pode ser item de um kit.";
        if (!ativo) return $"'{nome}' está inativo e não pode ser item de um kit.";
        return null;
    }

    // ── Venda ──

    public static string? ValidarQuantidadeVendida(decimal quantidade) =>
        QuantidadeInteiraPositiva(quantidade) ? null : "A quantidade de kits deve ser um número inteiro maior que zero.";

    // O que a venda de N kits tira do estoque, por produto (linhas repetidas do mesmo produto se somam; mantém a ordem da composição)
    public static IReadOnlyList<ComponenteDoKit> ConsumoDaVenda(IEnumerable<ComponenteDoKit> composicao, decimal quantidadeDeKits) =>
        composicao
            .GroupBy(c => c.ProdutoId)
            .Select(g => new ComponenteDoKit(g.Key, g.Sum(c => c.Quantidade) * quantidadeDeKits))
            .ToList();

    // ── Estoque virtual e preço de referência ──

    // Quantos kits dá para montar: o menor "estoque ÷ quantidade por kit" (arredondado para baixo) entre os componentes
    public static decimal EstoqueDoKit(IReadOnlyList<ComponenteDoKit> composicao, Func<Guid, decimal> estoqueDe)
    {
        var porKit = ConsumoDaVenda(composicao, 1m);
        if (porKit.Count == 0) return 0m;
        return porKit.Min(c => Math.Max(0m, Math.Floor(estoqueDe(c.ProdutoId) / c.Quantidade)));
    }

    // Quanto custaria comprar os itens separados (para o lojista comparar com o preço do kit)
    public static decimal SomaDosPrecos(IEnumerable<ComponenteDoKit> composicao, Func<Guid, decimal> precoDe) =>
        composicao.Sum(c => precoDe(c.ProdutoId) * c.Quantidade);

    // Custo do kit para os relatórios de lucro: o que custam os itens que saem do estoque
    public static decimal CustoDoKit(IEnumerable<ComponenteDoKit> composicao, Func<Guid, decimal> custoDe) =>
        composicao.Sum(c => custoDe(c.ProdutoId) * c.Quantidade);

    // ── Textos ──

    public static string MensagemSemEstoque(string nomeKit, string nomeComponente, decimal disponivel, decimal necessario) =>
        $"Estoque insuficiente para o kit '{nomeKit}': o item '{nomeComponente}' tem {Formatar(disponivel)} em estoque e a venda precisa de {Formatar(necessario)}.";

    public static string ObservacaoDaVenda(Guid vendaId, string nomeKit, string nomeComponente) =>
        $"Venda #{vendaId.ToString()[..8]} - Kit {nomeKit} (item {nomeComponente})";

    public static string ObservacaoDoEstorno(Guid vendaId, string nomeKit, string nomeComponente) =>
        $"Estorno da venda #{vendaId.ToString()[..8]} (excluída) - Kit {nomeKit} (item {nomeComponente})";

    // "'Brinco' faz parte de kit ativo: Combo A." (ou "kit: ..." quando vale qualquer kit, ativo ou não)
    public static string MensagemItemDeKit(string nomeProduto, IReadOnlyList<string> nomesDosKits, bool soAtivos)
    {
        var palavra = (nomesDosKits.Count == 1 ? "kit" : "kits") + (soAtivos ? (nomesDosKits.Count == 1 ? " ativo" : " ativos") : "");
        return $"'{nomeProduto}' faz parte de {palavra}: {string.Join(", ", nomesDosKits)}.";
    }

    private static bool QuantidadeInteiraPositiva(decimal q) => q > 0 && q == decimal.Truncate(q);

    private static string Formatar(decimal valor) => valor.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
}
