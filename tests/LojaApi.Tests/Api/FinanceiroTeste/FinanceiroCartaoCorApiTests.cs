using System.Text.Json;
using static LojaApi.Tests.Suporte.CenariosFinanceiro;

namespace LojaApi.Tests.Api.FinanceiroTeste;

// Cor do cartão de crédito guardada no servidor: opcional, hex "#RRGGBB" (guardada em minúsculas); ausente/nula = automática.
// No PUT: campo ausente mantém a cor, null ou "" limpa, valor válido troca, inválido = 400.
[Collection(ColecaoApi.Nome)]
public class FinanceiroCartaoCorApiTests(ApiFixture api)
{
    private const string Invalida = "Cor inválida. Use o formato #RRGGBB (ex.: #1e88e5).";

    private static object Corpo(Guid conta, string nome = "Cartão Cor", object? cor = null, bool enviarCor = true)
    {
        var d = new Dictionary<string, object?> { ["nome"] = nome, ["limite"] = 1000m, ["diaFechamento"] = 10, ["diaVencimento"] = 15, ["contaBancariaId"] = conta };
        if (enviarCor) d["cor"] = cor;
        return d;
    }

    private static async Task<JsonElement> DoCartaoAsync(LojaTeste loja, Guid id) =>
        (await loja.Painel.Get($"{Rota}/cartoes")).Json.EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == id);

    private static string? Cor(JsonElement cartao) => cartao.GetProperty("cor").ValueKind == JsonValueKind.Null ? null : cartao.GetProperty("cor").GetString();

    private async Task<(LojaTeste Loja, Guid Conta)> CenarioAsync()
    {
        var loja = await api.NovaLojaAsync();
        return (loja, await loja.ContaPelaApiAsync());
    }

    [FatoIntegracao]
    public async Task Criar_com_cor_guarda_em_minusculas_e_a_lista_devolve_a_cor()
    {
        var (loja, conta) = await CenarioAsync();

        var r = await loja.Painel.Post($"{Rota}/cartoes", Corpo(conta, cor: " #1E88E5 "));

        r.DeveSerSucesso();
        var id = r.Json.GetProperty("id").GetGuid();
        Assert.Equal("#1e88e5", (await api.CartaoNoBancoPorIdAsync(id)).Cor);
        Assert.Equal("#1e88e5", Cor(await DoCartaoAsync(loja, id)));
    }

    [TeoriaIntegracao]
    [InlineData(false, null)]   // campo ausente
    [InlineData(true, null)]    // null explícito
    [InlineData(true, "")]
    [InlineData(true, "   ")]
    public async Task Criar_sem_cor_nula_ou_vazia_fica_automatica(bool enviar, string? cor)
    {
        var (loja, conta) = await CenarioAsync();

        var r = await loja.Painel.Post($"{Rota}/cartoes", Corpo(conta, cor: cor, enviarCor: enviar));

        r.DeveSerSucesso();
        var cartao = await DoCartaoAsync(loja, r.Json.GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, cartao.GetProperty("cor").ValueKind);
    }

    [TeoriaIntegracao]
    [InlineData("azul")]
    [InlineData("#12345")]
    [InlineData("#1234567")]
    [InlineData("#GGGGGG")]
    [InlineData("1e88e5")]
    [InlineData("#1e88e5ff")]
    public async Task Criar_com_cor_invalida_e_400_e_nao_cria_o_cartao(string cor)
    {
        var (loja, conta) = await CenarioAsync();

        var r = await loja.Painel.Post($"{Rota}/cartoes", Corpo(conta, cor: cor));

        Assert.Equal((400, Invalida), (r.Codigo, r.Erro));
        Assert.Empty((await loja.Painel.Get($"{Rota}/cartoes")).Json.EnumerateArray());
    }

    [FatoIntegracao]
    public async Task Criar_com_cor_que_nao_e_texto_e_400()
    {
        var (loja, conta) = await CenarioAsync();

        Assert.Equal((400, Invalida), await ErroAsync(loja.Painel.Post($"{Rota}/cartoes", Corpo(conta, cor: 123))));
        Assert.Equal((400, Invalida), await ErroAsync(loja.Painel.Post($"{Rota}/cartoes", Corpo(conta, cor: true))));
    }

    private static async Task<(int, string)> ErroAsync(Task<Resposta> r) { var x = await r; return (x.Codigo, x.Erro); }

    [FatoIntegracao]
    public async Task Atualizar_sem_o_campo_cor_mantem_a_cor_existente()
    {
        var (loja, conta) = await CenarioAsync();
        var id = (await loja.Painel.Post($"{Rota}/cartoes", Corpo(conta, cor: "#ff0000"))).Json.GetProperty("id").GetGuid();

        (await loja.Painel.Put($"{Rota}/cartoes/{id}", Corpo(conta, nome: "Renomeado", enviarCor: false))).DeveSerSucesso();   // front antigo: não manda cor

        var cartao = await DoCartaoAsync(loja, id);
        Assert.Equal(("Renomeado", "#ff0000"), (cartao.GetProperty("nome").GetString(), Cor(cartao)));
    }

    [FatoIntegracao]
    public async Task Atualizar_com_cor_valida_troca_e_com_null_ou_vazio_limpa()
    {
        var (loja, conta) = await CenarioAsync();
        var id = (await loja.Painel.Post($"{Rota}/cartoes", Corpo(conta, cor: "#ff0000"))).Json.GetProperty("id").GetGuid();

        (await loja.Painel.Put($"{Rota}/cartoes/{id}", Corpo(conta, cor: "#00FF00"))).DeveSerSucesso();
        Assert.Equal("#00ff00", Cor(await DoCartaoAsync(loja, id)));

        (await loja.Painel.Put($"{Rota}/cartoes/{id}", Corpo(conta, cor: null))).DeveSerSucesso();   // null explícito limpa
        Assert.Null(Cor(await DoCartaoAsync(loja, id)));

        (await loja.Painel.Put($"{Rota}/cartoes/{id}", Corpo(conta, cor: "#0000ff"))).DeveSerSucesso();
        (await loja.Painel.Put($"{Rota}/cartoes/{id}", Corpo(conta, cor: ""))).DeveSerSucesso();   // vazio também limpa
        Assert.Null(Cor(await DoCartaoAsync(loja, id)));
    }

    [FatoIntegracao]
    public async Task Atualizar_com_cor_invalida_e_400_e_nao_muda_nada()
    {
        var (loja, conta) = await CenarioAsync();
        var id = (await loja.Painel.Post($"{Rota}/cartoes", Corpo(conta, cor: "#ff0000"))).Json.GetProperty("id").GetGuid();

        var r = await loja.Painel.Put($"{Rota}/cartoes/{id}", Corpo(conta, nome: "Nao deve gravar", cor: "vermelho"));

        Assert.Equal((400, Invalida), (r.Codigo, r.Erro));
        var cartao = await DoCartaoAsync(loja, id);
        Assert.Equal(("Cartão Cor", "#ff0000"), (cartao.GetProperty("nome").GetString(), Cor(cartao)));
    }

    [FatoIntegracao]
    public async Task A_cor_so_aparece_para_a_propria_loja_e_outra_loja_nao_altera()
    {
        var (loja, conta) = await CenarioAsync();
        var id = (await loja.Painel.Post($"{Rota}/cartoes", Corpo(conta, cor: "#ff0000"))).Json.GetProperty("id").GetGuid();
        var outra = await api.NovaLojaAsync();
        var contaOutra = await outra.ContaPelaApiAsync();

        Assert.Empty((await outra.Painel.Get($"{Rota}/cartoes")).Json.EnumerateArray());
        Assert.Equal(404, (await outra.Painel.Put($"{Rota}/cartoes/{id}", Corpo(contaOutra, cor: "#000000"))).Codigo);
        Assert.Equal("#ff0000", Cor(await DoCartaoAsync(loja, id)));
    }
}
