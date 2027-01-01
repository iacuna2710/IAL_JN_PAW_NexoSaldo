using Microsoft.AspNetCore.Http;
using PAW_Jueves.Services;

namespace PAW_Jueves.Tests
{
    /// <summary>Pruebas de la validación del PDF adjunto a una solicitud (firma, extensión y tamaño).</summary>
    public class ValidadorPdfTests
    {
        private static readonly byte[] Pdf = [.. "%PDF-1.7\n"u8];
        private static readonly byte[] Exe = [0x4D, 0x5A, 0x90, 0, 3, 0, 0, 0, 4];

        private static IFormFile Archivo(string nombre, byte[] cabecera, long tamannoTotal = 0)
        {
            var contenido = new byte[Math.Max(tamannoTotal, cabecera.Length)];
            cabecera.CopyTo(contenido, 0);
            return new FormFile(new MemoryStream(contenido), 0, contenido.Length, "archivo", nombre);
        }

        [Theory]
        [InlineData("solicitud.pdf")]
        [InlineData("SOLICITUD.PDF")]
        public async Task PdfReal_EsValido(string nombre) =>
            Assert.Null(await ValidadorPdf.ValidarAsync(Archivo(nombre, Pdf)));

        [Fact]
        public async Task SinArchivo_PideAdjuntar() =>
            Assert.Equal("Adjunte un PDF", await ValidadorPdf.ValidarAsync(null));

        [Fact]
        public async Task ExeRenombrado_SeRechaza() =>
            Assert.Equal("El archivo no es un PDF válido", await ValidadorPdf.ValidarAsync(Archivo("virus.pdf", Exe)));

        [Fact]
        public async Task OtraExtension_SeRechaza() =>
            Assert.Equal("Solo se permiten archivos PDF", await ValidadorPdf.ValidarAsync(Archivo("doc.docx", Pdf)));

        [Fact]
        public async Task ExactamenteElMaximo_EsValido() =>
            Assert.Null(await ValidadorPdf.ValidarAsync(Archivo("justo.pdf", Pdf, ValidadorPdf.TamannoMaximo)));

        [Fact]
        public async Task MuyGrande_SeRechaza() =>
            Assert.Equal("El PDF no puede pesar más de 5 MB",
                await ValidadorPdf.ValidarAsync(Archivo("grande.pdf", Pdf, ValidadorPdf.TamannoMaximo + 1)));

        [Fact]
        public async Task MasCortoQueLaFirma_SeRechaza() =>
            Assert.NotNull(await ValidadorPdf.ValidarAsync(Archivo("corto.pdf", [.. "%PD"u8])));
    }
}
