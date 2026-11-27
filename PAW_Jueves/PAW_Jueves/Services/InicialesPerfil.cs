using System.Globalization;

namespace PAW_Jueves.Services;

public static class InicialesPerfil
{
    public static string Obtener(string? nombre)
    {
        var partes = (nombre ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length == 0) return "?";
        var iniciales = StringInfo.GetNextTextElement(partes[0]);
        if (partes.Length > 1)
            iniciales += StringInfo.GetNextTextElement(partes[partes.Length > 3 ? 2 : 1]);
        return iniciales.ToUpperInvariant();
    }
}
