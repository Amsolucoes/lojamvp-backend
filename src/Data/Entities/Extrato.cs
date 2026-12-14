using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace LojaApi.Models;

// ── Conciliação bancária: uma importação de extrato OFX ────────────────
// Guardamos só o resumo (nome, hash e contagens); o arquivo em si não é guardado.
public class ExtratoImportacao
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LojaId { get; set; }

    public Guid ContaBancariaId { get; set; }
    public ContaBancaria? ContaBancaria { get; set; }

    [Required, MaxLength(200)]
    public string NomeArquivo { get; set; } = "";

    // SHA-256 do arquivo, só para avisar "este arquivo já foi importado"
    [Required, MaxLength(64)]
    public string HashSha256 { get; set; } = "";

    public DateTime? PeriodoInicio { get; set; }
    public DateTime? PeriodoFim { get; set; }

    public int QtdLinhas { get; set; }
    public int QtdNovas { get; set; }
    public int QtdDuplicadas { get; set; }

    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;

    public Guid? UsuarioId { get; set; }

    [MaxLength(120)]
    public string? UsuarioNome { get; set; }
}

// ── Uma linha (movimentação) do extrato, esperando o usuário decidir ───
public class ExtratoLinha
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LojaId { get; set; }

    public Guid ContaBancariaId { get; set; }

    public Guid ImportacaoId { get; set; }
    public ExtratoImportacao? Importacao { get; set; }

    // Chave para não duplicar (FITID do banco ou uma chave derivada estável); única por loja + conta
    [Required, MaxLength(160)]
    public string FitId { get; set; } = "";

    // Só o dia, ao meio-dia (UTC), como o resto do sistema
    public DateTime Data { get; set; }

    // Com sinal: negativo = saída, positivo = entrada
    [Column(TypeName = "decimal(12,2)")]
    public decimal Valor { get; set; }

    [MaxLength(200)]
    public string Descricao { get; set; } = "";

    [MaxLength(20)]
    public string Tipo { get; set; } = ""; // TRNTYPE do banco (DEBIT, CREDIT, PIX...)

    [MaxLength(20)]
    public string Status { get; set; } = "pendente"; // pendente | conciliada | criada | ignorada

    // Como foi decidida: pagou | ja_lancado | criou | ignorou
    [MaxLength(20)]
    public string? Decisao { get; set; }

    // Lançamento que foi pago/recebido, ligado ("já lançado") ou criado por esta linha
    public Guid? LancamentoId { get; set; }

    // Para desfazer: onde o lançamento estava antes, e como ficou depois da decisão (se mudou, não dá para desfazer sem perder a alteração)
    public Guid? ContaAnteriorId { get; set; }

    [Column(TypeName = "decimal(12,2)")]
    public decimal? LancamentoValor { get; set; }

    [MaxLength(150)]
    public string? LancamentoDescricao { get; set; }

    public Guid? LancamentoCategoriaId { get; set; }

    // O dia em que o lançamento ficou pago/vencido. Normalmente é o dia da linha, mas o usuário pode ter informado outro (o banco pode lançar no dia útil seguinte)
    public DateTime? LancamentoData { get; set; }

    // Pagamento de fatura de cartão (decisão "fatura"): a fatura, o adiantamento (se foi antecipação) e como a fatura ficou, para o "desfazer" saber se mexeram depois
    public Guid? FaturaCartaoId { get; set; }
    public Guid? AntecipadoId { get; set; }

    [MaxLength(20)]
    public string? FaturaStatus { get; set; }

    [Column(TypeName = "decimal(12,2)")]
    public decimal? FaturaValorPago { get; set; }

    // Transferência entre contas da loja (decisão "transferiu" ou "ja_registrada"): o grupo dos dois ajustes (saída e entrada)
    public Guid? TransferenciaGrupoId { get; set; }

    public DateTime? DecididoEm { get; set; }
    public Guid? DecididoPorId { get; set; }

    [MaxLength(120)]
    public string? DecididoPorNome { get; set; }

    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
}
