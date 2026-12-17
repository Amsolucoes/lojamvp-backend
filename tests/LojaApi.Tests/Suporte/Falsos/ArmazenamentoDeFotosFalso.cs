using System.Collections.Concurrent;
using LojaApi.Application.Produtos;

namespace LojaApi.Tests.Suporte.Falsos;

// Armazenamento de fotos em memória (no lugar do Cloudflare R2): nenhuma chamada à internet.
// O teste liga/desliga a disponibilidade e pode fazer o N-ésimo envio falhar para provar a limpeza do que já subiu.
public sealed class ArmazenamentoDeFotosFalso : IArmazenamentoDeFotos
{
    public const string UrlBase = "https://fotos.teste";

    private readonly ConcurrentDictionary<string, (byte[] Conteudo, string ContentType)> _objetos = new();
    private int _envios;

    public bool Disponivel { get; set; } = true;

    // Quando > 0, o envio com este número (contando a partir de 1, desde que o teste zerou) lança erro.
    public int FalharNoEnvioNumero { get; set; }

    public IReadOnlyDictionary<string, (byte[] Conteudo, string ContentType)> Objetos => _objetos;
    public List<string> Excluidos { get; } = [];

    // Faz o apagar falhar: para todas as chaves, ou só para as listadas (simula o R2 fora do ar ou um objeto problemático)
    public bool FalharAoExcluir { get; set; }
    public HashSet<string> ChavesQueFalhamAoExcluir { get; } = [];

    // Põe um objeto direto (cenário pronto, sem passar pelo envio)
    public void Semear(string chave) => _objetos[chave] = ([1, 2, 3], "image/webp");

    public IEnumerable<string> ChavesComPrefixo(string prefixo) => _objetos.Keys.Where(k => k.StartsWith(prefixo, StringComparison.Ordinal)).OrderBy(k => k);

    public void Reiniciar() { FalharAoExcluir = false; ChavesQueFalhamAoExcluir.Clear(); FalharNoEnvioNumero = 0; Interlocked.Exchange(ref _envios, 0); Disponivel = true; }

    public async Task SalvarAsync(string chave, Stream conteudo, string contentType)
    {
        if (!Disponivel) throw new InvalidOperationException("Armazenamento de fotos não configurado.");
        if (FalharNoEnvioNumero > 0 && Interlocked.Increment(ref _envios) == FalharNoEnvioNumero)
            throw new IOException("Falha simulada no armazenamento.");

        using var memoria = new MemoryStream();
        await conteudo.CopyToAsync(memoria);
        _objetos[chave] = (memoria.ToArray(), contentType);
    }

    public Task ExcluirAsync(string chave)
    {
        if (FalharAoExcluir || ChavesQueFalhamAoExcluir.Contains(chave)) throw new IOException("Falha simulada ao apagar.");
        _objetos.TryRemove(chave, out _);
        lock (Excluidos) Excluidos.Add(chave);
        return Task.CompletedTask;
    }

    public string? UrlPublica(string? chave) => string.IsNullOrEmpty(chave) ? null : $"{UrlBase}/{chave}";
}
