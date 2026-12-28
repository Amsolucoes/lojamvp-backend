namespace LojaApi.Domain.Chacara;

// O que o dono vê da avaliação da chácara dentro da reserva (o JSON é { nota, comentario, criadoEm, ocultaNoSite })
public record AvaliacaoDaReserva(int Nota, string? Comentario, DateTime CriadoEm, bool OcultaNoSite);
