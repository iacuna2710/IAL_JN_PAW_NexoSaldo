using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using PAW_Jueves.Models;

namespace PAW_Jueves.Services
{
    /// <summary>
    /// Cliente para llamar a la API desde los controladores de la WEB. Reemplaza el patrón anterior
    /// (HttpClient + armar la URL a mano + .Result en cada acción):
    ///  - La dirección base sale de Variables:ApiBaseUrl (se configura una vez en Program.cs).
    ///  - Si hay sesión, agrega solo el header "Authorization: Bearer {token}".
    ///  - Es asíncrono (await), así no bloquea hilos del servidor mientras espera a la API.
    /// Se registra con AddHttpClient&lt;ApiClient&gt;, que administra las conexiones correctamente.
    /// </summary>
    public sealed class ApiClient(HttpClient _http, IHttpContextAccessor _accesor, ILogger<ApiClient> _logger)
    {
        /// <summary>POST con cuerpo JSON. Ejemplo: PostAsync&lt;UsuarioResponse&gt;("Home/Login", model).</summary>
        public Task<RespuestaApi<T>> PostAsync<T>(string ruta, object cuerpo, CancellationToken cancellationToken = default)
        {
            var peticion = new HttpRequestMessage(HttpMethod.Post, ruta) { Content = JsonContent.Create(cuerpo) };
            return EnviarAsync<T>(peticion, cancellationToken);
        }

        /// <summary>PUT con cuerpo JSON. Ejemplo: PutAsync&lt;UsuarioResponse&gt;("Usuario/Perfil", model).</summary>
        public Task<RespuestaApi<T>> PutAsync<T>(string ruta, object cuerpo, CancellationToken cancellationToken = default)
        {
            var peticion = new HttpRequestMessage(HttpMethod.Put, ruta) { Content = JsonContent.Create(cuerpo) };
            return EnviarAsync<T>(peticion, cancellationToken);
        }

        /// <summary>POST sin cuerpo. Ejemplo: PostAsync&lt;UsuarioResponse&gt;("Usuario/Bloquear").</summary>
        public Task<RespuestaApi<T>> PostAsync<T>(string ruta, CancellationToken cancellationToken = default) =>
            EnviarAsync<T>(new HttpRequestMessage(HttpMethod.Post, ruta), cancellationToken);

        /// <summary>DELETE. Ejemplo: DeleteAsync&lt;UsuarioResponse&gt;("movimientos/5").</summary>
        public Task<RespuestaApi<T>> DeleteAsync<T>(string ruta, CancellationToken cancellationToken = default) =>
            EnviarAsync<T>(new HttpRequestMessage(HttpMethod.Delete, ruta), cancellationToken);

        /// <summary>GET. Ejemplo: GetAsync&lt;PerfilResponse&gt;("Usuario/Perfil").</summary>
        public Task<RespuestaApi<T>> GetAsync<T>(string ruta, CancellationToken cancellationToken = default) =>
            EnviarAsync<T>(new HttpRequestMessage(HttpMethod.Get, ruta), cancellationToken);

        private async Task<RespuestaApi<T>> EnviarAsync<T>(HttpRequestMessage peticion, CancellationToken cancellationToken)
        {
            using (peticion)
            {
                var token = _accesor.HttpContext?.Session.GetString(ClavesSesion.Token);
                if (!string.IsNullOrEmpty(token))
                    peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                // IP del navegador del usuario, para la bitácora de la API (la API solo ve la IP de la WEB)
                var ip = _accesor.HttpContext?.Connection.RemoteIpAddress?.ToString();
                if (!string.IsNullOrEmpty(ip))
                    peticion.Headers.TryAddWithoutValidation("X-Cliente-Ip", ip);

                // Si la API está apagada, SendAsync lanza HttpRequestException y el usuario termina
                // en ErrorController, que muestra "No se pudo conectar con el servidor (API)".
                using var respuesta = await _http.SendAsync(peticion, cancellationToken);

                // El mismo id está en el log de la API: permite seguir el error de un lado al otro
                if ((int)respuesta.StatusCode >= 500)
                    _logger.LogError("La API respondió {Estado} en {Metodo} {Ruta} (correlación {Correlacion})", (int)respuesta.StatusCode,
                        peticion.Method, peticion.RequestUri?.AbsolutePath,
                        respuesta.Headers.TryGetValues("X-Correlation-Id", out var ids) ? ids.First() : "sin id");

                return new RespuestaApi<T>(respuesta.StatusCode, await LeerAsync<T>(respuesta, cancellationToken));
            }
        }

        private static async Task<T?> LeerAsync<T>(HttpResponseMessage respuesta, CancellationToken cancellationToken)
        {
            if (respuesta.Content.Headers.ContentLength == 0)
                return default;

            try
            {
                return await respuesta.Content.ReadFromJsonAsync<T>(cancellationToken);
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException)
            {
                // La API respondió algo que no es JSON (por ejemplo, texto plano)
                return default;
            }
        }
    }
}
