using System.ComponentModel.DataAnnotations;

namespace PAW_Jueves_API.Models
{
    /// <summary>Cuerpo de PUT /api/solicitudes/{id}/atender.</summary>
    public class AtenderSolicitudRequest
    {
        [Required, StringLength(4000, MinimumLength = 5)]
        public string Solucion { get; set; } = string.Empty;
    }
}
