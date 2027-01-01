using System.Data;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;
using PAW_Jueves_API.Models;
using PAW_Jueves_API.Services;

namespace PAW_Jueves_API.Hubs
{
    /// <summary>
    /// Chat en tiempo real entre quien creó una solicitud y el administrador asignado. Solo acepta el
    /// ticket corto del chat (esquema "Chat"), nunca el token de sesión.
    /// </summary>
    [Authorize(AuthenticationSchemes = Esquema)]
    public class ChatHub(IConfiguration _configuration, IGeminiService _gemini, ILogger<ChatHub> _logger) : Hub
    {
        public const string Esquema = "Chat";
        public const string Ruta = "/hubs/chat";

        private SqlConnection Conexion() => new(_configuration.GetValue<string>("Variables:ConnectionString"));

        private int IdUsuario => Context.User!.ObtenerIdUsuario();

        public override async Task OnConnectedAsync()
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"usuario-{IdUsuario}");
            await base.OnConnectedAsync();
        }

        public async Task Unirse(int idSolicitud)
        {
            await using var context = Conexion();
            var solicitud = await context.QueryFirstOrDefaultAsync<SolicitudResponse>("sp_ConsultarSolicitud",
                new { IdSolicitud = idSolicitud, IdUsuario }, commandType: CommandType.StoredProcedure);
            if (solicitud == null)
                throw new HubException("No tiene acceso a esta conversación.");

            await Groups.AddToGroupAsync(Context.ConnectionId, $"solicitud-{idSolicitud}");
        }

        public async Task Enviar(int idSolicitud, string? mensaje)
        {
            mensaje = mensaje?.Trim() ?? string.Empty;
            if (mensaje.Length is 0 or > 2000)
                throw new HubException("El mensaje debe tener entre 1 y 2000 caracteres.");

            // Un mensaje por segundo por conexión: cuida la cuota de Gemini y evita inundar el chat.
            if (Context.Items["ultimo"] is DateTime ultimo && DateTime.UtcNow - ultimo < TimeSpan.FromSeconds(1))
                throw new HubException("Espere un momento antes de enviar otro mensaje.");
            Context.Items["ultimo"] = DateTime.UtcNow;

            if (await ModeradorChat.RevisarAsync(_gemini, mensaje, _logger, Context.ConnectionAborted) is string motivo)
                throw new HubException(motivo);

            await using var context = Conexion();
            var guardado = await context.QueryFirstOrDefaultAsync<MensajeSolicitud>("sp_RegistrarMensaje",
                new { IdSolicitud = idSolicitud, IdUsuario, Mensaje = mensaje }, commandType: CommandType.StoredProcedure);
            if (guardado == null)
                throw new HubException("La solicitud ya no está abierta o no tiene acceso.");

            // SQL devuelve la hora sin zona: se marca como UTC para que el navegador la convierta bien.
            guardado.FechaHora = DateTime.SpecifyKind(guardado.FechaHora, DateTimeKind.Utc);
            await Clients.Group($"solicitud-{idSolicitud}").SendAsync("Mensaje", guardado);
            await Clients.Group($"usuario-{guardado.IdDestinatario}").SendAsync("NuevoMensaje", idSolicitud);
        }
    }
}
