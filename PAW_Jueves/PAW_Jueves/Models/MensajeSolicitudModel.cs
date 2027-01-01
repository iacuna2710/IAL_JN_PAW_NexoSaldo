namespace PAW_Jueves.Models
{
    /// <summary>Mensaje del chat de una solicitud, tal como lo devuelve la API.</summary>
    public class MensajeSolicitudModel
    {
        public int IdMensaje { get; set; }
        public int IdUsuario { get; set; }
        public string NombreUsuario { get; set; } = string.Empty;
        public string Mensaje { get; set; } = string.Empty;
        public DateTime FechaHora { get; set; }
    }
}
