using System.Net;
using Microsoft.AspNetCore.Mvc;
using PAW_Jueves.Filters;
using PAW_Jueves.Models;
using PAW_Jueves.Services;

namespace PAW_Jueves.Controllers
{
    /// <summary>
    /// Solicitudes de soporte (tickets): el usuario las crea con un PDF adjunto, las ve en su bandeja
    /// y puede cancelarlas mientras estén abiertas.
    ///
    /// Los PDF se guardan en App_Data/solicitudes/{id}.pdf, FUERA de wwwroot: no se sirven como
    /// archivos estáticos sino por la acción Pdf, que primero le pregunta a la API si la solicitud es
    /// del usuario. Así nadie descarga el PDF de otro adivinando el número.
    /// </summary>
    [Autenticado]
    public class SolicitudesController(ApiClient _api, IWebHostEnvironment _entorno, ILogger<SolicitudesController> _logger) : Controller
    {
        private string CarpetaPdfs => Path.Combine(_entorno.ContentRootPath, "App_Data", "solicitudes");

        /// <summary>GET /Solicitudes. Bandeja con las solicitudes del usuario.</summary>
        [Autenticado(Rol = 1)]
        [HttpGet]
        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            var respuesta = await _api.GetAsync<List<SolicitudModel>>("solicitudes", cancellationToken);
            if (respuesta.Estado == HttpStatusCode.Unauthorized)
                return SesionVencida();

            if (!respuesta.Exitosa)
                ViewBag.Mensaje = "No se pudieron cargar sus solicitudes. Intente de nuevo.";

            return View(respuesta.Datos ?? []);
        }

        /// <summary>GET /Solicitudes/Nueva.</summary>
        [Autenticado(Rol = 1)]
        [HttpGet]
        public IActionResult Nueva() => View(new SolicitudFormModel());

        /// <summary>
        /// POST /Solicitudes/Nueva. Valida el PDF antes de llamar a la API, para no crear una solicitud
        /// que después no tenga su archivo.
        /// </summary>
        [Autenticado(Rol = 1)]
        [ValidateAntiForgeryToken]
        [HttpPost]
        [RequestSizeLimit(ValidadorPdf.TamannoMaximo + 1024 * 1024)]
        public async Task<IActionResult> Nueva(SolicitudFormModel model, IFormFile? archivo, CancellationToken cancellationToken)
        {
            if (await ValidadorPdf.ValidarAsync(archivo, cancellationToken) is string errorPdf)
                ModelState.AddModelError("Archivo", errorPdf);

            if (!ModelState.IsValid)
                return View(model);

            var respuesta = await _api.PostAsync<SolicitudModel>("solicitudes",
                new { model.Titulo, model.Descripcion, model.Clave }, cancellationToken);

            if (respuesta.Estado == HttpStatusCode.Unauthorized)
                return SesionVencida();

            if (!respuesta.Exitosa || respuesta.Datos == null)
            {
                ViewBag.Mensaje = respuesta.Datos?.Mensaje is { Length: > 0 } m ? m : "No se pudo registrar la solicitud";
                return View(model);
            }

            var id = respuesta.Datos.IdSolicitud;
            var ruta = Path.Combine(CarpetaPdfs, $"{id}.pdf");
            var temporal = Path.Combine(CarpetaPdfs, $"{id}.{Guid.NewGuid():N}.tmp"); // un doble envío no pisa ni borra el PDF del otro
            try
            {
                Directory.CreateDirectory(CarpetaPdfs);
                await using (var destino = new FileStream(temporal, FileMode.CreateNew))
                    // Sin cancellationToken: la solicitud ya existe, así que el PDF debe terminar de guardarse.
                    await archivo!.CopyToAsync(destino, CancellationToken.None);
                System.IO.File.Move(temporal, ruta, overwrite: true);
                TempData["Exito"] = $"Se registró la solicitud #{id}. La atenderá {respuesta.Datos.NombreAdmin}.";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // La solicitud ya existe en la BD; se avisa en vez de fallar, y no se deja un PDF a medias.
                _logger.LogError(ex, "No se pudo guardar el PDF de la solicitud {IdSolicitud}", id);
                try { System.IO.File.Delete(temporal); } catch (IOException) { }
                TempData["Advertencia"] = $"Se registró la solicitud #{id}, pero no se pudo guardar el PDF.";
            }

            return RedirectToAction(nameof(Index));
        }

        /// <summary>POST /Solicitudes/Cancelar/5.</summary>
        [Autenticado(Rol = 1)]
        [ValidateAntiForgeryToken]
        [HttpPost]
        public async Task<IActionResult> Cancelar(int id, CancellationToken cancellationToken)
        {
            var respuesta = await _api.DeleteAsync<UsuarioResponse>($"solicitudes/{id}", cancellationToken);
            if (respuesta.Estado == HttpStatusCode.Unauthorized)
                return SesionVencida();

            if (respuesta.Exitosa)
                TempData["Exito"] = respuesta.Datos?.Mensaje ?? "Se canceló su solicitud";
            else
                TempData["Error"] = respuesta.Datos?.Mensaje is { Length: > 0 } m ? m : "No se pudo cancelar la solicitud";

            return RedirectToAction(nameof(Index));
        }

        /// <summary>GET /Solicitudes/Asignadas. Bandeja del administrador: las solicitudes que le tocan atender.</summary>
        [Autenticado(Rol = 2)]
        [HttpGet]
        public async Task<IActionResult> Asignadas(CancellationToken cancellationToken)
        {
            var respuesta = await _api.GetAsync<List<SolicitudModel>>("solicitudes/asignadas", cancellationToken);
            if (respuesta.Estado == HttpStatusCode.Unauthorized)
                return SesionVencida();

            if (!respuesta.Exitosa)
                ViewBag.Mensaje = "No se pudieron cargar las solicitudes asignadas. Intente de nuevo.";

            return View(respuesta.Datos ?? []);
        }

        /// <summary>GET /Solicitudes/Atender/5. Detalle de la solicitud con el formulario de solución.</summary>
        [Autenticado(Rol = 2)]
        [HttpGet]
        public async Task<IActionResult> Atender(int id, CancellationToken cancellationToken)
        {
            var respuesta = await _api.GetAsync<SolicitudModel>($"solicitudes/{id}", cancellationToken);
            if (respuesta.Estado == HttpStatusCode.Unauthorized)
                return SesionVencida();

            if (!respuesta.Exitosa || respuesta.Datos == null)
            {
                TempData["Error"] = "No se encontró la solicitud";
                return RedirectToAction(nameof(Asignadas));
            }

            return View(respuesta.Datos);
        }

        /// <summary>POST /Solicitudes/Atender/5. Marca la solicitud como Atendida con la solución escrita.</summary>
        [Autenticado(Rol = 2)]
        [ValidateAntiForgeryToken]
        [HttpPost]
        public async Task<IActionResult> Atender(int id, string? solucion, CancellationToken cancellationToken)
        {
            solucion = solucion?.Trim() ?? string.Empty;
            if (solucion.Length is < 5 or > 4000)
            {
                TempData["Error"] = "La solución debe tener entre 5 y 4000 caracteres";
                return RedirectToAction(nameof(Atender), new { id });
            }

            var respuesta = await _api.PutAsync<UsuarioResponse>($"solicitudes/{id}/atender", new { Solucion = solucion }, cancellationToken);
            if (respuesta.Estado == HttpStatusCode.Unauthorized)
                return SesionVencida();

            if (!respuesta.Exitosa)
            {
                TempData["Error"] = respuesta.Datos?.Mensaje is { Length: > 0 } m ? m : "No se pudo atender la solicitud";
                return RedirectToAction(nameof(Atender), new { id });
            }

            TempData["Exito"] = respuesta.Datos?.Mensaje ?? "Se atendió la solicitud";
            return RedirectToAction(nameof(Asignadas));
        }

        /// <summary>
        /// GET /Solicitudes/Pdf/5. Lo usan quien creó la solicitud y el administrador asignado: solo se
        /// entrega si la API confirma que la solicitud es de alguno de ellos.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Pdf(int id, CancellationToken cancellationToken)
        {
            var respuesta = await _api.GetAsync<SolicitudModel>($"solicitudes/{id}", cancellationToken);
            if (respuesta.Estado == HttpStatusCode.Unauthorized)
                return SesionVencida();

            var ruta = Path.Combine(CarpetaPdfs, $"{id}.pdf");
            if (!respuesta.Exitosa || !System.IO.File.Exists(ruta))
                return NotFound();

            return PhysicalFile(ruta, "application/pdf");
        }

        private IActionResult SesionVencida()
        {
            HttpContext.Session.Clear();
            return RedirectToAction("Login", "Home");
        }
    }
}
