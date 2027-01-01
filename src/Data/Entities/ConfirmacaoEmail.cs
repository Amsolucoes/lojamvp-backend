using System.ComponentModel.DataAnnotations;

namespace LojaApi.Models;

// Pedido de confirmação de e-mail de um usuário (cadastro ou troca de e-mail): guarda só o SHA-256 do token que foi no link, nunca o token.
// Vale 24 horas e uma vez só; gerar um novo pedido invalida os anteriores do usuário.
public class ConfirmacaoEmail
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UsuarioId { get; set; }
    public Usuario? Usuario { get; set; }

    // SHA-256 do token em hexadecimal (64 caracteres)
    [Required, MaxLength(64)]
    public string TokenHash { get; set; } = "";

    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
    public DateTime ExpiraEm { get; set; }
    public DateTime? UsadoEm { get; set; }
    public DateTime? InvalidadoEm { get; set; }

    // Origem do pedido (IP), só para limitar reenvios
    [MaxLength(45)]
    public string? Ip { get; set; }
}
