namespace PAW_Jueves_API.Services;

public interface IRegistroErrorService
{
    Task RegistrarAsync(int? idUsuario, Exception error, string origen, CancellationToken cancellationToken);
}
