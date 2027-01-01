using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using PAW_Jueves.Controllers;
using PAW_Jueves.Models;
using PAW_Jueves.Services;

namespace PAW_Jueves.Tests;

public class HomeRecuperacionTests
{
    [Fact]
    public async Task Login_GuardaRolYDatosDelUsuarioEnSesion()
    {
        var http = new DefaultHttpContext { Session = new SesionPrueba() };
        http.Session.SetString("anterior", "dato viejo");
        using var cliente = new HttpClient(new ApiFalsa(new UsuarioResponse
        { IdUsuario = 12, IdRol = 2, NombreRol = "Administrador", NombreCompleto = "Ana", Token = "jwt" }))
        { BaseAddress = new Uri("https://api.example/api/") };
        var controller = Crear(http, cliente);
        Assert.IsType<RedirectToActionResult>(await controller.Login(new LoginRequestModel
        { CorreoElectronico = "ana@example.com", Contrasenna = "Clave12345" }, default));
        Assert.Equal(2, http.Session.GetInt32(ClavesSesion.IdRol));
        Assert.Equal("Administrador", http.Session.GetString(ClavesSesion.NombreRol));
        Assert.Null(http.Session.GetString("anterior"));
    }

    [Fact]
    public async Task Recuperacion_EnviaTokenPorPut_LimpiaSesionYVuelveAlLogin()
    {
        var http = new DefaultHttpContext { Session = new SesionPrueba() };
        http.Session.SetString(ClavesSesion.Token, "sesion-previa");
        var api = new ApiFalsa(new UsuarioResponse { Mensaje = "Contraseña actualizada" });
        using var cliente = new HttpClient(api) { BaseAddress = new Uri("https://api.example/api/") };
        var controller = Crear(http, cliente);
        var resultado = Assert.IsType<RedirectToActionResult>(await controller.ChangePassword(new ChangePasswordRequestModel
        { Token = "token-de-recuperacion", ContrasennaNueva = "NuevaClave123", ConfirmarContrasenna = "NuevaClave123" }, default));
        Assert.Equal(HttpMethod.Put, api.Metodo);
        Assert.Equal("/api/Home/ChangePassword", api.Ruta);
        Assert.Contains("token-de-recuperacion", api.Cuerpo);
        Assert.Equal("Login", resultado.ActionName);
        Assert.Empty(http.Session.Keys);
        Assert.Equal("Contraseña actualizada", controller.TempData["Mensaje"]);
    }

    private static HomeController Crear(HttpContext http, HttpClient cliente) => new(new ApiClient(cliente, new HttpContextAccessor { HttpContext = http }, NullLogger<ApiClient>.Instance))
    {
        ControllerContext = new ControllerContext { HttpContext = http },
        TempData = new TempDataDictionary(http, new TempDataPrueba())
    };

    private sealed class ApiFalsa(UsuarioResponse respuesta) : HttpMessageHandler
    {
        public HttpMethod? Metodo { get; private set; }
        public string? Ruta { get; private set; }
        public string Cuerpo { get; private set; } = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Metodo = request.Method;
            Ruta = request.RequestUri?.AbsolutePath;
            Cuerpo = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(respuesta) };
        }
    }

    private sealed class TempDataPrueba : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private sealed class SesionPrueba : ISession
    {
        private readonly Dictionary<string, byte[]> datos = new();
        public bool IsAvailable => true;
        public string Id => "prueba";
        public IEnumerable<string> Keys => datos.Keys;
        public void Clear() => datos.Clear();
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Remove(string key) => datos.Remove(key);
        public void Set(string key, byte[] value) => datos[key] = value;
        public bool TryGetValue(string key, out byte[] value) => datos.TryGetValue(key, out value!);
    }
}
