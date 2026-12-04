namespace PAW_Jueves_API.Services;

public interface ICorreoService
{
    Task EnviarRecuperacionAsync(string correo, string nombre, string enlace, CancellationToken cancellationToken);

    /// <summary>Avisa al usuario que el administrador atendió su solicitud, con la solución.</summary>
    Task EnviarSolicitudAtendidaAsync(string correo, string nombre, int idSolicitud, string titulo, string solucion,
        CancellationToken cancellationToken);
}
