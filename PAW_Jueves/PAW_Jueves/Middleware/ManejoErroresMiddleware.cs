namespace PAW_Jueves.Middleware;

/// <summary>
/// Errores de la WEB. Las páginas siguen el camino de siempre (UseExceptionHandler → /Error/CapturarError,
/// vista Error.cshtml). Las llamadas con fetch (chat del asistente, resumen IA) no pueden mostrar una
/// página HTML: aquí se atrapan y se responde JSON { "mensaje": "..." } con el estado adecuado.
/// </summary>
public sealed class ManejoErroresMiddleware(RequestDelegate siguiente, ILogger<ManejoErroresMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext http)
    {
        try
        {
            await siguiente(http);
        }
        catch (Exception ex) when ((ex is OperationCanceledException or Microsoft.AspNetCore.Http.BadHttpRequestException)
                                   && http.RequestAborted.IsCancellationRequested)
        {
            // El navegador cerró la conexión: nada que responder.
        }
        catch (Exception ex) when (EsLlamadaFetch(http.Request) && !http.Response.HasStarted)
        {
            logger.LogError(ex, "Error no controlado en {Ruta}", http.Request.Path);

            var error = ex is AggregateException agregada ? agregada.InnerException : ex;
            var (estado, mensaje) = error switch
            {
                HttpRequestException => (StatusCodes.Status502BadGateway,
                    "No se pudo conectar con el servidor (API). Verifique que esté levantado e intente de nuevo."),
                TaskCanceledException => (StatusCodes.Status504GatewayTimeout, "La API tardó demasiado en responder. Intente de nuevo."),
                _ => (StatusCodes.Status500InternalServerError, "Se presentó un inconveniente técnico")
            };

            http.Response.Clear();
            http.Response.StatusCode = estado;
            await http.Response.WriteAsJsonAsync(new { mensaje });
        }
        // Cualquier otra excepción (página normal) sigue hacia UseExceptionHandler.
    }

    // fetch/XHR mandan Sec-Fetch-Dest: empty; una navegación normal manda "document".
    internal static bool EsLlamadaFetch(HttpRequest peticion) =>
        peticion.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase)
        || peticion.Headers["Sec-Fetch-Dest"] == "empty";
}
