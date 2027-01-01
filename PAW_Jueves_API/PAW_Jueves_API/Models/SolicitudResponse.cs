namespace PAW_Jueves_API.Models
{
    /// <summary>Una solicitud de soporte (ticket) del usuario. Las fechas están en UTC.</summary>
    public class SolicitudResponse : ResponseApi
    {
        public int IdSolicitud { get; set; }
        public string Titulo { get; set; } = string.Empty;
        public string Descripcion { get; set; } = string.Empty;
        public DateTime FechaRegistro { get; set; }
        public DateTime? FechaFinalizacion { get; set; }
        public string? Solucion { get; set; }

        /// <summary>1 Abierto, 2 Atendido, 3 Cancelado (tabla SolicitudEstado).</summary>
        public int IdEstado { get; set; }
        public string NombreEstado { get; set; } = string.Empty;

        /// <summary>Administrador que la atiende.</summary>
        public string NombreAdmin { get; set; } = string.Empty;

        /// <summary>Usuario que creó la solicitud (lo ve el administrador).</summary>
        public string NombreUsuario { get; set; } = string.Empty;
    }
}
