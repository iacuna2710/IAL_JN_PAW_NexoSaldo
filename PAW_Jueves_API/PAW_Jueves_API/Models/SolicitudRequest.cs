using System.ComponentModel.DataAnnotations;

namespace PAW_Jueves_API.Models
{
    /// <summary>Cuerpo de POST /api/solicitudes.</summary>
    public class SolicitudRequest
    {
        [Required, StringLength(200, MinimumLength = 3)]
        public string Titulo { get; set; } = string.Empty;

        [Required, StringLength(4000, MinimumLength = 5)]
        public string Descripcion { get; set; } = string.Empty;
    }
}
