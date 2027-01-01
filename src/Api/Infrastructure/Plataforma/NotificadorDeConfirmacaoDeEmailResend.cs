using LojaApi.Application.Plataforma;
using LojaApi.Models;

namespace LojaApi.Infrastructure.Plataforma;

// E-mail de confirmação do cadastro pelo Resend: botão com o link {App:FrontendUrl}/confirmar-email?token=...
// (o padrão, sem configuração, é o endereço do app). O token vai na URL em base64url, que não precisa de escape.
public class NotificadorDeConfirmacaoDeEmailResend(Resend.IResend resend, IConfiguration configuracao) : INotificadorDeConfirmacaoDeEmail
{
    private const string UrlPadraoDoApp = "https://app.aldevsoftware.com.br";

    public static string LinkDeConfirmacao(string? urlDoFront, string token) =>
        $"{(string.IsNullOrWhiteSpace(urlDoFront) ? UrlPadraoDoApp : urlDoFront.Trim().TrimEnd('/'))}/confirmar-email?token={token}";

    public async Task EnviarAsync(Usuario usuario, string token)
    {
        var link = LinkDeConfirmacao(configuracao["App:FrontendUrl"], token);
        var primeiroNome = System.Net.WebUtility.HtmlEncode(usuario.Nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "");
        var html = $@"
            <div style='font-family:sans-serif;max-width:480px;margin:0 auto'>
                <h2 style='color:#c38228'>Confirme seu e-mail</h2>
                <p>Olá{(primeiroNome.Length > 0 ? ", " + primeiroNome : "")}! Para começar a usar o AldevSoftware, confirme que este e-mail é seu.</p>
                <p style='margin-top:20px'>
                    <a href='{link}' style='background:#c38228;color:#fff;padding:12px 24px;border-radius:8px;text-decoration:none;display:inline-block;font-weight:600'>Confirmar meu e-mail →</a>
                </p>
                <p style='margin-top:20px;font-size:13px;color:#888'>O link vale por 24 horas e só pode ser usado uma vez. Se o botão não abrir, copie este endereço no navegador:<br/>{link}</p>
                <p style='margin-top:12px;font-size:13px;color:#888'>Se você não criou uma conta, é só ignorar este e-mail.</p>
            </div>";

        var msg = new Resend.EmailMessage
        {
            From = "AldevSoftware <financeiro@aldevsoftware.com.br>",
            Subject = "Confirme seu e-mail — AldevSoftware",
            HtmlBody = html,
        };
        msg.To.Add(usuario.Email);
        await resend.EmailSendAsync(msg);
    }
}
