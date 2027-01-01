namespace PAW_Jueves_API.Models
{
    /// <summary>Fila que devuelve sp_AtenderSolicitud: a quién avisar por correo que su solicitud fue atendida.</summary>
    public class SolicitudAtendidaFila
    {
        public string CorreoElectronico { get; set; } = string.Empty;
        public string NombreCompleto { get; set; } = string.Empty;
        public string Titulo { get; set; } = string.Empty;
    }
}
