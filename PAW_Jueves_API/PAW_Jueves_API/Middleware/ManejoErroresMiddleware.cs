using Microsoft.Data.SqlClient;
using PAW_Jueves_API.Models;
using PAW_Jueves_API.Services;

namespace PAW_Jueves_API.Middleware;

/// <summary>
/// Atrapa cualquier excepción no controlada de la API, la registra (log + tabla Error) y responde
/// con el mismo JSON { "mensaje": "..." } que usan los endpoints. El detalle técnico nunca sale al cliente.
/// Va primero en el pipeline para cubrir todo lo que viene después (auth, límites, controladores).
/// </summary>
public sealed class ManejoErroresMiddleware(RequestDelegate siguiente, ILogger<ManejoErroresMiddleware> logger)
{
    public const string CabeceraCorrelacion = "X-Correlation-Id";

    public async Task InvokeAsync(HttpContext http)
    {
        var idCorrelacion = Guid.NewGuid().ToString("N");
        http.Response.OnStarting(() =>
        {
            http.Response.Headers[CabeceraCorrelacion] = idCorrelacion;
            return Task.CompletedTask;
        });

        try
        {
            await siguiente(http);
        }
        catch (Exception ex) when ((ex is OperationCanceledException or Microsoft.AspNetCore.Http.BadHttpRequestException)
                                   && http.RequestAborted.IsCancellationRequested)
        {
            // El cliente cerró la conexión: no hay a quién responder ni error que registrar.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error no controlado en {Ruta} (correlación {Correlacion})", http.Request.Path, idCorrelacion);

            if (http.Response.HasStarted) throw; // ya se envió parte de la respuesta: no se puede reescribir

            await RegistrarAsync(http, ex);

            var (estado, mensaje) = ex switch
            {
                SqlException => (StatusCodes.Status503ServiceUnavailable,
                    "No se pudo conectar con la base de datos. Verifique que SQL Server esté levantado."),
                HttpRequestException => (StatusCodes.Status502BadGateway, "Un servicio externo no respondió. Intente de nuevo."),
                TimeoutException or OperationCanceledException => (StatusCodes.Status504GatewayTimeout, "La operación tardó demasiado. Intente de nuevo."),
                UnauthorizedAccessException => (StatusCodes.Status403Forbidden, "No tiene permiso para esta acción."),
                _ => (StatusCodes.Status500InternalServerError, "Se presentó un inconveniente técnico")
            };

            http.Response.Clear();
            http.Response.StatusCode = estado;
            await http.Response.WriteAsJsonAsync(new ResponseApi { Mensaje = mensaje });
        }
    }

    // Un fallo al guardar el error (por ejemplo BD caída) no debe tapar el error original.
    private async Task RegistrarAsync(HttpContext http, Exception ex)
    {
        try
        {
            var registro = http.RequestServices.GetRequiredService<IRegistroErrorService>();
            int? idUsuario = int.TryParse(http.User.FindFirst("sub")?.Value, out var id) ? id : null;
            await registro.RegistrarAsync(idUsuario, ex, http.Request.Path, CancellationToken.None);
        }
        catch (Exception falloRegistro)
        {
            logger.LogWarning(falloRegistro, "No se pudo persistir el error; el detalle original permanece en ILogger.");
        }
    }
}
