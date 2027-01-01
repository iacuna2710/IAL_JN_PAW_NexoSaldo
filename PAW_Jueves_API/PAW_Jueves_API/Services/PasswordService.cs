using System.Security.Cryptography;
using System.Text;

namespace PAW_Jueves_API.Services;

/// <summary>Tokens AES-256 con autenticación HMAC y vencimiento. La clave se configura fuera del código.</summary>
public sealed class PasswordService(IConfiguration configuration) : IPasswordService
{
    private byte[] LeerClave()
    {
        var valor = configuration["Recuperacion:Clave"];
        byte[] clave;
        try { clave = Convert.FromBase64String(valor ?? string.Empty); }
        catch (FormatException) { throw new InvalidOperationException("Recuperacion:Clave debe ser Base64 de 64 bytes aleatorios."); }
        if (clave.Length != 64)
            throw new InvalidOperationException("Configure Recuperacion:Clave con 64 bytes aleatorios en un almacén de secretos.");
        return clave;
    }

    public string Cifrar(string userId, TimeSpan vigencia)
    {
        var clave = LeerClave();
        var payload = Encoding.UTF8.GetBytes($"{userId}|{DateTime.UtcNow.Add(vigencia).Ticks}");
        using var aes = Aes.Create();
        aes.Key = clave[..32];
        aes.GenerateIV();
        var cifrado = aes.CreateEncryptor().TransformFinalBlock(payload, 0, payload.Length);
        var datos = new byte[16 + cifrado.Length + 32];
        aes.IV.CopyTo(datos, 0);
        cifrado.CopyTo(datos, 16);
        HMACSHA256.HashData(clave[32..], datos.AsSpan(0, datos.Length - 32)).CopyTo(datos, datos.Length - 32);
        return Convert.ToBase64String(datos).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public string Descifrar(string token)
    {
        var clave = LeerClave();
        if (string.IsNullOrWhiteSpace(token) || token.Length > 1024) return string.Empty;
        try
        {
            var b64 = token.Replace('-', '+').Replace('_', '/');
            var datos = Convert.FromBase64String(b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '='));
            if (datos.Length < 64) return string.Empty;
            var largo = datos.Length - 32;
            var mac = HMACSHA256.HashData(clave[32..], datos.AsSpan(0, largo));
            if (!CryptographicOperations.FixedTimeEquals(mac, datos.AsSpan(largo))) return string.Empty;
            using var aes = Aes.Create();
            aes.Key = clave[..32];
            aes.IV = datos[..16];
            var plano = aes.CreateDecryptor().TransformFinalBlock(datos, 16, largo - 16);
            var partes = Encoding.UTF8.GetString(plano).Split('|');
            if (partes.Length != 2 || !long.TryParse(partes[1], out var vence) || DateTime.UtcNow.Ticks >= vence)
                return string.Empty;
            return partes[0];
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
        {
            return string.Empty;
        }
    }
}
