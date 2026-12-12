using System.Text.RegularExpressions;
using Sentry;

namespace LojaApi.Observabilidade;

// Regras puras do que o Sentry recebe: descarta ruído e remove dado sensível ANTES de sair do servidor.
public static partial class FiltroSentry
{
    public const string CategoriaRequisicoes = "LojaApi.Requisicoes";
    public const string Mascara = "[Filtrado]";

    [GeneratedRegex(@"senha|password|passwd|token|secret|segredo|cpf|cnpj|e-?mail|authorization|cookie|api-?key|chave|telefone|celular|cartao|cart[aã]o", RegexOptions.IgnoreCase)]
    private static partial Regex ChaveSensivel();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}")]
    private static partial Regex Email();

    [GeneratedRegex(@"\b\d{3}\.?\d{3}\.?\d{3}-?\d{2}\b|\b\d{2}\.?\d{3}\.?\d{3}/?\d{4}-?\d{2}\b")]
    private static partial Regex CpfOuCnpj();

    private static string? Limpar(string? texto) =>
        texto is null ? null : CpfOuCnpj().Replace(Email().Replace(texto, Mascara), Mascara);

    public static SentryEvent? Processar(SentryEvent evento, SentryHint hint)
    {
        // Ruído: cliente desistiu, requisição malformada (vira 400) e a linha de "requisição concluída" (o erro real já é enviado pela exceção).
        if (TemNaCadeia(evento.Exception, e => e is OperationCanceledException or BadHttpRequestException)) return null;
        if (evento.Logger == CategoriaRequisicoes) return null;

        foreach (var chave in evento.Request.Headers.Keys.Where(k => ChaveSensivel().IsMatch(k)).ToList())
            evento.Request.Headers.Remove(chave);
        evento.Request.Cookies = null;
        evento.Request.Data = null;           // nunca o corpo da requisição
        evento.Request.QueryString = null;    // pode conter CPF, token, busca de cliente

        // Só o id do usuário; nome, e-mail e IP ficam de fora.
        evento.User = new SentryUser { Id = evento.User.Id };

        foreach (var (chave, valor) in evento.Extra.ToList())
            evento.SetExtra(chave, ChaveSensivel().IsMatch(chave) ? Mascara : valor is string texto ? Limpar(texto) : valor);

        // Mensagens de log antigas do app podem trazer e-mail/CPF no texto: mascara aqui, na saída.
        if (evento.Message is { } mensagem)
        {
            mensagem.Message = Limpar(mensagem.Message);
            mensagem.Formatted = Limpar(mensagem.Formatted);
        }
        if (evento.SentryExceptions is { } excecoes)
            foreach (var e in excecoes) e.Value = Limpar(e.Value);

        return evento;
    }

    public static Breadcrumb? ProcessarBreadcrumb(Breadcrumb b, SentryHint hint) =>
        new(Limpar(b.Message), b.Type, b.Data?.ToDictionary(p => p.Key, p => p.Key == "url" ? SemQuery(p.Value) : Limpar(p.Value)!), b.Category, b.Level);

    // Transações de performance também saem limpas: sem query/headers/corpo e com a URL dos spans sem query string.
    public static SentryTransaction? ProcessarTransacao(SentryTransaction t, SentryHint hint)
    {
        LimparRequest(t.Request);
        t.User = new SentryUser { Id = t.User.Id };
        foreach (var span in t.Spans)
            if (span.Description is { } d) span.Description = LimparDescricaoDeSpan(d);
        return t;
    }

    public static string LimparDescricaoDeSpan(string d) => Limpar(SemQueryNoTexto(d))!;

    private static string SemQuery(string url) => url.Split('#')[0].Split('?')[0];
    private static string SemQueryNoTexto(string t) => QueryNoTexto().Replace(t, "");

    [GeneratedRegex(@"\?\S*")]
    private static partial Regex QueryNoTexto();

    private static void LimparRequest(SentryRequest req)
    {
        foreach (var chave in req.Headers.Keys.Where(k => ChaveSensivel().IsMatch(k)).ToList()) req.Headers.Remove(chave);
        req.Headers.Clear();
        req.Cookies = null;
        req.Data = null;
        req.QueryString = null;
    }

    // Health check não gera transação de performance; o resto usa a taxa configurada.
    public static double TaxaDeAmostragem(string nomeDaTransacao, double taxaPadrao) =>
        nomeDaTransacao.Contains("/health", StringComparison.OrdinalIgnoreCase) ? 0.0 : taxaPadrao;

    private static bool TemNaCadeia(Exception? ex, Func<Exception, bool> teste)
    {
        for (var atual = ex; atual is not null; atual = atual.InnerException)
        {
            if (teste(atual)) return true;
            if (atual is AggregateException agregada && agregada.InnerExceptions.Any(i => TemNaCadeia(i, teste))) return true;
        }
        return false;
    }
}
