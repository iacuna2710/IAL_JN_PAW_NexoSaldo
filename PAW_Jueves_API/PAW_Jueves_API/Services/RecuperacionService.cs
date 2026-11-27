using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PAW_Jueves_API.Services;

public sealed class RecuperacionService(IRecuperacionStore store, IPasswordService password, IHashService hash,
    ICorreoService correo, IConfiguration configuration)
{
    public async Task SolicitarAsync(string direccion, CancellationToken cancellationToken)
    {
        var usuario = await store.BuscarAsync(direccion, cancellationToken);
        if (usuario == null) return; // No revelar si una dirección está registrada.

        var baseUrl = configuration["Variables:LinkForgot"];
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && !(uri.IsLoopback && uri.Scheme == Uri.UriSchemeHttp)))
            throw new InvalidOperationException("Configure un enlace HTTPS para recuperación.");

        var token = password.Cifrar(usuario.IdUsuario.ToString(CultureInfo.InvariantCulture), TimeSpan.FromHours(1));
        await store.GuardarAsync(Huella(token), usuario.IdUsuario, DateTime.UtcNow.AddHours(1), cancellationToken);
        await correo.EnviarRecuperacionAsync(direccion, usuario.NombreCompleto, baseUrl!.TrimEnd('/') + "/" + token,
            CancellationToken.None); // shortcut: el límite lo pone Timeout=15s del SmtpClient; si crece, enviar en segundo plano
    }

    public async Task<bool> RestablecerAsync(string token, string nueva, CancellationToken cancellationToken)
    {
        if (!int.TryParse(password.Descifrar(token), out var idUsuario) || idUsuario <= 0) return false;
        return await store.ConsumirAsync(Huella(token), idUsuario, hash.Hashear(nueva), cancellationToken);
    }

    private static string Huella(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
