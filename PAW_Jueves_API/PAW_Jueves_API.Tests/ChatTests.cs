using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PAW_Jueves_API.Options;
using PAW_Jueves_API.Services;

namespace PAW_Jueves_API.Tests
{
    /// <summary>Moderación del chat y ticket corto para el hub.</summary>
    public class ChatTests
    {
        private sealed class Gemini(string? respuesta, bool habilitado = true) : IGeminiService
        {
            public bool Habilitado => habilitado;
            public string Modelo => "prueba";

            public Task<ResultadoIA> GenerarAsync(string instruccionSistema, IReadOnlyList<MensajeIA> mensajes, CancellationToken cancellationToken = default) =>
                Task.FromResult(new ResultadoIA(respuesta, respuesta == null ? ErrorGemini.Error : ErrorGemini.Ninguno));
        }

        [Theory]
        [InlineData("OK", true)]
        [InlineData(" ok.\n", true)]
        [InlineData("INAPROPIADO", false)]
        [InlineData("DEPORTES", false)]
        [InlineData("no sé", false)]
        [InlineData(null, false)]
        public async Task Moderador_SoloDejaPasarOk(string? respuesta, bool pasa) =>
            Assert.Equal(pasa, await ModeradorChat.RevisarAsync(new Gemini(respuesta), "hola") == null);

        [Fact]
        public async Task Moderador_SinClave_NoBloquea() =>
            Assert.Null(await ModeradorChat.RevisarAsync(new Gemini(null, habilitado: false), "hola"));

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
