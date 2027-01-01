using System.Data;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using PAW_Jueves_API.Models;
using PAW_Jueves_API.Services;

namespace PAW_Jueves_API.Controllers
{
    /// <summary>
    /// Solicitudes de soporte (tickets) del usuario autenticado (api/solicitudes). Cada solicitud se
    /// asigna al administrador con menos solicitudes abiertas (lo hace sp_RegistrarSolicitud).
    /// El IdUsuario sale del token: un usuario nunca ve ni cancela solicitudes de otro (404).
    /// </summary>
    [ApiController]
    [Authorize]
    [Route("api/solicitudes")]
    public class SolicitudesController(IConfiguration _configuration, IBitacoraService _bitacora, ICorreoService _correo,
        ILogger<SolicitudesController> _logger) : ControllerBase
    {
        private SqlConnection Conexion() => new(_configuration.GetValue<string>("Variables:ConnectionString"));

        /// <summary>GET /api/solicitudes. Lista vacía si no tiene ninguna.</summary>
        [HttpGet]
        public async Task<IActionResult> Listar(CancellationToken cancellationToken)
        {
            await using var context = Conexion();
            var solicitudes = await context.QueryAsync<SolicitudResponse>(new CommandDefinition(
                "sp_ConsultarSolicitudesUsuario",
                new { IdUsuario = User.ObtenerIdUsuario() },
                commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));

            return Ok(solicitudes);
        }

        /// <summary>GET /api/solicitudes/{id}. 404 si no existe o es de otro usuario.</summary>
        [HttpGet("{id:int}")]
        public async Task<IActionResult> Obtener(int id, CancellationToken cancellationToken)
        {
            var solicitud = await ConsultarAsync(id, cancellationToken);
            return solicitud == null ? NotFound(new ResponseApi { Mensaje = "No se encontró la solicitud" }) : Ok(solicitud);
        }

        /// <summary>POST /api/solicitudes. 201 con la solicitud; 409 si la Clave ya se usó con otros datos; 422 sin administradores activos.</summary>
        [HttpPost]
        [Authorize(Roles = "Usuario")]
        public async Task<IActionResult> Crear(SolicitudRequest model, CancellationToken cancellationToken)
        {
            var idUsuario = User.ObtenerIdUsuario();
            await using var context = Conexion();
            var (id, repetida) = await context.QuerySingleAsync<(int, bool)>(new CommandDefinition(
                "sp_RegistrarSolicitud",
                new { Titulo = model.Titulo.Trim(), Descripcion = model.Descripcion.Trim(), IdUsuarioRegular = idUsuario, model.Clave },
                commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));

            if (id < 0)
                return Conflict(new ResponseApi { Mensaje = "Este formulario ya se envió con otros datos. Revise sus solicitudes y abra una nueva." });
            if (id == 0)
                return UnprocessableEntity(new ResponseApi { Mensaje = "En este momento no hay administradores para atender su solicitud" });

            if (!repetida)
                await _bitacora.RegistrarAsync(idUsuario, "SolicitudCreada", $"#{id} {model.Titulo.Trim()}", cancellationToken);

            var solicitud = await ConsultarAsync(id, cancellationToken);
            solicitud!.Mensaje = "Se registró su solicitud";
            return CreatedAtAction(nameof(Obtener), new { id }, solicitud);
        }

        /// <summary>DELETE /api/solicitudes/{id}. Solo cancela si es suya y sigue abierta.</summary>
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Cancelar(int id, CancellationToken cancellationToken)
        {
            var idUsuario = User.ObtenerIdUsuario();
            await using var context = Conexion();
            var filas = await context.ExecuteAsync(new CommandDefinition(
                "sp_CancelarSolicitud",
                new { IdSolicitud = id, IdUsuarioRegular = idUsuario },
                commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));

            if (filas <= 0)
                return UnprocessableEntity(new ResponseApi { Mensaje = "La solicitud no existe o ya no está abierta" });

            await _bitacora.RegistrarAsync(idUsuario, "SolicitudCancelada", $"#{id}", cancellationToken);
            return Ok(new ResponseApi { Mensaje = "Se canceló su solicitud" });
        }

        /// <summary>GET /api/solicitudes/asignadas. Las que tiene asignadas el administrador del token.</summary>
        [HttpGet("asignadas")]
        [Authorize(Roles = "Administrador")]
        public async Task<IActionResult> Asignadas(CancellationToken cancellationToken)
        {
            await using var context = Conexion();
            var solicitudes = await context.QueryAsync<SolicitudResponse>(new CommandDefinition(
                "sp_ConsultarSolicitudesAdmin",
                new { IdUsuarioAdmin = User.ObtenerIdUsuario() },
                commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));

            return Ok(solicitudes);
        }

        /// <summary>PUT /api/solicitudes/{id}/atender. Solo el administrador asignado y si sigue abierta.</summary>
        [HttpPut("{id:int}/atender")]
        [Authorize(Roles = "Administrador")]
        public async Task<IActionResult> Atender(int id, AtenderSolicitudRequest model, CancellationToken cancellationToken)
        {
            var idAdmin = User.ObtenerIdUsuario();
            var solucion = model.Solucion.Trim();
            await using var context = Conexion();
            var destino = await context.QueryFirstOrDefaultAsync<SolicitudAtendidaFila>(new CommandDefinition(
                "sp_AtenderSolicitud",
                new { IdSolicitud = id, IdUsuarioAdmin = idAdmin, Solucion = solucion },
                commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));

            if (destino == null)
                return UnprocessableEntity(new ResponseApi { Mensaje = "La solicitud no existe, no está asignada a usted o ya no está abierta" });

            await _bitacora.RegistrarAsync(idAdmin, "SolicitudAtendida", $"#{id}", cancellationToken);

            // La solicitud ya quedó atendida: si el correo falla se avisa al admin, pero no se revierte nada.
            try
            {
                await _correo.EnviarSolicitudAtendidaAsync(destino.CorreoElectronico, destino.NombreCompleto, id, destino.Titulo,
                    solucion, CancellationToken.None);
                return Ok(new ResponseApi { Mensaje = $"Se atendió la solicitud #{id} y se avisó al usuario por correo" });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo enviar el correo de la solicitud atendida {IdSolicitud}", id);
                return Ok(new ResponseApi { Mensaje = $"Se atendió la solicitud #{id}, pero no se pudo enviar el correo al usuario" });
            }
        }

        private async Task<SolicitudResponse?> ConsultarAsync(int id, CancellationToken cancellationToken)
        {
            await using var context = Conexion();
            return await context.QueryFirstOrDefaultAsync<SolicitudResponse>(new CommandDefinition(
                "sp_ConsultarSolicitud",
                new { IdSolicitud = id, IdUsuario = User.ObtenerIdUsuario() },
                commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
        }
    }
}
