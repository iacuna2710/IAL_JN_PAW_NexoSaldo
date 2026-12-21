namespace PAW_Jueves_API.Models
{
    /// <summary>Mensaje del chat de una solicitud. FechaHora viene en UTC.</summary>
    public class MensajeSolicitud
    {
        public int IdMensaje { get; set; }
        public int IdSolicitud { get; set; }
        public int IdUsuario { get; set; }
        public string NombreUsuario { get; set; } = string.Empty;
        public string Mensaje { get; set; } = string.Empty;
        public DateTime FechaHora { get; set; }

        /// <summary>El otro participante (solo lo devuelve sp_RegistrarMensaje).</summary>
        public int IdDestinatario { get; set; }
    }
}
