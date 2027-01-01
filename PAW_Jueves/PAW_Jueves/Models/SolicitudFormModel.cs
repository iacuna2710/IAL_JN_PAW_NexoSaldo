using System.ComponentModel.DataAnnotations;

namespace PAW_Jueves.Models
{
    /// <summary>Formulario de nueva solicitud. El PDF llega aparte (IFormFile "Archivo").</summary>
    public class SolicitudFormModel
    {
        [Required(ErrorMessage = "El título es obligatorio")]
        [StringLength(200, MinimumLength = 3, ErrorMessage = "El título debe tener entre 3 y 200 caracteres")]
        public string Titulo { get; set; } = string.Empty;

        [Required(ErrorMessage = "La descripción es obligatoria")]
        [StringLength(4000, MinimumLength = 5, ErrorMessage = "La descripción debe tener entre 5 y 4000 caracteres")]
        public string Descripcion { get; set; } = string.Empty;

        /// <summary>Clave del intento: si el formulario se envía dos veces, la API no duplica el registro.</summary>
        public Guid Clave { get; set; } = Guid.NewGuid();
    }
}
