using System.Net;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace PAW_Jueves_API.Services;

public sealed class CorreoService(IConfiguration configuration) : ICorreoService
{
    public async Task EnviarRecuperacionAsync(string correo, string nombre, string enlace, CancellationToken cancellationToken)
    {
        var servidor = configuration["Correo:Servidor"];
        var cuenta = configuration["Correo:Cuenta"];
        var clave = configuration["Correo:Clave"];
        if (string.IsNullOrWhiteSpace(servidor) || string.IsNullOrWhiteSpace(cuenta) || string.IsNullOrWhiteSpace(clave))
            throw new InvalidOperationException("El correo de recuperación no está configurado.");

        var html = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Template", "RecuperarAcceso.html"), cancellationToken);
        html = html.Replace("{{NOMBRE}}", WebUtility.HtmlEncode(nombre))
            .Replace("{{LINK}}", WebUtility.HtmlEncode(enlace));
        using var mensaje = new MimeMessage();
        mensaje.From.Add(new MailboxAddress("NexoSaldo", cuenta));
        mensaje.To.Add(MailboxAddress.Parse(correo));
        mensaje.Subject = "Recuperación de acceso a NexoSaldo";
        mensaje.Body = new BodyBuilder { HtmlBody = html, TextBody = $"Hola {nombre}. Restablezca su contraseña: {enlace}. El enlace vence en una hora y solo puede usarse una vez." }.ToMessageBody();

        using var cliente = new SmtpClient { Timeout = 15000 };
        var puerto = configuration.GetValue("Correo:Puerto", 587);
        await cliente.ConnectAsync(servidor, puerto, puerto == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls, cancellationToken);
        await cliente.AuthenticateAsync(cuenta, clave, cancellationToken);
        await cliente.SendAsync(mensaje, cancellationToken);
        // Una falla al cerrar la conexión no cambia el envío ya aceptado por SMTP.
        try { await cliente.DisconnectAsync(true, cancellationToken); }
        catch (IOException) { }
    }
}
