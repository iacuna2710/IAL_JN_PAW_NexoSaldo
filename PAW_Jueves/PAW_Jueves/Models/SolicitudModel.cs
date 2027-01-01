namespace PAW_Jueves.Models
{
    /// <summary>Solicitud de soporte (ticket) tal como la devuelve la API. Las fechas vienen en UTC.</summary>
    public class SolicitudModel
    {
        public int IdSolicitud { get; set; }
        public string Titulo { get; set; } = string.Empty;
        public string Descripcion { get; set; } = string.Empty;
        public DateTime FechaRegistro { get; set; }
        public DateTime? FechaFinalizacion { get; set; }
        public string? Solucion { get; set; }

        /// <summary>1 Abierto, 2 Atendido, 3 Cancelado.</summary>
        public int IdEstado { get; set; }
        public string NombreEstado { get; set; } = string.Empty;
        public string NombreAdmin { get; set; } = string.Empty;

        /// <summary>Quien creó la solicitud (lo ve el administrador).</summary>
        public string NombreUsuario { get; set; } = string.Empty;
        public string Mensaje { get; set; } = string.Empty;

        public bool EstaAbierta => IdEstado == 1;
    }
}
