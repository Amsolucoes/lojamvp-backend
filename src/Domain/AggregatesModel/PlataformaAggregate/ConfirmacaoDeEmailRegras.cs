using System.Security.Cryptography;
using System.Text;

namespace LojaApi.Domain.Plataforma;

// Regras puras da confirmação de e-mail no cadastro: o token (32 bytes aleatórios em base64url, só o SHA-256 dele é guardado), a validade de 24 horas,
// a conferência em tempo constante e o limite de reenvios (3 por hora por e-mail e 10 por hora por origem/IP).
public static class ConfirmacaoDeEmailRegras
{
    public const int BytesDoToken = 32;
    public static readonly TimeSpan Validade = TimeSpan.FromHours(24);
    public const int MaxEnviosPorHoraPorEmail = 3;
    public const int MaxEnviosPorHoraPorIp = 10;
    public static readonly TimeSpan JanelaDeEnvios = TimeSpan.FromHours(1);

    public const string CodigoEmailNaoConfirmado = "email_nao_confirmado";
    public const string MensagemLinkInvalido = "Link inválido ou expirado. Peça um novo.";
    public const string MensagemReenvio = "Se o e-mail existir e ainda não estiver confirmado, enviamos um novo link.";

    // Token que vai no link do e-mail: 32 bytes aleatórios em base64url (sem "=", "+" nem "/")
    public static string NovoToken() => Base64Url(RandomNumberGenerator.GetBytes(BytesDoToken));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    // O que se guarda no banco: o SHA-256 do token em hexadecimal minúsculo (nunca o token)
    public static string HashDoToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    // Confere o token recebido com o hash guardado em tempo constante
    public static bool TokenConfere(string tokenRecebido, string hashGuardado)
    {
        if (string.IsNullOrEmpty(tokenRecebido) || string.IsNullOrEmpty(hashGuardado)) return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(HashDoToken(tokenRecebido)), Encoding.ASCII.GetBytes(hashGuardado));
    }

    public static DateTime ExpiraEm(DateTime criadoEm) => criadoEm + Validade;

    public static bool Expirado(DateTime expiraEm, DateTime agora) => agora >= expiraEm;

    public static bool PedidoValido(bool usado, bool invalidado, bool expirado) => !usado && !invalidado && !expirado;

    public static DateTime InicioDaJanelaDeEnvios(DateTime agora) => agora - JanelaDeEnvios;

    // Pode mandar mais um e-mail? Conta os envios da última hora para o e-mail e para a origem (IP)
    public static bool EnvioPermitido(int enviosDoEmailNaJanela, int enviosDoIpNaJanela) =>
        enviosDoEmailNaJanela < MaxEnviosPorHoraPorEmail && enviosDoIpNaJanela < MaxEnviosPorHoraPorIp;

    public static string NormalizarEmail(string? email) => (email ?? "").Trim().ToLowerInvariant();
}
