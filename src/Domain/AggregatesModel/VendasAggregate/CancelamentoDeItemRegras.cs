using System.Globalization;
using System.Text.Json;

namespace LojaApi.Domain.Vendas;

// Uma forma de pagamento da venda (como o caixa grava: { "forma": "pix", "valor": 50 }). "carteira" é a parte que o cliente paga depois.
public record PagamentoDaVenda(string Forma, decimal Valor);

// Regras puras de cancelar apenas um item de uma venda (a venda continua) e de desfazer esse cancelamento.
//
// REGRA DO CAIXA: cancelar o item reduz a venda pelo valor dele já sem a parte proporcional do desconto. Esse valor sai
//   1º da carteira do cliente (o fiado: esse dinheiro nem entrou no caixa), limitado ao que ainda está devendo;
//   2º das formas de pagamento, da última para a primeira (cada uma até zerar; a que zera sai da lista);
//   3º por último, devolve ao cliente o crédito de loja que ele tinha usado.
// O que saiu de cada lugar fica guardado no item, para o desfazer repor exatamente igual.
public static class CancelamentoDeItemRegras
{
    public const string FormaCreditoDaLoja = "credito_loja";
    private const string FormaCarteira = "carteira";

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    // Quanto o item abate da venda: o subtotal menos a parte proporcional do desconto (em centavos).
    public static (decimal Liquido, decimal Desconto) AbatimentoDoItem(decimal subtotal, decimal totalDaVenda, decimal descontoDaVenda)
    {
        if (subtotal <= 0 || totalDaVenda <= 0 || descontoDaVenda <= 0) return (Math.Max(0, subtotal), 0m);
        var desconto = Math.Min(subtotal, Math.Round(descontoDaVenda * subtotal / totalDaVenda, 2, MidpointRounding.AwayFromZero));
        return (subtotal - desconto, desconto);
    }

    // As formas de pagamento da venda: o JSON do caixa, ou (sem JSON legível) a forma principal com o valor devido.
    public static List<PagamentoDaVenda> LerPagamentos(string? formasJson, string formaPrincipal, decimal valorDevido)
    {
        var lista = LerLista(formasJson);
        return lista ?? [new PagamentoDaVenda(formaPrincipal, valorDevido)];
    }

    // O JSON que o caixa entende (sem nenhuma forma, "[]": a venda continua com o JSON, só que vazio, para o desfazer saber que ele existia).
    public static string PagamentosParaJson(IEnumerable<PagamentoDaVenda> pagamentos) => JsonSerializer.Serialize(pagamentos.Select(Compacto), Json);

    public static (List<PagamentoDaVenda> Novos, List<PagamentoDaVenda> Partes) DistribuirAbatimento(
        IEnumerable<PagamentoDaVenda> pagamentos, decimal abatimento, decimal carteiraAbativel, decimal creditoUsado)
    {
        var novos = pagamentos.Select(p => p with { }).ToList();
        var partes = new List<PagamentoDaVenda>();
        var restante = Math.Max(0, abatimento);

        // 1º carteira
        var limiteCarteira = Math.Max(0, carteiraAbativel);
        for (var i = 0; i < novos.Count && restante > 0 && limiteCarteira > 0; i++)
        {
            if (novos[i].Forma != FormaCarteira) continue;
            var tira = Math.Min(Math.Min(restante, limiteCarteira), novos[i].Valor);
            if (tira <= 0) continue;
            novos[i] = novos[i] with { Valor = novos[i].Valor - tira };
            Somar(partes, FormaCarteira, tira);
            restante -= tira;
            limiteCarteira -= tira;
        }

        // 2º formas de pagamento, da última para a primeira
        for (var i = novos.Count - 1; i >= 0 && restante > 0; i--)
        {
            if (novos[i].Forma == FormaCarteira) continue;
            var tira = Math.Min(restante, novos[i].Valor);
            if (tira <= 0) continue;
            novos[i] = novos[i] with { Valor = novos[i].Valor - tira };
            Somar(partes, novos[i].Forma, tira);
            restante -= tira;
        }

        // 3º crédito de loja
        var credito = Math.Min(restante, Math.Max(0, creditoUsado));
        if (credito > 0) Somar(partes, FormaCreditoDaLoja, credito);

        novos.RemoveAll(p => p.Valor <= 0);
        return (novos, partes);
    }

    // Repõe o que o cancelamento tirou: cada parte volta na sua forma (a que tinha zerado é recriada no fim da lista).
    public static List<PagamentoDaVenda> DevolverPartes(IEnumerable<PagamentoDaVenda> pagamentos, IEnumerable<PagamentoDaVenda> partes)
    {
        var lista = pagamentos.Select(p => p with { }).ToList();
        foreach (var parte in partes.Where(p => p.Forma != FormaCreditoDaLoja))
        {
            var i = lista.FindIndex(p => p.Forma == parte.Forma);
            if (i >= 0) lista[i] = lista[i] with { Valor = lista[i].Valor + parte.Valor };
            else lista.Add(parte);
        }
        return lista;
    }

    public static string PartesParaJson(IEnumerable<PagamentoDaVenda> partes) => JsonSerializer.Serialize(partes.Select(Compacto), Json);

    // 4.00 vira 4 no JSON (como o caixa grava)
    private static PagamentoDaVenda Compacto(PagamentoDaVenda p) => p with { Valor = p.Valor / 1.0000000000000000000000000000m };

    public static List<PagamentoDaVenda> LerPartes(string? json) => LerLista(json) ?? [];

    // Item de produto, ainda não cancelado, e que não seja o último ativo da venda (nesse caso exclui-se a venda).
    public static string? MotivoQueNaoCancela(bool ehProduto, bool jaCancelado, int itensAtivos)
    {
        if (!ehProduto) return "Só dá para cancelar item de produto.";
        if (jaCancelado) return "Este item já está cancelado.";
        if (itensAtivos <= 1) return "Este é o único item da venda. Exclua a venda inteira.";
        return null;
    }

    // Por que uma venda excluída (ou um item cancelado) não pode ser restaurado agora; nulo = pode.
    public static string? MotivoQueNaoRestaura(bool produtoExiste, string? motivoGuardado, string? nomeProduto = null)
    {
        if (!string.IsNullOrWhiteSpace(motivoGuardado)) return motivoGuardado;
        if (!produtoExiste) return $"O produto \"{nomeProduto}\" não existe mais. Recrie o produto para restaurar.";
        return null;
    }

    // O nome do item pode vir com a variação no fim ("Camisa (M / Azul)"): isto devolve só "Camisa".
    public static string NomeBase(string nomeDoItem)
    {
        var i = nomeDoItem.LastIndexOf(" (", StringComparison.Ordinal);
        return i > 0 && nomeDoItem.EndsWith(')') ? nomeDoItem[..i] : nomeDoItem;
    }

    // Um produto (recriado depois de excluído) é o mesmo do item da venda se tiver o mesmo código de barras ou, sem código, o mesmo nome.
    public static bool ProdutoCorrespondeAoItem(string nomeProduto, string? codigoProduto, string nomeDoItem, string? codigoDoItem)
    {
        if (!string.IsNullOrWhiteSpace(codigoDoItem) && string.Equals(codigoProduto, codigoDoItem, StringComparison.OrdinalIgnoreCase)) return true;
        var nome = nomeProduto.Trim();
        var item = nomeDoItem.Trim();
        return string.Equals(nome, item, StringComparison.OrdinalIgnoreCase)
            || item.StartsWith(nome + " (", StringComparison.OrdinalIgnoreCase);
    }

    private static void Somar(List<PagamentoDaVenda> partes, string forma, decimal valor)
    {
        var i = partes.FindIndex(p => p.Forma == forma);
        if (i >= 0) partes[i] = partes[i] with { Valor = partes[i].Valor + valor };
        else partes.Add(new PagamentoDaVenda(forma, valor));
    }

    // Lê [{ "forma": "...", "valor": n }]; nulo quando não for uma lista legível (um "[]" legível dá lista vazia).
    private static List<PagamentoDaVenda>? LerLista(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
            var lista = new List<PagamentoDaVenda>();
            foreach (var f in doc.RootElement.EnumerateArray())
            {
                if (f.ValueKind != JsonValueKind.Object) continue;
                if (!f.TryGetProperty("forma", out var forma) || forma.ValueKind != JsonValueKind.String) continue;
                if (!f.TryGetProperty("valor", out var valor) || !valor.TryGetDecimal(out var v)) continue;
                lista.Add(new PagamentoDaVenda(forma.GetString()!, v));
            }
            return lista;
        }
        catch (JsonException) { return null; }
    }
}
