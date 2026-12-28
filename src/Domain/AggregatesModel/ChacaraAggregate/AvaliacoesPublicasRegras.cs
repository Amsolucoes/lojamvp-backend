namespace LojaApi.Domain.Chacara;

// Regras puras das avaliações mostradas no site público da chácara (sem banco).
public static class AvaliacoesPublicasRegras
{
    public const string NomePadrao = "Cliente";
    public const int PorPaginaPadrao = 20;
    public const int PorPaginaMaximo = 20;

    // Privacidade: só o primeiro nome e a inicial do último sobrenome com ponto ("Maria Souza" -> "Maria S.").
    // Nome único fica como está; vazio vira "Cliente".
    public static string NomePublico(string? nome)
    {
        var partes = (nome ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return partes.Length switch
        {
            0 => NomePadrao,
            1 => partes[0],
            _ => $"{partes[0]} {char.ToUpperInvariant(partes[^1][0])}.",
        };
    }

    // Média das notas com 1 casa (meio sobe); sem avaliações é nula
    public static decimal? Media(int somaDasNotas, int total) =>
        total <= 0 ? null : Math.Round((decimal)somaDasNotas / total, 1, MidpointRounding.AwayFromZero);

    // Página (a partir de 1) e tamanho (1 a 20); fora disso volta ao padrão ou ao limite
    public static (int Pagina, int PorPagina) Paginar(int pagina, int porPagina) =>
        (pagina < 1 ? 1 : pagina, porPagina < 1 ? PorPaginaPadrao : Math.Min(porPagina, PorPaginaMaximo));
}
