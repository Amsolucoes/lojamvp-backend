using LojaApi.Application.Financeiro;
using LojaApi.Data;
using LojaApi.Domain.Financeiro;
using LojaApi.Models;
using Microsoft.EntityFrameworkCore;

namespace LojaApi.Infrastructure.Financeiro;

// Implementação (EF Core) do acesso aos dados da conciliação bancária. Toda consulta filtra por LojaId.
public class ExtratoRepository(AppDbContext db) : IExtratoRepository
{
    // ── Importação ──

    public Task<bool> ArquivoJaImportadoAsync(Guid lojaId, Guid contaId, string hash) =>
        db.ExtratoImportacoes.AnyAsync(i => i.LojaId == lojaId && i.ContaBancariaId == contaId && i.HashSha256 == hash);

    public async Task<HashSet<string>> ListarChavesExistentesAsync(Guid lojaId, Guid contaId, IReadOnlyCollection<string> chaves)
    {
        var lista = chaves.Distinct().ToList();
        var achadas = await db.ExtratoLinhas.AsNoTracking()
            .Where(l => l.LojaId == lojaId && l.ContaBancariaId == contaId && lista.Contains(l.FitId))
            .Select(l => l.FitId).ToListAsync();
        return achadas.ToHashSet(StringComparer.Ordinal);
    }

    public void Adicionar(ExtratoImportacao importacao) => db.ExtratoImportacoes.Add(importacao);
    public void Adicionar(IEnumerable<ExtratoLinha> linhas) => db.ExtratoLinhas.AddRange(linhas);

    public Task<List<ExtratoImportacao>> ListarImportacoesAsync(Guid lojaId, Guid? contaId, int maximo) =>
        db.ExtratoImportacoes.AsNoTracking()
            .Where(i => i.LojaId == lojaId && (contaId == null || i.ContaBancariaId == contaId))
            .OrderByDescending(i => i.CriadoEm).Take(maximo).ToListAsync();

    // ── Linhas ──

    public Task<ExtratoLinha?> ObterLinhaAsync(Guid id, Guid lojaId) =>
        db.ExtratoLinhas.FirstOrDefaultAsync(l => l.Id == id && l.LojaId == lojaId);

    public Task<List<ExtratoLinha>> ListarLinhasPorIdsAsync(IReadOnlyCollection<Guid> ids, Guid lojaId)
    {
        var lista = ids.ToList();
        return db.ExtratoLinhas.Where(l => lista.Contains(l.Id) && l.LojaId == lojaId).ToListAsync();
    }

    public async Task<(List<ExtratoLinha> Itens, int Total)> ListarLinhasAsync(FiltroLinhasExtrato filtro, int pagina, int tamanho)
    {
        var q = Filtrar(db.ExtratoLinhas.AsNoTracking(), filtro);
        var total = await q.CountAsync();
        var itens = await q.OrderByDescending(l => l.Data).ThenBy(l => l.Descricao).ThenBy(l => l.Id)
            .Skip((pagina - 1) * tamanho).Take(tamanho).ToListAsync();
        return (itens, total);
    }

    public async Task<Dictionary<string, int>> ContarLinhasPorSituacaoAsync(FiltroLinhasExtrato filtroSemStatus)
    {
        var grupos = await Filtrar(db.ExtratoLinhas.AsNoTracking(), filtroSemStatus with { Status = null })
            .GroupBy(l => l.Status).Select(g => new { Situacao = g.Key, Qtd = g.Count() }).ToListAsync();
        return grupos.ToDictionary(g => g.Situacao, g => g.Qtd);
    }

    private static IQueryable<ExtratoLinha> Filtrar(IQueryable<ExtratoLinha> q, FiltroLinhasExtrato f)
    {
        q = q.Where(l => l.LojaId == f.LojaId);
        if (f.Status is not null) q = q.Where(l => l.Status == f.Status);
        if (f.ContaBancariaId is { } conta) q = q.Where(l => l.ContaBancariaId == conta);
        if (f.ImportacaoId is { } importacao) q = q.Where(l => l.ImportacaoId == importacao);
        if (f.De is { } de) { var inicio = DateTime.SpecifyKind(de.Date, DateTimeKind.Utc); q = q.Where(l => l.Data >= inicio); }
        if (f.Ate is { } ate) { var fim = DateTime.SpecifyKind(ate.Date.AddDays(1), DateTimeKind.Utc); q = q.Where(l => l.Data < fim); }
        if (!string.IsNullOrWhiteSpace(f.Busca))
        {
            var busca = f.Busca.Trim();
            var padrao = "%" + EscaparLike(busca) + "%";
            var ehValor = OfxParser.TentarLerValor(busca, out var valor) && valor != 0;
            q = q.Where(l => EF.Functions.ILike(l.Descricao, padrao, "\\") || (ehValor && (l.Valor == valor || l.Valor == -valor)));
        }
        return q;
    }

    private static string EscaparLike(string texto) => texto.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    // ── Lançamentos ──

    public Task<List<LancamentoFinanceiro>> ListarLancamentosParaSugestaoAsync(Guid lojaId, DateTime de, DateTime ate)
    {
        var inicio = DateTime.SpecifyKind(de.Date, DateTimeKind.Utc);
        var fim = DateTime.SpecifyKind(ate.Date.AddDays(1), DateTimeKind.Utc);
        return db.LancamentosFinanceiros.AsNoTracking()
            .Where(l => l.LojaId == lojaId && l.CartaoOrigemId == null
                && ((l.Status == "pendente" && l.Vencimento >= inicio && l.Vencimento < fim)
                    || (l.Status == "pago" && !l.NaoAfetaSaldo
                        && ((l.PagoEm != null && l.PagoEm >= inicio && l.PagoEm < fim) || (l.PagoEm == null && l.Vencimento >= inicio && l.Vencimento < fim)))))
            .ToListAsync();
    }

    public Task<List<LancamentoFinanceiro>> ListarLancamentosPorIdsAsync(IReadOnlyCollection<Guid> ids, Guid lojaId)
    {
        var lista = ids.ToList();
        return db.LancamentosFinanceiros.Include(l => l.ContaBancaria)
            .Where(l => lista.Contains(l.Id) && l.LojaId == lojaId).ToListAsync();
    }

    public Task<List<LancamentoFinanceiro>> BuscarPendentesAsync(Guid lojaId, string tipo, string? busca, DateTime? de, DateTime? ate, int maximo)
    {
        var q = db.LancamentosFinanceiros.AsNoTracking().Include(l => l.ContaBancaria)
            .Where(l => l.LojaId == lojaId && l.Tipo == tipo && l.Status == "pendente" && l.CartaoOrigemId == null);
        if (de is { } d) { var inicio = DateTime.SpecifyKind(d.Date, DateTimeKind.Utc); q = q.Where(l => l.Vencimento >= inicio); }
        if (ate is { } a) { var fim = DateTime.SpecifyKind(a.Date.AddDays(1), DateTimeKind.Utc); q = q.Where(l => l.Vencimento < fim); }
        if (!string.IsNullOrWhiteSpace(busca)) { var padrao = "%" + EscaparLike(busca.Trim()) + "%"; q = q.Where(l => EF.Functions.ILike(l.Descricao, padrao, "\\")); }
        return q.OrderBy(l => l.Vencimento).Take(maximo).ToListAsync();
    }

    public Task<List<LancamentoFinanceiro>> BuscarPagosAsync(Guid lojaId, Guid contaId, string tipo, string? busca, DateTime? de, DateTime? ate, int maximo)
    {
        var q = db.LancamentosFinanceiros.AsNoTracking().Include(l => l.ContaBancaria)
            .Where(l => l.LojaId == lojaId && l.ContaBancariaId == contaId && l.Tipo == tipo && l.Status == "pago" && !l.NaoAfetaSaldo
                && !db.ExtratoLinhas.Any(x => x.LojaId == lojaId && x.LancamentoId == l.Id));
        if (de is { } d) { var inicio = DateTime.SpecifyKind(d.Date, DateTimeKind.Utc); q = q.Where(l => (l.PagoEm ?? l.Vencimento) >= inicio); }
        if (ate is { } a) { var fim = DateTime.SpecifyKind(a.Date.AddDays(1), DateTimeKind.Utc); q = q.Where(l => (l.PagoEm ?? l.Vencimento) < fim); }
        if (!string.IsNullOrWhiteSpace(busca)) { var padrao = "%" + EscaparLike(busca.Trim()) + "%"; q = q.Where(l => EF.Functions.ILike(l.Descricao, padrao, "\\")); }
        return q.OrderByDescending(l => l.PagoEm ?? l.Vencimento).Take(maximo).ToListAsync();
    }

    public async Task<HashSet<Guid>> ListarLancamentosJaLigadosAsync(IReadOnlyCollection<Guid> lancamentoIds, Guid lojaId, Guid? excetoLinhaId)
    {
        var lista = lancamentoIds.ToList();
        var ligados = await db.ExtratoLinhas.AsNoTracking()
            .Where(l => l.LojaId == lojaId && l.LancamentoId != null && lista.Contains(l.LancamentoId.Value) && (excetoLinhaId == null || l.Id != excetoLinhaId))
            .Select(l => l.LancamentoId!.Value).ToListAsync();
        return ligados.ToHashSet();
    }

    // ── Transferências entre contas ──

    public Task<List<AjusteContaBancaria>> ListarAjustesDoGrupoAsync(Guid grupoId, Guid lojaId) =>
        db.AjustesContaBancaria.Include(a => a.ContaBancaria).Where(a => a.LojaId == lojaId && a.TransferenciaGrupoId == grupoId).ToListAsync();

    public Task<List<AjusteContaBancaria>> ListarAjustesDeTransferenciaAsync(Guid lojaId, IReadOnlyCollection<Guid> contaIds, DateTime de, DateTime ate)
    {
        var contas = contaIds.ToList();
        var inicio = DateTime.SpecifyKind(de.Date, DateTimeKind.Utc);
        var fim = DateTime.SpecifyKind(ate.Date.AddDays(1), DateTimeKind.Utc);
        return db.AjustesContaBancaria.AsNoTracking()
            .Where(a => a.LojaId == lojaId && a.TransferenciaGrupoId != null && contas.Contains(a.ContaBancariaId) && a.CriadoEm >= inicio && a.CriadoEm < fim)
            .ToListAsync();
    }

    public async Task<HashSet<(Guid GrupoId, Guid ContaId)>> ListarLadosDeTransferenciaLigadosAsync(IReadOnlyCollection<Guid> grupoIds, Guid lojaId, Guid? excetoLinhaId)
    {
        var lista = grupoIds.ToList();
        var ligados = await db.ExtratoLinhas.AsNoTracking()
            .Where(l => l.LojaId == lojaId && l.TransferenciaGrupoId != null && lista.Contains(l.TransferenciaGrupoId.Value) && (excetoLinhaId == null || l.Id != excetoLinhaId))
            .Select(l => new { Grupo = l.TransferenciaGrupoId!.Value, l.ContaBancariaId }).ToListAsync();
        return ligados.Select(x => (x.Grupo, x.ContaBancariaId)).ToHashSet();
    }

    public void Remover(IEnumerable<AjusteContaBancaria> ajustes) => db.AjustesContaBancaria.RemoveRange(ajustes);

    public Task SalvarAsync() => db.SaveChangesAsync();
}
