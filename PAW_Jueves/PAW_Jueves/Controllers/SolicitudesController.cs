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
        [HttpGet]
        public IActionResult Nueva() => View(new SolicitudFormModel());

        /// <summary>
        /// POST /Solicitudes/Nueva. Valida el PDF antes de llamar a la API, para no crear una solicitud
        /// que después no tenga su archivo.
        /// </summary>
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
                new { model.Titulo, model.Descripcion }, cancellationToken);

            if (respuesta.Estado == HttpStatusCode.Unauthorized)
                return SesionVencida();

            if (!respuesta.Exitosa || respuesta.Datos == null)
            {
                ViewBag.Mensaje = respuesta.Datos?.Mensaje is { Length: > 0 } m ? m : "No se pudo registrar la solicitud";
                return View(model);
            }

            var id = respuesta.Datos.IdSolicitud;
            var ruta = Path.Combine(CarpetaPdfs, $"{id}.pdf");
            try
            {
                Directory.CreateDirectory(CarpetaPdfs);
                await using (var destino = new FileStream(ruta, FileMode.Create))
                    // Sin cancellationToken: la solicitud ya existe, así que el PDF debe terminar de guardarse.
                    await archivo!.CopyToAsync(destino, CancellationToken.None);
                TempData["Exito"] = $"Se registró la solicitud #{id}. La atenderá {respuesta.Datos.NombreAdmin}.";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // La solicitud ya existe en la BD; se avisa en vez de fallar, y no se deja un PDF a medias.
                _logger.LogError(ex, "No se pudo guardar el PDF de la solicitud {IdSolicitud}", id);
                try { System.IO.File.Delete(ruta); } catch (IOException) { }
                TempData["Advertencia"] = $"Se registró la solicitud #{id}, pero no se pudo guardar el PDF.";
            }

            return RedirectToAction(nameof(Index));
        }

        /// <summary>POST /Solicitudes/Cancelar/5.</summary>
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

        /// <summary>GET /Solicitudes/Pdf/5. Solo entrega el PDF si la API confirma que la solicitud es del usuario.</summary>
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
