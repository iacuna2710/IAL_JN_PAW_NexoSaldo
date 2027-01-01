namespace PAW_Jueves.Services
{
    /// <summary>
    /// Valida el PDF adjunto a una solicitud, igual que ValidadorImagen: además de la extensión se leen
    /// los primeros bytes, porque un PDF real siempre empieza con "%PDF-".
    /// </summary>
    public static class ValidadorPdf
    {
        /// <summary>Tamaño máximo permitido: 5 MB.</summary>
        public const long TamannoMaximo = 5 * 1024 * 1024;

        /// <summary>Devuelve null si el archivo es un PDF válido, o el mensaje de error para el usuario.</summary>
        public static async Task<string?> ValidarAsync(IFormFile? archivo, CancellationToken cancellationToken = default)
        {
            if (archivo == null || archivo.Length == 0)
                return "Adjunte un PDF";

            if (archivo.Length > TamannoMaximo)
                return "El PDF no puede pesar más de 5 MB";

            if (!string.Equals(Path.GetExtension(archivo.FileName), ".pdf", StringComparison.OrdinalIgnoreCase))
                return "Solo se permiten archivos PDF";

            var cabecera = new byte[5];
            await using var stream = archivo.OpenReadStream();
            var leidos = await stream.ReadAtLeastAsync(cabecera, cabecera.Length, throwOnEndOfStream: false, cancellationToken);

            return leidos == cabecera.Length && cabecera.AsSpan().SequenceEqual("%PDF-"u8)
                ? null
                : "El archivo no es un PDF válido";
        }
    }
}
