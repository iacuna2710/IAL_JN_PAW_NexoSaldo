using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PAW_Jueves_API.Options;
using PAW_Jueves_API.Services;

namespace PAW_Jueves_API.Tests
{
    /// <summary>Moderación del chat y ticket corto para el hub.</summary>
    public class ChatTests
    {
        private sealed class Gemini(string? respuesta, bool habilitado = true, ErrorGemini error = ErrorGemini.Ninguno) : IGeminiService
        {
            public bool Habilitado => habilitado;
            public string Modelo => "prueba";

            public Task<ResultadoIA> GenerarAsync(string instruccionSistema, IReadOnlyList<MensajeIA> mensajes, CancellationToken cancellationToken = default) =>
                Task.FromResult(new ResultadoIA(respuesta, error));
        }

        [Theory]
        [InlineData("OK", true)]
        [InlineData(" ok.\n", true)]
        [InlineData("INAPROPIADO", false)]
        [InlineData("DEPORTES", false)]
        [InlineData("no sé", false)]
        public async Task Moderador_SoloDejaPasarOk(string? respuesta, bool pasa) =>
            Assert.Equal(pasa, await ModeradorChat.RevisarAsync(new Gemini(respuesta), "hola", NullLogger.Instance) == null);

        [Theory]
        [InlineData(ErrorGemini.LimiteCuota, true)]
        [InlineData(ErrorGemini.ClaveInvalida, true)]
        [InlineData(ErrorGemini.Error, true)]
        [InlineData(ErrorGemini.SinRespuesta, false)] // Gemini censuró el contenido
        public async Task Moderador_SiGeminiFalla_ElChatSigue(ErrorGemini error, bool pasa) =>
            Assert.Equal(pasa, await ModeradorChat.RevisarAsync(new Gemini(null, error: error), "hola", NullLogger.Instance) == null);

        [Fact]
        public async Task Moderador_SinClave_NoBloquea() =>
            Assert.Null(await ModeradorChat.RevisarAsync(new Gemini(null, habilitado: false), "hola", NullLogger.Instance));

        [Fact]
        public async Task TicketChat_NoSirveParaLaApi_SoloParaElHub()
        {
            var opciones = new JwtOptions { Emisor = "e", Audiencia = "a", Clave = "clave-de-pruebas-con-mas-de-32-caracteres", MinutosExpiracion = 60 };
            var ticket = new TokenService(Microsoft.Extensions.Options.Options.Create(opciones)).GenerarTicketChat(7);
            var parametros = new TokenValidationParameters
            {
                ValidIssuer = "e",
                ValidAudience = "a",
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(opciones.Clave))
            };

            Assert.False((await new JsonWebTokenHandler().ValidateTokenAsync(ticket, parametros)).IsValid);

            parametros.ValidAudience = TokenService.AudienciaChat("a");
            var resultado = await new JsonWebTokenHandler().ValidateTokenAsync(ticket, parametros);
            Assert.True(resultado.IsValid);
            Assert.Equal("7", resultado.Claims[JwtRegisteredClaimNames.Sub]);
        }
    }
}
