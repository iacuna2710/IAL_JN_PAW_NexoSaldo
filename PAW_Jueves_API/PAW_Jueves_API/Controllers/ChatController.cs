using System.Data;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using PAW_Jueves_API.Models;
using PAW_Jueves_API.Services;

namespace PAW_Jueves_API.Controllers
{
    /// <summary>Apoyo REST del chat: historial y ticket para conectarse al hub.</summary>
    [ApiController]
    [Authorize]
    [Route("api/chat")]
    public class ChatController(IConfiguration _configuration, ITokenService _tokens) : ControllerBase
    {
        [HttpPost("ticket")]
        public IActionResult Ticket() => Ok(new { Ticket = _tokens.GenerarTicketChat(User.ObtenerIdUsuario()) });

        /// <summary>GET /api/chat/{id}/mensajes. Lista vacía si no hay mensajes o no es su solicitud.</summary>
        [HttpGet("{idSolicitud:int}/mensajes")]
        public async Task<IActionResult> Mensajes(int idSolicitud, CancellationToken cancellationToken)
        {
            await using var context = new SqlConnection(_configuration.GetValue<string>("Variables:ConnectionString"));
            var mensajes = (await context.QueryAsync<MensajeSolicitud>(new CommandDefinition(
                "sp_ConsultarMensajes",
                new { IdSolicitud = idSolicitud, IdUsuario = User.ObtenerIdUsuario() },
                commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken))).ToList();

            foreach (var m in mensajes)
                m.FechaHora = DateTime.SpecifyKind(m.FechaHora, DateTimeKind.Utc);

            return Ok(mensajes);
        }
    }
}
