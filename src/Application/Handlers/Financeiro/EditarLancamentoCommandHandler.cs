using LojaApi.Domain.Financeiro;
using LojaApi.Shared.Application;

namespace LojaApi.Application.Financeiro;

// Edita um lançamento. Modo "todas": toda a série (fixo: modelo e meses futuros; parcelado: as parcelas pendentes).
// Modo "futuras": este e os seguintes ainda pendentes (os anteriores ficam como estão). Qualquer outro modo: só este lançamento.
public class EditarLancamentoCommandHandler(ILancamentosRepository repositorio, IGeradorDeLancamentosFixos fixos) : ICommandHandler<EditarLancamentoCommand>
{
    public async Task<Resultado<object>> HandleAsync(EditarLancamentoCommand command)
    {
        var (lojaIdOuNulo, id, modo, req) = command;
        if (lojaIdOuNulo is not { } lojaId) return Resultado.NaoEncontrado();
        var lanc = await repositorio.ObterAsync(id, lojaId);
        if (lanc is null) return Resultado.NaoEncontrado();

        // A forma de pagamento vale só para esta linha (nunca se propaga às outras parcelas/ocorrências) e só se ela está paga
        if (!LancamentosRegras.TentarDecidirFormaAoEditar(req.FormaPagamento, lanc.Status, lanc.FormaPagamento, out var formaFinal))
            return Resultado.Invalido(LancamentosRegras.MensagemFormaPagamentoInvalida);

        // Tags: ausente = não mexe; [] = limpa; valor = grava normalizado. Valem para a linha editada e para as que a edição em lote atinge.
        var (erroTags, tagsNormalizadas) = TagsRegras.Normalizar(req.Tags);
        if (erroTags != null) return Resultado.Invalido(erroTags);
        var tags = req.Tags is null ? null : tagsNormalizadas;

        lanc.FormaPagamento = formaFinal;   // nenhum modo abaixo mexe na forma: as pendentes que recebem a edição em lote não têm forma
        if (tags is not null) lanc.Tags = [.. tags];   // a linha editada sempre recebe as tags, esteja paga ou não

        var novoVencimento = LancamentosRegras.AoMeioDia(req.Vencimento);
        var novoDia = novoVencimento.Day;

        if (modo == "todas" && lanc.Modo == "fixa" && lanc.LancamentoFixoId.HasValue)
        {
            var fixo = await repositorio.ObterFixoAsync(lanc.LancamentoFixoId.Value, lojaId);
            if (fixo is null) return Resultado.NaoEncontrado();

            LancamentosApoio.AplicarEdicaoNoFixo(fixo, req, novoDia, tags);

            await fixos.LimparFuturosAsync(fixo.Id);
            await repositorio.SalvarAsync();

            await fixos.GerarLoteAsync(fixo, LancamentosApoio.MesAtual());
        }
        else if (modo == "futuras" && lanc.Modo == "fixa" && lanc.LancamentoFixoId.HasValue)
        {
            var fixo = await repositorio.ObterFixoAsync(lanc.LancamentoFixoId.Value, lojaId);
            if (fixo is null) return Resultado.NaoEncontrado();

            var corte = LancamentosRegras.PrimeiroDiaDoMes(lanc.Vencimento);
            var daquiPraFrente = await repositorio.ListarPendentesDoFixoAsync(fixo.Id, lojaId, corte);
            foreach (var p in daquiPraFrente) LancamentosApoio.AplicarEdicaoNaOcorrencia(p, req, novoDia, tags);

            LancamentosApoio.AplicarEdicaoNoFixo(fixo, req, novoDia, tags);
        }
        else if (modo == "futuras" && lanc.Modo == "parcelada" && lanc.GrupoParcelamentoId.HasValue)
        {
            var corte = LancamentosRegras.PrimeiroDiaDoMes(lanc.Vencimento);
            var daquiPraFrente = await repositorio.ListarPendentesDoGrupoAsync(lanc.GrupoParcelamentoId.Value, lojaId, corte);
            foreach (var p in daquiPraFrente) LancamentosApoio.AplicarEdicaoNaOcorrencia(p, req, novoDia, tags);
        }
        else if (modo == "todas" && lanc.Modo == "parcelada" && lanc.GrupoParcelamentoId.HasValue)
        {
            var pendentes = await repositorio.ListarPendentesDoGrupoAsync(lanc.GrupoParcelamentoId.Value, lojaId, null);
            foreach (var p in pendentes) LancamentosApoio.AplicarEdicaoNaOcorrencia(p, req, novoDia, tags);
        }
        else
        {
            lanc.Descricao = req.Descricao.Trim();
            lanc.CategoriaId = req.CategoriaId;
            lanc.ContaBancariaId = req.ContaBancariaId;
            lanc.Valor = req.Valor;
            lanc.Observacao = req.Observacao;
            lanc.Vencimento = novoVencimento;
            // Conta já paga: a data editada é a do pagamento (é o que Movimentos e extrato mostram). Se continua no mesmo dia, mantém a hora. Pendente não ganha PagoEm.
            if (lanc.Status == "pago" && lanc.PagoEm?.Date != novoVencimento.Date) lanc.PagoEm = novoVencimento;
        }

        await repositorio.SalvarAsync();
        return Resultado.Ok(new { mensagem = "Lançamento atualizado." });
    }
}
