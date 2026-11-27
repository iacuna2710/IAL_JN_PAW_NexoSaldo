using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PAW_Jueves_API.Middleware;
using PAW_Jueves_API.Models;
using PAW_Jueves_API.Services;

namespace PAW_Jueves_API.Tests;

public class ManejoErroresMiddlewareTests
{
    private static async Task<(DefaultHttpContext Http, string Cuerpo)> Ejecutar(Exception? error, RegistroFalso registro)
    {
        var servicios = new ServiceCollection().AddSingleton<IRegistroErrorService>(registro).BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = servicios };
        http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "15")]));
        http.Request.Path = "/api/prueba";
        http.Response.Body = new MemoryStream();
        var middleware = new ManejoErroresMiddleware(_ => error is null ? Task.CompletedTask : throw error,
            NullLogger<ManejoErroresMiddleware>.Instance);
        await middleware.InvokeAsync(http);
        http.Response.Body.Position = 0;
        return (http, await new StreamReader(http.Response.Body).ReadToEndAsync());
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException), 500)]
    [InlineData(typeof(HttpRequestException), 502)]
    [InlineData(typeof(TimeoutException), 504)]
    [InlineData(typeof(UnauthorizedAccessException), 403)]
    public async Task Excepcion_SeMapeaAEstado_SinFiltrarDetalle(Type tipo, int esperado)
    {
        var registro = new RegistroFalso();
        var (http, cuerpo) = await Ejecutar((Exception)Activator.CreateInstance(tipo, "detalle privado")!, registro);

        Assert.Equal(esperado, http.Response.StatusCode);
        Assert.DoesNotContain("detalle privado", cuerpo);
        Assert.Contains("mensaje", cuerpo);
        Assert.Equal(15, registro.IdUsuario);
        Assert.Equal("/api/prueba", registro.Origen);
    }

    [Fact]
    public async Task SqlException_Responde503()
    {
        // SqlException no tiene constructor público: se crea sin ejecutarlo, basta el tipo.
        var sql = (SqlException)RuntimeHelpers.GetUninitializedObject(typeof(SqlException));
        var (http, cuerpo) = await Ejecutar(sql, new RegistroFalso());
        Assert.Equal(503, http.Response.StatusCode);
        Assert.Contains("base de datos", cuerpo);
    }

    [Fact]
    public async Task FalloAlRegistrar_NoTapaElErrorOriginal()
    {
        var (http, _) = await Ejecutar(new Exception("x"), new RegistroFalso { Fallar = true });
        Assert.Equal(500, http.Response.StatusCode);
    }

    [Fact]
    public async Task SinError_NoToca_LaRespuesta()
    {
        var (http, cuerpo) = await Ejecutar(null, new RegistroFalso());
        Assert.Equal(200, http.Response.StatusCode);
        Assert.Empty(cuerpo);
    }

    [Fact]
    public async Task RespuestaYaIniciada_RelanzaLaExcepcion()
    {
        var servicios = new ServiceCollection().AddSingleton<IRegistroErrorService>(new RegistroFalso()).BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = servicios };
        http.Features.Set<IHttpResponseFeature>(new RespuestaIniciada());
        var middleware = new ManejoErroresMiddleware(_ => throw new InvalidOperationException("tarde"),
            NullLogger<ManejoErroresMiddleware>.Instance);
        await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(http));
    }

    [Fact]
    public async Task ClienteCancela_NoResponde_NiRegistra()
    {
        var registro = new RegistroFalso();
        using var cts = new CancellationTokenSource();
        var servicios = new ServiceCollection().AddSingleton<IRegistroErrorService>(registro).BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = servicios, RequestAborted = cts.Token };
        cts.Cancel();
        var middleware = new ManejoErroresMiddleware(_ => throw new OperationCanceledException(cts.Token),
            NullLogger<ManejoErroresMiddleware>.Instance);
        await middleware.InvokeAsync(http);
        Assert.Null(registro.Origen);
    }

    // ---------- Integración: pipeline real con la BD inalcanzable ----------

    [Fact]
    public async Task Pipeline_BdCaida_Devuelve503JsonConCorrelacion()
    {
        await using var fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Clave"] = "clave-solo-para-pruebas-de-integracion-123456",
                // Puerto 1 cerrado: la conexión falla rápido con SqlException.
                ["Variables:ConnectionString"] = "Server=127.0.0.1,1;Database=JN_BD;User Id=x;Password=x;Connect Timeout=2;TrustServerCertificate=True;"
            }));
        });
        var cliente = fabrica.CreateClient();

        var respuesta = await cliente.PostAsJsonAsync("/api/Home/Login",
            new { correoElectronico = "ana@example.com", contrasenna = "Clave12345" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, respuesta.StatusCode);
        Assert.True(respuesta.Headers.Contains(ManejoErroresMiddleware.CabeceraCorrelacion));
        var cuerpo = await respuesta.Content.ReadFromJsonAsync<ResponseApi>();
        Assert.Contains("base de datos", cuerpo!.Mensaje);
    }

    private sealed class RespuestaIniciada : IHttpResponseFeature
    {
        public int StatusCode { get; set; } = 200;
        public string? ReasonPhrase { get; set; }
        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
        public Stream Body { get; set; } = new MemoryStream();
        public bool HasStarted => true;
        public void OnStarting(Func<object, Task> callback, object state) { }
        public void OnCompleted(Func<object, Task> callback, object state) { }
    }

    private sealed class RegistroFalso : IRegistroErrorService
    {
        public bool Fallar { get; init; }
        public int? IdUsuario { get; private set; }
        public string? Origen { get; private set; }
        public Task RegistrarAsync(int? idUsuario, Exception error, string origen, CancellationToken cancellationToken)
        {
            IdUsuario = idUsuario;
            Origen = origen;
            if (Fallar) throw new IOException("SQL no disponible");
            return Task.CompletedTask;
        }
    }
}
