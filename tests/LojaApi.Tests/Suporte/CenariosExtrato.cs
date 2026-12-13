using System.Text;
using LojaApi.Models;
using Microsoft.EntityFrameworkCore;
using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Suporte;

// Ajudantes dos testes da conciliação bancária (extrato OFX).
public static class CenariosExtrato
{
    public const string RotaExtrato = "/api/financeiro/extrato";

    // Um OFX SGML mínimo com as movimentações dadas: (FITID, AAAAMMDD, valor, descrição). FITID nulo = banco que não manda.
    public static byte[] Ofx(params (string? Fit, string Data, decimal Valor, string Memo)[] linhas)
    {
        var sb = new StringBuilder("OFXHEADER:100\nDATA:OFXSGML\nCHARSET:NONE\n\n<OFX><BANKMSGSRSV1><STMTTRNRS><STMTRS><CURDEF>BRL<BANKTRANLIST>");
        foreach (var (fit, data, valor, memo) in linhas)
            sb.Append($"<STMTTRN><TRNTYPE>{(valor < 0 ? "DEBIT" : "CREDIT")}<DTPOSTED>{data}<TRNAMT>{valor.ToString(System.Globalization.CultureInfo.InvariantCulture)}{(fit is null ? "" : $"<FITID>{fit}")}<MEMO>{memo}</STMTTRN>");
        sb.Append("</BANKTRANLIST></STMTRS></STMTTRNRS></BANKMSGSRSV1></OFX>");
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    public static Task<Resposta> ImportarExtratoAsync(this LojaTeste loja, Guid contaId, byte[] ofx, string nome = "extrato.ofx") =>
        loja.Painel.PostArquivoBytes($"{RotaExtrato}/importar", "arquivo", nome, ofx, ("contaBancariaId", contaId.ToString()));

    public static async Task<Resposta> ImportarOkAsync(this LojaTeste loja, Guid contaId, byte[] ofx, string nome = "extrato.ofx")
    {
        var r = await loja.ImportarExtratoAsync(contaId, ofx, nome);
        r.DeveSerSucesso();
        return r;
    }

    public static async Task<List<JsonElement>> LinhasDoExtratoAsync(this LojaTeste ou, string? status = null, string? extra = null, ClienteApi? como = null)
    {
        var r = await (como ?? ou.Painel).Get($"{RotaExtrato}/linhas?tamanho=100" + (status is null ? "" : $"&status={status}") + (extra is null ? "" : $"&{extra}"));
        r.DeveSerSucesso();
        return r.Json.GetProperty("itens").EnumerateArray().ToList();
    }

    public static async Task<JsonElement> LinhaPorDescricaoAsync(this LojaTeste loja, string trecho, string? status = null) =>
        (await loja.LinhasDoExtratoAsync(status)).Single(l => l.GetProperty("descricao").GetString()!.Contains(trecho));

    public static async Task<decimal> SaldoDaContaAsync(this LojaTeste loja, Guid contaId)
    {
        var r = await loja.Painel.Get($"{Rota}/contas");
        r.DeveSerSucesso();
        return r.Json.EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == contaId).GetProperty("saldoAtual").GetDecimal();
    }

    public static Task<LancamentoFinanceiro> LancamentoFinanceiroNoBancoAsync(this ApiFixture api, Guid id) =>
        api.NoBancoAsync(db => db.LancamentosFinanceiros.AsNoTracking().FirstAsync(l => l.Id == id));

    public static Task<List<ExtratoLinha>> LinhasDoExtratoNoBancoAsync(this ApiFixture api, Guid lojaId) =>
        api.NoBancoAsync(db => db.ExtratoLinhas.AsNoTracking().Where(l => l.LojaId == lojaId).OrderBy(l => l.Data).ThenBy(l => l.Descricao).ToListAsync());

    public static async Task<Guid> CategoriaNoBancoAsync(this ApiFixture api, Guid lojaId, string nome, string tipo = "ambos") =>
        await api.NoBancoAsync(async db =>
        {
            var c = new CategoriaFinanceira { LojaId = lojaId, Nome = nome, Tipo = tipo };
            db.CategoriasFinanceiras.Add(c);
            await db.SaveChangesAsync();
            return c.Id;
        });

    public static Task<Resposta> Conciliar(this LojaTeste loja, Guid linhaId, Guid lancamentoId, ClienteApi? como = null) =>
        (como ?? loja.Painel).Post($"{RotaExtrato}/linhas/{linhaId}/conciliar", new { lancamentoId });
}
