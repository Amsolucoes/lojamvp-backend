using LojaApi.Domain.Financeiro;
using LojaApi.Models;
using LojaApi.Shared.Application;
using Microsoft.EntityFrameworkCore;

namespace LojaApi.Application.Financeiro;

// Importa um extrato (OFX, CSV ou Excel .xlsx) para uma conta bancária: lê o arquivo (ExtratoArquivoParser) e grava as movimentações NOVAS como linhas "pendente".
// Não altera lançamento, saldo nem nada do Financeiro: só o usuário decide depois (conciliar, criar, ignorar...).
// Reimportar o mesmo arquivo ou um período que se sobrepõe não duplica: a chave da linha (FITID ou derivada) é única por loja e conta.
// Não guardamos o arquivo nem registramos o conteúdo (descrições, valores): só as linhas no banco e contagens.
public class ImportarExtratoCommandHandler(IExtratoRepository extrato, IFinanceiroRepository financeiro) : ICommandHandler<ImportarExtratoCommand>
{
    public async Task<Resultado<object>> HandleAsync(ImportarExtratoCommand command)
    {
        var (lojaIdOuNulo, contaId, nomeArquivo, bytes, usuarioId, usuarioNome) = command;
        if (lojaIdOuNulo is not { } lojaId) return Resultado.Invalido("Loja não encontrada.");

        var conta = await financeiro.ObterContaAsync(contaId, lojaId);
        if (conta is null) return Resultado.Invalido("Escolha a conta bancária do extrato.");

        if (!ExtratoArquivoParser.TentarLer(bytes, out var ofx, out var erro)) return Resultado.Invalido(erro!);

        var hash = ExtratoRegras.HashDoArquivo(bytes);
        var arquivoJaImportado = await extrato.ArquivoJaImportadoAsync(lojaId, conta.Id, hash);

        var chaves = ExtratoRegras.ChavesDasTransacoes(ofx!.Transacoes);
        var existentes = await extrato.ListarChavesExistentesAsync(lojaId, conta.Id, chaves);

        var importacao = new ExtratoImportacao
        {
            LojaId = lojaId,
            ContaBancariaId = conta.Id,
            NomeArquivo = ExtratoRegras.Truncar(NomeSeguro(nomeArquivo), 200),
            HashSha256 = hash,
            PeriodoInicio = ofx.Inicio ?? ofx.Transacoes.Min(t => t.Data),
            PeriodoFim = ofx.Fim ?? ofx.Transacoes.Max(t => t.Data),
            QtdLinhas = ofx.Transacoes.Count,
            UsuarioId = usuarioId,
            UsuarioNome = usuarioNome is null ? null : ExtratoRegras.Truncar(usuarioNome, 120),
        };

        var novas = new List<ExtratoLinha>();
        for (var i = 0; i < ofx.Transacoes.Count; i++)
        {
            if (existentes.Contains(chaves[i])) continue;
            var t = ofx.Transacoes[i];
            novas.Add(new ExtratoLinha
            {
                LojaId = lojaId,
                ContaBancariaId = conta.Id,
                ImportacaoId = importacao.Id,
                FitId = chaves[i],
                Data = t.Data,
                Valor = t.Valor,
                Descricao = ExtratoRegras.Truncar(t.Descricao, ExtratoRegras.MaxDescricao),
                Tipo = ExtratoRegras.Truncar(t.Tipo, 20),
                Status = ExtratoRegras.Pendente,
            });
        }
        importacao.QtdNovas = novas.Count;
        importacao.QtdDuplicadas = ofx.Transacoes.Count - novas.Count;

        extrato.Adicionar(importacao);
        extrato.Adicionar(novas);
        try { await extrato.SalvarAsync(); }
        catch (DbUpdateException)
        {
            // Duas importações do mesmo extrato ao mesmo tempo: o índice único segurou a segunda
            return Resultado.Conflito("Este extrato está sendo importado agora por outra tela. Aguarde um instante e confira a lista.");
        }

        return Resultado.Ok(new ResultadoImportacaoExtratoDto(importacao.Id, importacao.NomeArquivo, importacao.PeriodoInicio, importacao.PeriodoFim,
            importacao.QtdLinhas, importacao.QtdNovas, importacao.QtdDuplicadas, arquivoJaImportado, ofx.SaldoFinal, ofx.DataSaldoFinal));
    }

    // Só o nome do arquivo (sem pasta), sem caracteres de controle
    private static string NomeSeguro(string? nome)
    {
        var n = Path.GetFileName((nome ?? "").Replace('\\', '/'));
        n = new string(n.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return n.Length == 0 ? "extrato.ofx" : n;
    }
}
