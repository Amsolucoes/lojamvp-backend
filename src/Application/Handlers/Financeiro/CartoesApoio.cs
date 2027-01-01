using System.Text.Json;
using LojaApi.Domain.Financeiro;

namespace LojaApi.Application.Financeiro;

public static class CartoesApoio
{
    // Lê o campo "cor" do pedido: Informada = false quando o campo não veio (manter); Cor nula quando veio null ou vazio (limpar); Erro quando não é uma cor válida
    public static (bool Informada, string? Cor, string? Erro) InterpretarCor(JsonElement campo) => campo.ValueKind switch
    {
        JsonValueKind.Undefined => (false, null, null),
        JsonValueKind.Null => (true, null, null),
        JsonValueKind.String => Normalizada(campo.GetString()),
        _ => (true, null, CartaoRegras.MensagemDeCorInvalida),
    };

    private static (bool, string?, string?) Normalizada(string? texto)
    {
        var (erro, cor) = CartaoRegras.NormalizarCor(texto);
        return (true, cor, erro);
    }
}
