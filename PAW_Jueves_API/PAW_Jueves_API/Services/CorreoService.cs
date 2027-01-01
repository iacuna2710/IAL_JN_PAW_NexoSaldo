using System.Globalization;
using System.Net;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace PAW_Jueves_API.Services;

public sealed class CorreoService(IConfiguration configuration) : ICorreoService
{
    public async Task EnviarRecuperacionAsync(string correo, string nombre, string enlace, CancellationToken cancellationToken)
    {
        var html = (await LeerPlantillaAsync("RecuperarAcceso.html", cancellationToken))
            .Replace("{{NOMBRE}}", WebUtility.HtmlEncode(nombre))
            .Replace("{{LINK}}", WebUtility.HtmlEncode(enlace));

        await EnviarAsync(correo, "Recuperación de acceso a NexoSaldo", html,
            $"Hola {nombre}. Restablezca su contraseña: {enlace}. El enlace vence en una hora y solo puede usarse una vez.",
            cancellationToken);
    }

    public async Task EnviarSolicitudAtendidaAsync(string correo, string nombre, int idSolicitud, string titulo, string solucion,
        CancellationToken cancellationToken)
    {
        var html = ArmarSolicitudAtendida(await LeerPlantillaAsync("SolicitudAtendida.html", cancellationToken),
            nombre, idSolicitud, titulo, solucion);

        await EnviarAsync(correo, $"Su solicitud #{idSolicitud} fue atendida - NexoSaldo", html,
            $"Hola {nombre}. Su solicitud #{idSolicitud} ({titulo}) fue atendida.\n\nSolución:\n{solucion}",
            cancellationToken);
    }

    /// <summary>
    /// Rellena la plantilla de solicitud atendida. Todo se codifica como HTML: el título lo escribe el
    /// usuario y la solución el administrador, así que no se confía en ese texto.
    /// </summary>
    public static string ArmarSolicitudAtendida(string plantilla, string nombre, int idSolicitud, string titulo, string solucion) =>
        plantilla.Replace("{{NOMBRE}}", WebUtility.HtmlEncode(nombre))
            .Replace("{{ID}}", idSolicitud.ToString(CultureInfo.InvariantCulture))
            .Replace("{{TITULO}}", WebUtility.HtmlEncode(titulo))
            .Replace("{{SOLUCION}}", WebUtility.HtmlEncode(solucion));

    private static Task<string> LeerPlantillaAsync(string archivo, CancellationToken cancellationToken) =>
        File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Template", archivo), cancellationToken);

    private async Task EnviarAsync(string correo, string asunto, string html, string texto, CancellationToken cancellationToken)
    {
        var servidor = configuration["Correo:Servidor"];
        var cuenta = configuration["Correo:Cuenta"];
        var clave = configuration["Correo:Clave"];
        if (string.IsNullOrWhiteSpace(servidor) || string.IsNullOrWhiteSpace(cuenta) || string.IsNullOrWhiteSpace(clave))
            throw new InvalidOperationException("El envío de correos no está configurado.");

        using var mensaje = new MimeMessage();
        mensaje.From.Add(new MailboxAddress("NexoSaldo", cuenta));
        mensaje.To.Add(MailboxAddress.Parse(correo));
        mensaje.Subject = asunto;
        mensaje.Body = new BodyBuilder { HtmlBody = html, TextBody = texto }.ToMessageBody();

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
