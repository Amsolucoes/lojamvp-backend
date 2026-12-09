using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace LojaApi.Domain.Carteira;

// Tipos de lançamento da carteira do cliente (gravados como texto no banco).
public static class TipoMovimentoCarteira
{
    public const string Compra = "compra";       // venda lançada na carteira: aumenta o que o cliente deve
    public const string Pagamento = "pagamento"; // cliente pagou: diminui o que ele deve
}

// Um lançamento na carteira ("fiado") do cliente. O saldo devedor NÃO é guardado: é sempre a soma das compras
// menos a soma dos pagamentos, para nunca ficar fora de sincronia.
public class MovimentoCarteira
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LojaId { get; set; }
    public Guid ClienteId { get; set; }

    [Required, MaxLength(10)]
    public string Tipo { get; set; } = TipoMovimentoCarteira.Compra;

    [Column(TypeName = "decimal(10,2)")]
    public decimal Valor { get; set; }

    public Guid? VendaId { get; set; }            // preenchido nas compras
    [MaxLength(20)]
    public string? FormaPagamento { get; set; }   // preenchido nos pagamentos: dinheiro | pix | credito | debito
    [MaxLength(300)]
    public string? Observacao { get; set; }
    public Guid? MovimentoCaixaId { get; set; }   // entrada criada no caixa quando o cliente pagou

    // Nos pagamentos: as compras (vendas) que o cliente escolheu quitar. Nulo = sem escolha, vale a ordem normal (mais antigas primeiro).
    // Os pagamentos antigos (anteriores a esta escolha) também ficam nulos e continuam se comportando como sempre.
    public Guid[]? VendasIds { get; set; }

    public DateTime Data { get; set; }            // dia da compra ou do recebimento
    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;

    public bool EhCompra() => Tipo == TipoMovimentoCarteira.Compra;

    public static MovimentoCarteira DeCompra(Guid lojaId, Guid clienteId, Guid vendaId, decimal valor, DateTime data) => new()
    {
        LojaId = lojaId, ClienteId = clienteId, Tipo = TipoMovimentoCarteira.Compra,
        VendaId = vendaId, Valor = valor, Data = data,
    };

    public static MovimentoCarteira DePagamento(Guid lojaId, Guid clienteId, decimal valor, string forma, string? observacao,
        DateTime data, Guid movimentoCaixaId, IEnumerable<Guid>? vendasIds = null) => new()
    {
        LojaId = lojaId, ClienteId = clienteId, Tipo = TipoMovimentoCarteira.Pagamento, Valor = valor,
        FormaPagamento = forma, Observacao = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim(),
        Data = data, MovimentoCaixaId = movimentoCaixaId, VendasIds = NormalizarVendas(vendasIds),
    };

    // Sem repetidas; lista vazia vira nula (= sem escolha)
    private static Guid[]? NormalizarVendas(IEnumerable<Guid>? vendasIds)
    {
        var ids = vendasIds?.Distinct().ToArray();
        return ids is { Length: > 0 } ? ids : null;
    }
}
