using LojaApi.Domain.Financeiro;
using LojaApi.Models;

namespace LojaApi.Application.Financeiro;

public static class CategoriasApoio
{
    // Usa a categoria que a loja já tenha com esse nome (do mesmo tipo, ou "ambos"), reativando se estiver inativa; se não houver, cria
    public static async Task<CategoriaFinanceira> ObterOuCriarAsync(IFinanceiroRepository financeiro, Guid lojaId, string nomeDaCategoria, string tipo, string icone)
    {
        var nome = FinanceiroRegras.NormalizarNomeCategoria(nomeDaCategoria);
        var existente = (await financeiro.ListarCategoriasDaLojaAsync(lojaId))
            .FirstOrDefault(c => FinanceiroRegras.CategoriaEquivalente(c.Nome, c.Tipo, nome, tipo));
        if (existente is not null)
        {
            if (existente.Ativa) return existente;
            var reativada = await financeiro.ObterCategoriaAsync(existente.Id, lojaId);
            if (reativada is not null)
            {
                reativada.Ativa = true;
                return reativada;
            }
        }

        var nova = new CategoriaFinanceira { LojaId = lojaId, Nome = nomeDaCategoria, Tipo = tipo, Icone = icone };
        financeiro.Adicionar(nova);
        return nova;
    }
}
