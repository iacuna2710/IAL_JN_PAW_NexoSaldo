using System.Net;
using Microsoft.AspNetCore.Mvc;
using PAW_Jueves.Filters;
using PAW_Jueves.Models;
using PAW_Jueves.Services;

namespace PAW_Jueves.Controllers
{
    /// <summary>
    /// Chat de las solicitudes abiertas. La pantalla se arma aquí; los mensajes en vivo van del navegador
    /// al hub de la API con un ticket corto (el token de la sesión nunca llega al navegador).
    /// </summary>
    [Autenticado]
    public class ChatController(ApiClient _api) : Controller
    {
        /// <summary>GET /Chat/Index/5. Conversaciones abiertas y, si viene id, la seleccionada.</summary>
        [HttpGet]
        public async Task<IActionResult> Index(int? id, CancellationToken cancellationToken)
        {
            var ruta = HttpContext.Session.GetInt32(ClavesSesion.IdRol) == 2 ? "solicitudes/asignadas" : "solicitudes";
            var respuesta = await _api.GetAsync<List<SolicitudModel>>(ruta, cancellationToken);
            if (respuesta.Estado == HttpStatusCode.Unauthorized)
            {
                HttpContext.Session.Clear();
                return RedirectToAction("Login", "Home");
            }

            if (!respuesta.Exitosa)
                ViewBag.Mensaje = "No se pudieron cargar las conversaciones. Intente de nuevo.";

            ViewBag.Seleccionada = id;
            return View(respuesta.Datos?.Where(s => s.EstaAbierta).ToList() ?? []);
        }

        /// <summary>GET /Chat/Mensajes/5 (fetch). Historial de la conversación.</summary>
        [HttpGet]
        public async Task<IActionResult> Mensajes(int id, CancellationToken cancellationToken)
        {
            var respuesta = await _api.GetAsync<List<MensajeSolicitudModel>>($"chat/{id}/mensajes", cancellationToken);
            return respuesta.Exitosa ? Json(respuesta.Datos ?? []) : StatusCode((int)respuesta.Estado);
        }

        /// <summary>GET /Chat/Ticket (fetch). Ticket de 2 minutos para conectarse al hub.</summary>
        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Ticket(CancellationToken cancellationToken)
        {
            var respuesta = await _api.PostAsync<TicketChat>("chat/ticket", cancellationToken);
            return respuesta is { Exitosa: true, Datos: not null }
                ? Json(respuesta.Datos)
                : StatusCode((int)respuesta.Estado);
        }

        private sealed record TicketChat(string Ticket);
    }
}
