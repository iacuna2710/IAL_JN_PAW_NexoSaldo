using PAW_Jueves_API.Models;

namespace PAW_Jueves_API.Services;

public interface IRecuperacionStore
{
    Task<UsuarioResponse?> BuscarAsync(string correo, CancellationToken cancellationToken);
    Task GuardarAsync(string huella, int idUsuario, DateTime vence, CancellationToken cancellationToken);
    Task<bool> ConsumirAsync(string huella, int idUsuario, string hash, CancellationToken cancellationToken);
}
