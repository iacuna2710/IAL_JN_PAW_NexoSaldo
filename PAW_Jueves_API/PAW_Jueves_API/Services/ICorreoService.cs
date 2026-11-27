namespace PAW_Jueves_API.Services;

public interface ICorreoService
{
    Task EnviarRecuperacionAsync(string correo, string nombre, string enlace, CancellationToken cancellationToken);
}
