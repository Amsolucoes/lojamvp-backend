using LojaApi.Domain.Financeiro;
using LojaApi.Models;
using LojaApi.Shared.Application;
using static LojaApi.Domain.Financeiro.ExtratoCartaoTransferenciaRegras;

namespace LojaApi.Application.Financeiro;

// Lista as linhas do extrato (filtro por situação, conta, importação, texto e período; paginada). Para cada linha PENDENTE da página
// calcula a sugestão (ExtratoSugestaoRegras); para as decididas mostra o lançamento ligado. Só lê: nunca decide nada.
public class ListarLinhasExtratoQueryHandler(IExtratoRepository extrato, ICartoesRepository cartoes, IFaturasRepository faturas) : IQueryHandler<ListarLinhasExtratoQuery>
{
    public const int TamanhoPadrao = 20;
    public const int TamanhoMaximo = 100;

    public async Task<Resultado<object>> HandleAsync(ListarLinhasExtratoQuery query)
    {
        if (query.LojaId is not { } lojaId) return Resultado.Invalido("Loja não encontrada.");

        var status = string.IsNullOrWhiteSpace(query.Status) || query.Status == "todas" ? null : query.Status.Trim().ToLowerInvariant();
        if (status is not null && !ExtratoRegras.Situacoes.Contains(status)) return Resultado.Invalido("Situação inválida. Use pendente, conciliada, criada, ignorada ou todas.");
        var pagina = Math.Clamp(query.Pagina, 1, 100_000);
        var tamanho = query.Tamanho <= 0 ? TamanhoPadrao : Math.Min(query.Tamanho, TamanhoMaximo);

        var filtro = new FiltroLinhasExtrato(lojaId, status, query.ContaBancariaId, query.ImportacaoId, query.Busca, query.De, query.Ate);
        var (linhas, total) = await extrato.ListarLinhasAsync(filtro, pagina, tamanho);
        var contagem = await extrato.ContarLinhasPorSituacaoAsync(filtro with { Status = null });

        var sugestoes = await SugerirAsync(lojaId, linhas.Where(l => l.Status == ExtratoRegras.Pendente).ToList());
        var ligados = linhas.Where(l => l.LancamentoId is not null).Select(l => l.LancamentoId!.Value).Distinct().ToList();
        var lancamentos = (await extrato.ListarLancamentosPorIdsAsync(ligados, lojaId)).ToDictionary(l => l.Id);

        var faturasDasLinhas = await FaturasDasLinhasAsync(linhas);
        var transferenciasDasLinhas = await TransferenciasDasLinhasAsync(lojaId, linhas);

        var itens = linhas.Select(l => new LinhaExtratoDto(l.Id, l.ImportacaoId, l.ContaBancariaId, l.Data, l.Valor, l.Descricao, l.Tipo, l.Status, l.Decisao,
            l.LancamentoId, l.LancamentoId is { } id && lancamentos.TryGetValue(id, out var lanc) ? ResumoDoLancamento(lanc) : null,
            sugestoes.GetValueOrDefault(l.Id), l.DecididoEm, l.DecididoPorNome,
            faturasDasLinhas.GetValueOrDefault(l.Id), transferenciasDasLinhas.GetValueOrDefault(l.Id))).ToList();

        return Resultado.Ok(new
        {
            itens,
            total,
            pagina,
            tamanho,
            totaisPorSituacao = ExtratoRegras.Situacoes.ToDictionary(s => s, s => contagem.GetValueOrDefault(s)),
        });
    }

    internal static LancamentoDoExtratoDto ResumoDoLancamento(LancamentoFinanceiro l) =>
        new(l.Id, l.Tipo, l.Status, l.Descricao, l.Valor, l.Vencimento, l.ContaBancariaId, l.ContaBancaria?.Nome);

    private async Task<Dictionary<Guid, SugestaoExtratoDto>> SugerirAsync(Guid lojaId, List<ExtratoLinha> pendentes)
    {
        var resultado = new Dictionary<Guid, SugestaoExtratoDto>();
        if (pendentes.Count == 0) return resultado;

        var folga = ExtratoSugestaoRegras.JanelaDeDias + 1;
        var de = pendentes.Min(l => l.Data).Date.AddDays(-folga);
        var ate = pendentes.Max(l => l.Data).Date.AddDays(folga);
        var lancamentos = await extrato.ListarLancamentosParaSugestaoAsync(lojaId, de, ate);

        // Um pago que já está ligado a outra linha do extrato não conta como "já lançado" de novo
        var ligados = await extrato.ListarLancamentosJaLigadosAsync(lancamentos.Where(l => l.Status == "pago").Select(l => l.Id).ToList(), lojaId, null);
        var candidatos = lancamentos.Where(l => !ligados.Contains(l.Id))
            .Select(l => new LancamentoCandidato(l.Id, l.LojaId, l.Tipo, l.Status, l.Descricao, l.Valor, l.Vencimento, l.ContaBancariaId, l.PagoEm, l.NaoAfetaSaldo, l.CartaoOrigemId is not null))
            .ToList();
        var porId = lancamentos.ToDictionary(l => l.Id);

        var cartoesAtivos = (await cartoes.ListarAtivosAsync(lojaId)).Select(c => new CartaoParaSugerir(c.Id, c.Nome)).ToList();
        var contas = pendentes.Select(l => l.ContaBancariaId).Distinct().ToList();
        var ajustes = (await extrato.ListarAjustesDeTransferenciaAsync(lojaId, contas, de, ate)).Where(a => a.TransferenciaGrupoId is not null).ToList();
        var ladosLigados = await extrato.ListarLadosDeTransferenciaLigadosAsync(ajustes.Select(a => a.TransferenciaGrupoId!.Value).Distinct().ToList(), lojaId, null);
        var candidatosDeTransferencia = ajustes.Select(a => new AjusteCandidato(a.Id, a.TransferenciaGrupoId!.Value, a.LojaId, a.ContaBancariaId, a.Tipo, a.Valor, a.CriadoEm, a.Observacao)).ToList();

        CandidatoExtratoDto Dto(CandidatoSugerido c) => new(c.LancamentoId, porId[c.LancamentoId].Descricao, porId[c.LancamentoId].Valor, porId[c.LancamentoId].Vencimento, c.Pontos, c.Motivo, c.ValorDiferente);

        foreach (var linha in pendentes)
        {
            var s = ExtratoSugestaoRegras.Sugerir(new LinhaParaSugerir(linha.LojaId, linha.ContaBancariaId, linha.Data, linha.Valor, linha.Descricao), candidatos);
            var cartao = CartaoSugerido(linha.Descricao, linha.Valor, cartoesAtivos);
            var transferencia = TransferenciaJaRegistrada(new LinhaParaSugerir(linha.LojaId, linha.ContaBancariaId, linha.Data, linha.Valor, linha.Descricao), candidatosDeTransferencia, ladosLigados);

            // Linha que parece pagar um cartão (pelo nome dele no extrato) não ganha candidatos: o usuário liga à fatura
            var dica = s.Dica ?? (cartao is null ? null : ExtratoSugestaoRegras.DicaFaturaCartao);
            var textoDica = cartao is not null && s.Dica is null ? $"Parece pagamento do cartão {cartao.Nome}" : s.Dica is null ? null : ExtratoSugestaoRegras.TextoDaDica(s.Dica);
            resultado[linha.Id] = new SugestaoExtratoDto(cartao is null ? s.Candidatos.Select(Dto).ToList() : [], s.JaLancado is null ? null : Dto(s.JaLancado),
                dica, textoDica, cartao is null && s.Ambigua, cartao?.Id, cartao?.Nome,
                transferencia is null ? null : new TransferenciaExistenteDto(transferencia.GrupoId, transferencia.Valor, transferencia.Data, transferencia.Observacao));
        }
        return resultado;
    }

    private async Task<Dictionary<Guid, FaturaDaLinhaDto>> FaturasDasLinhasAsync(List<ExtratoLinha> linhas)
    {
        var comFatura = linhas.Where(l => l.FaturaCartaoId is not null).ToList();
        var resultado = new Dictionary<Guid, FaturaDaLinhaDto>();
        if (comFatura.Count == 0) return resultado;
        var porId = (await faturas.ListarFaturasPorIdsAsync(comFatura.Select(l => l.FaturaCartaoId!.Value).Distinct().ToList())).ToDictionary(f => f.Id);
        var nomes = await faturas.ObterCartoesPorIdsAsync(porId.Values.Select(f => f.CartaoCreditoId).Distinct().ToList());
        foreach (var l in comFatura)
            if (porId.TryGetValue(l.FaturaCartaoId!.Value, out var f))
                resultado[l.Id] = new FaturaDaLinhaDto(f.Id, nomes.TryGetValue(f.CartaoCreditoId, out var c) ? c.Nome : "Cartão", f.MesReferencia.Year, f.MesReferencia.Month, f.Status, l.AntecipadoId is not null);
        return resultado;
    }

    private async Task<Dictionary<Guid, TransferenciaDaLinhaDto>> TransferenciasDasLinhasAsync(Guid lojaId, List<ExtratoLinha> linhas)
    {
        var resultado = new Dictionary<Guid, TransferenciaDaLinhaDto>();
        foreach (var l in linhas.Where(l => l.TransferenciaGrupoId is not null))
        {
            var ajustes = await extrato.ListarAjustesDoGrupoAsync(l.TransferenciaGrupoId!.Value, lojaId);
            var outra = ajustes.FirstOrDefault(a => a.ContaBancariaId != l.ContaBancariaId);
            resultado[l.Id] = new TransferenciaDaLinhaDto(l.TransferenciaGrupoId.Value, outra?.ContaBancaria?.Nome, Math.Abs(l.Valor));
        }
        return resultado;
    }
}
