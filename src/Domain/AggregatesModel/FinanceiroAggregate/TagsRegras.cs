namespace LojaApi.Domain.Financeiro;

// Tags (opcionais) dos lançamentos: minúsculas, sem '#', sem espaços nas pontas, sem repetir, até 10 por lançamento e 30 caracteres cada.
public static class TagsRegras
{
    public const int MaxTagsPorLancamento = 10;
    public const int MaxCaracteresPorTag = 30;
    public const int MaxTagsJaUsadas = 30;

    // Normaliza o que veio: tira '#' do começo e espaços das pontas, junta espaços do meio, põe em minúscula, descarta vazias e repetidas
    // (mantendo a ordem da primeira aparição). Devolve a mensagem de erro (e lista vazia) se passar dos limites.
    public static (string? Erro, List<string> Tags) Normalizar(IEnumerable<string?>? tags)
    {
        var resultado = new List<string>();
        foreach (var bruta in tags ?? [])
        {
            if (bruta is null) continue;
            var tag = string.Join(' ', bruta.TrimStart().TrimStart('#').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
            if (tag.Length == 0 || resultado.Contains(tag)) continue;
            if (tag.Length > MaxCaracteresPorTag) return ($"Cada tag pode ter até {MaxCaracteresPorTag} caracteres.", []);
            resultado.Add(tag);
        }

        return resultado.Count > MaxTagsPorLancamento
            ? ($"Use no máximo {MaxTagsPorLancamento} tags por lançamento.", [])
            : (null, resultado);
    }
}
