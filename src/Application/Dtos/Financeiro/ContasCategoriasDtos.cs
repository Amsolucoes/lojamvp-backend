namespace LojaApi.Application.Financeiro;

// O que o Financeiro (contas e categorias) DEVOLVE (os nomes das propriedades viram o JSON da API)

public record ContaBancariaDto(Guid Id, string Nome, decimal SaldoInicial, bool Ativa, string? Banco, decimal Limite, decimal SaldoAtual);
public record ContaAtivaDto(Guid Id, bool Ativa);
public record SaldoAtualDto(decimal SaldoAtual);
public record SaldosDaTransferenciaDto(decimal SaldoOrigem, decimal SaldoDestino);

// Uma movimentação da conta: valor com sinal (entrada +, saída −, ajuste = diferença gravada). Origem: "ajuste" (entrada/saída manual, ajuste de saldo, ponta de transferência),
// "lancamento" (despesa/receita paga na conta, inclusive os juros da fatura) ou "fatura" (pagamento da fatura de cartão ou pagamento antecipado). Data: dia do pagamento ou do ajuste.
public record MovimentacaoDaContaDto(Guid Id, DateTime Data, string Tipo, decimal Valor, string? Descricao, bool Transferencia, string Origem);
// Total e totais de entradas/saídas valem para o filtro inteiro (não só para a página); saídas vêm em módulo
public record MovimentacoesDaContaDto(int Total, List<MovimentacaoDaContaDto> Itens, decimal TotalEntradas, decimal TotalSaidas);

// Uma linha do extrato da conta já no formato final (valor com sinal); o repositório junta ajustes, lançamentos pagos, faturas pagas e antecipados
public class MovimentoDaContaLinha
{
    public Guid Id { get; init; }
    public DateTime Data { get; init; }
    public string Tipo { get; init; } = "";
    public decimal Valor { get; init; }
    public string? Descricao { get; init; }
    public bool Transferencia { get; init; }
    public string Origem { get; init; } = "";
}

// O que o repositório devolve: a página de movimentações mais os totais do filtro inteiro
public record MovimentacoesDaContaPaginaDto(int Total, decimal TotalEntradas, decimal TotalSaidas, List<MovimentoDaContaLinha> Itens);
public record CategoriaFinanceiraDto(Guid Id, string Nome, string Tipo, string? Icone);
public record MensagemDto(string Mensagem);
