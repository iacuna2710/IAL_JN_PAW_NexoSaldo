using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PAW_Jueves_API.Models;
using PAW_Jueves_API.Services;

namespace PAW_Jueves_API.Tests;

/// <summary>Respuesta HTTP y efecto en la base: permisos, movimientos, intentos repetidos y solicitudes.</summary>
[Collection("sql")]
public class ApiIntegrationTests(ApiSqlFixture api)
{
    private static object Movimiento(int categoria, decimal monto, Guid? clave = null, string? fecha = null) => new
    {
        IdCategoria = categoria, Tipo = "G", Monto = monto, Descripcion = "prueba", Clave = clave,
        Fecha = fecha ?? ReglasGastos.HoyCostaRica().ToString("yyyy-MM-dd")
    };

    private Task<int> Movimientos(int idUsuario) =>
        api.SqlAsync<int>("SELECT COUNT(*) FROM dbo.Movimiento WHERE IdUsuario = @idUsuario", new { idUsuario });

    private static async Task<int> CrearSolicitudAsync(ApiSqlFixture.Cuenta cuenta, Guid? clave = null, string titulo = "Ayuda")
    {
        var respuesta = await cuenta.Http.PostAsJsonAsync("/api/solicitudes", new { Titulo = titulo, Descripcion = "No puedo entrar", Clave = clave });
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<SolicitudResponse>())!.IdSolicitud;
    }

    /// <summary>La solicitud puede tocarle a cualquier administrador de la base: se usa el que le asignó el SP.</summary>
    private async Task<(ApiSqlFixture.Cuenta Admin, int Id)> SolicitudConAdminAsync(ApiSqlFixture.Cuenta usuario)
    {
        var admin = await api.CuentaAsync(idRol: 2);
        var id = await CrearSolicitudAsync(usuario);
        await api.SqlAsync<int>("UPDATE dbo.Solicitud SET IdUsuarioAdmin = @admin WHERE IdSolicitud = @id", new { admin = admin.Id, id });
        return (admin, id);
    }

    // ---------- Sesión y permisos ----------

    [SqlTheory]
    [InlineData("/api/movimientos")]
    [InlineData("/api/categorias")]
    [InlineData("/api/solicitudes")]
    [InlineData("/api/solicitudes/asignadas")]
    [InlineData("/api/chat/1/mensajes")]
    [InlineData("/api/Usuario/Perfil")]
    [InlineData("/api/reportes/resumen-mensual")]
    public async Task SinSesion_Responde401(string ruta) =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Fabrica.CreateClient().GetAsync(ruta)).StatusCode);

    [SqlTheory]
    [InlineData("PAW_Jueves", -10, true)]       // vencido
    [InlineData("otra-app", 10, true)]          // otra audiencia
    [InlineData("PAW_Jueves", 10, false)]       // otra firma
    public async Task TokenNoValido_Responde401(string audiencia, int minutos, bool firmaCorrecta)
    {
        var clave = firmaCorrecta ? "clave-solo-para-pruebas-de-integracion-123456" : "otra-clave-que-no-es-la-de-la-api-1234567";
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "PAW_Jueves_API", Audience = audiencia,
            NotBefore = DateTime.UtcNow.AddMinutes(-30), Expires = DateTime.UtcNow.AddMinutes(minutos),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(clave)), SecurityAlgorithms.HmacSha256),
            Subject = new ClaimsIdentity([new Claim("sub", "1"), new Claim("role", "Administrador")])
        });
        var http = api.Fabrica.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/movimientos")).StatusCode);
    }

    [SqlFact]
    public async Task Roles_CadaUnoSoloHaceLoSuyo()
    {
        var usuario = await api.CuentaAsync();
        var (admin, id) = await SolicitudConAdminAsync(usuario);

        Assert.Equal(HttpStatusCode.Forbidden, (await usuario.Http.GetAsync("/api/solicitudes/asignadas")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await usuario.Http.PutAsJsonAsync($"/api/solicitudes/{id}/atender", new { Solucion = "Me la atiendo" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await admin.Http.PostAsJsonAsync("/api/solicitudes", new { Titulo = "Ayuda", Descripcion = "soy admin" })).StatusCode);
        Assert.Equal(1, await api.SqlAsync<int>("SELECT IdEstado FROM dbo.Solicitud WHERE IdSolicitud = @id", new { id }));

        Assert.Equal(HttpStatusCode.OK,
            (await admin.Http.PutAsJsonAsync($"/api/solicitudes/{id}/atender", new { Solucion = "Listo, revisado" })).StatusCode);
        // Queda registro de quién la atendió
        Assert.Equal(1, await api.SqlAsync<int>(
            "SELECT COUNT(*) FROM dbo.Bitacora WHERE IdUsuario = @Id AND Accion = 'SolicitudAtendida'", new { admin.Id }));
    }

    [SqlFact]
    public async Task OtroUsuario_NoVeNiCambiaLoAjeno()
    {
        var a = await api.CuentaAsync();
        var b = await api.CuentaAsync();
        var categoria = await a.CategoriaAsync();
        var creado = await a.Http.PostAsJsonAsync("/api/movimientos", Movimiento(categoria, 500));
        var movimiento = (await creado.Content.ReadFromJsonAsync<GuardarMovimientoResponse>())!.IdMovimiento;
        var (_, solicitud) = await SolicitudConAdminAsync(a);
        // Con un mensaje guardado: sin él, la lista vacía de abajo no probaría nada
        await api.SqlAsync<int>("INSERT dbo.Mensaje (IdSolicitud, IdUsuario, Mensaje) VALUES (@solicitud, @Id, 'privado')", new { solicitud, a.Id });
        var otroAdmin = await api.CuentaAsync(idRol: 2);
        var categoriaB = await b.CategoriaAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await b.Http.GetAsync($"/api/movimientos/{movimiento}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Http.PutAsJsonAsync($"/api/movimientos/{movimiento}", Movimiento(categoriaB, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Http.DeleteAsync($"/api/movimientos/{movimiento}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Http.GetAsync($"/api/categorias/{categoria}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Http.DeleteAsync($"/api/categorias/{categoria}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Http.GetAsync($"/api/solicitudes/{solicitud}")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await b.Http.DeleteAsync($"/api/solicitudes/{solicitud}")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await otroAdmin.Http.PutAsJsonAsync($"/api/solicitudes/{solicitud}/atender", new { Solucion = "No me toca" })).StatusCode);
        Assert.Equal("[]", await b.Http.GetStringAsync("/api/solicitudes"));
        Assert.Equal("[]", await b.Http.GetStringAsync($"/api/chat/{solicitud}/mensajes"));
        // Tampoco puede registrar un gasto suyo en la categoría de A
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await b.Http.PostAsJsonAsync("/api/movimientos", Movimiento(categoria, 1))).StatusCode);

        // Lo de A sigue intacto
        Assert.Contains("privado", await a.Http.GetStringAsync($"/api/chat/{solicitud}/mensajes"));
        var visto = await a.Http.GetFromJsonAsync<MovimientoResponse>($"/api/movimientos/{movimiento}");
        Assert.Equal(500, visto!.Monto);
        Assert.Equal(1, (await a.Http.GetFromJsonAsync<SolicitudResponse>($"/api/solicitudes/{solicitud}"))!.IdEstado);
        Assert.Equal(HttpStatusCode.OK, (await a.Http.GetAsync($"/api/categorias/{categoria}")).StatusCode);
    }

    // ---------- Registro ----------

    [SqlFact]
    public async Task Registro_Valido_GuardaHash_YRepetidoDa409()
    {
        var clave = Guid.NewGuid().ToString("N")[..18];
        var cuerpo = new { Identificacion = clave, NombreCompleto = "Ana Prueba", CorreoElectronico = clave + "@example.com", Contrasenna = "Clave-Prueba-1" };
        var http = api.Fabrica.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await http.PostAsJsonAsync("/api/Home/Register", cuerpo)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync("/api/Home/Register", cuerpo)).StatusCode);
        Assert.StartsWith("$2", await api.SqlAsync<string>("SELECT Contrasenna FROM dbo.Usuario WHERE Identificacion = @clave", new { clave }));

        var login = await http.PostAsJsonAsync("/api/Home/Login", new { cuerpo.CorreoElectronico, cuerpo.Contrasenna });
        Assert.Equal(1, (await login.Content.ReadFromJsonAsync<LoginResponse>())!.IdRol);
        Assert.Equal(HttpStatusCode.NotFound,
            (await http.PostAsJsonAsync("/api/Home/Login", new { cuerpo.CorreoElectronico, Contrasenna = "Incorrecta-1" })).StatusCode);
    }

    [SqlTheory]
    [InlineData("no-es-correo", "Clave-Prueba-1", 10)]
    [InlineData("corta@example.com", "1", 10)]
    [InlineData("largo@example.com", "Clave-Prueba-1", 251)]
    public async Task Registro_Invalido_Da400_SinCrearFila(string correo, string contrasenna, int largoNombre)
    {
        var respuesta = await api.Fabrica.CreateClient().PostAsJsonAsync("/api/Home/Register", new
        {
            Identificacion = Guid.NewGuid().ToString("N")[..18], NombreCompleto = new string('a', largoNombre),
            CorreoElectronico = correo, Contrasenna = contrasenna
        });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Equal(0, await api.SqlAsync<int>("SELECT COUNT(*) FROM dbo.Usuario WHERE CorreoElectronico = @correo", new { correo }));
    }

    // ---------- Movimientos ----------

    [SqlFact]
    public async Task Movimientos_TotalDelMes_1250_YMontoCeroNoGuarda()
    {
        var a = await api.CuentaAsync();
        var categoria = await a.CategoriaAsync();
        foreach (var monto in new[] { 500m, 500m, 250m })
            Assert.Equal(HttpStatusCode.Created, (await a.Http.PostAsJsonAsync("/api/movimientos", Movimiento(categoria, monto))).StatusCode);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.Http.PostAsJsonAsync("/api/movimientos", Movimiento(categoria, 0))).StatusCode);

        Assert.Equal(3, await Movimientos(a.Id));
        var resumen = await a.Http.GetFromJsonAsync<ResumenMensualResponse>("/api/reportes/resumen-mensual");
        Assert.Equal(1250, resumen!.Gastos);
    }

    [SqlFact]
    public async Task Paginacion_45ConLaMismaFecha_20_20_5_SinRepetidos()
    {
        var a = await api.CuentaAsync();
        var categoria = await a.CategoriaAsync();
        await api.SqlAsync<int>("""
            INSERT dbo.Movimiento (IdUsuario, IdCategoria, Tipo, Monto, Fecha)
            SELECT TOP 45 @Id, @categoria, 'G', 10, '2026-03-15' FROM sys.all_objects
            """, new { a.Id, categoria });

        var paginas = new List<PaginaResponse<MovimientoResponse>>();
        for (var p = 1; p <= 3; p++)
            paginas.Add((await a.Http.GetFromJsonAsync<PaginaResponse<MovimientoResponse>>(
                $"/api/movimientos?anno=2026&mes=3&pagina={p}&tamannoPagina=20"))!);

        Assert.Equal([20, 20, 5], paginas.Select(p => p.Datos.Count()));
        Assert.All(paginas, p => Assert.Equal(45, p.Total));
        Assert.Equal(45, paginas.SelectMany(p => p.Datos).Select(m => m.IdMovimiento).Distinct().Count());
    }

    // ---------- Intentos repetidos ----------

    [SqlFact]
    public async Task Movimiento_MismoIntento_UnaSolaFila_YOtrosDatosDan409()
    {
        var a = await api.CuentaAsync();
        var categoria = await a.CategoriaAsync();
        var clave = Guid.NewGuid();

        // Simultáneos: los dos reciben el mismo id
        var respuestas = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => a.Http.PostAsJsonAsync("/api/movimientos", Movimiento(categoria, 700, clave))));
        var ids = await Task.WhenAll(respuestas.Select(async r => (await r.Content.ReadFromJsonAsync<GuardarMovimientoResponse>())!.IdMovimiento));
        Assert.All(respuestas, r => Assert.True(r.IsSuccessStatusCode));
        Assert.Single(ids.Distinct());
        Assert.Equal(1, await Movimientos(a.Id));
        Assert.Equal(1, await api.SqlAsync<int>("SELECT COUNT(*) FROM dbo.Bitacora WHERE IdUsuario = @Id AND Accion = 'MovimientoCreado'", new { a.Id }));

        Assert.Equal(HttpStatusCode.Conflict, (await a.Http.PostAsJsonAsync("/api/movimientos", Movimiento(categoria, 701, clave))).StatusCode);
        Assert.Equal(1, await Movimientos(a.Id));

        // La misma clave en otra cuenta es otro intento
        var b = await api.CuentaAsync();
        Assert.Equal(HttpStatusCode.Created,
            (await b.Http.PostAsJsonAsync("/api/movimientos", Movimiento(await b.CategoriaAsync(), 700, clave))).StatusCode);
        Assert.Equal(1, await Movimientos(b.Id));
    }

    [SqlFact]
    public async Task Movimiento_SiFallaElIntento_NoQuedaNadaGuardado()
    {
        var a = await api.CuentaAsync();
        var categoria = await a.CategoriaAsync();
        // Falla la segunda escritura (Intento), cuando el movimiento ya se insertó
        await api.SqlAsync<int>($"EXEC('CREATE TRIGGER dbo.TR_FalloPrueba ON dbo.Intento AFTER INSERT AS IF EXISTS (SELECT 1 FROM inserted WHERE IdUsuario = {a.Id}) THROW 50099, ''Fallo simulado'', 1;')");
        try
        {
            var respuesta = await a.Http.PostAsJsonAsync("/api/movimientos", Movimiento(categoria, 700, Guid.NewGuid()));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, respuesta.StatusCode);
            Assert.DoesNotContain("Fallo simulado", await respuesta.Content.ReadAsStringAsync());
            Assert.Equal(0, await Movimientos(a.Id));
        }
        finally { await api.SqlAsync<int>("DROP TRIGGER dbo.TR_FalloPrueba"); }
    }

    // ---------- Solicitudes ----------

    [SqlFact]
    public async Task Solicitud_MismoIntento_UnaSolaFila_YOtrosDatosDan409()
    {
        await api.CuentaAsync(idRol: 2);
        var a = await api.CuentaAsync();
        var clave = Guid.NewGuid();

        Assert.Equal(await CrearSolicitudAsync(a, clave), await CrearSolicitudAsync(a, clave));
        Assert.Equal(1, await api.SqlAsync<int>("SELECT COUNT(*) FROM dbo.Solicitud WHERE IdUsuarioRegular = @Id", new { a.Id }));
        Assert.Equal(HttpStatusCode.Conflict, (await a.Http.PostAsJsonAsync("/api/solicitudes",
            new { Titulo = "Otro título", Descripcion = "No puedo entrar", Clave = clave })).StatusCode);
    }

    [SqlFact]
    public async Task Solicitud_AtenderYCancelarALaVez_GanaSoloUna()
    {
        var a = await api.CuentaAsync();
        var (admin, id) = await SolicitudConAdminAsync(a);

        var respuestas = await Task.WhenAll(
            admin.Http.PutAsJsonAsync($"/api/solicitudes/{id}/atender", new { Solucion = "Listo, revisado" }),
            a.Http.DeleteAsync($"/api/solicitudes/{id}"));

        Assert.Single(respuestas, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(respuestas, r => r.StatusCode == HttpStatusCode.UnprocessableEntity);
    }

    [SqlFact]
    public async Task Solicitud_SiElCorreoFalla_QuedaAtendidaYSeAvisa()
    {
        var a = await api.CuentaAsync();
        var (admin, id) = await SolicitudConAdminAsync(a);
        api.Correo.Fallar = true;
        try
        {
            var respuesta = await admin.Http.PutAsJsonAsync($"/api/solicitudes/{id}/atender", new { Solucion = "Listo, revisado" });
            var cuerpo = await respuesta.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
            Assert.Contains("no se pudo enviar el correo", cuerpo);
            Assert.DoesNotContain("SMTP", cuerpo);
            Assert.Equal(2, await api.SqlAsync<int>("SELECT IdEstado FROM dbo.Solicitud WHERE IdSolicitud = @id", new { id }));
        }
        finally { api.Correo.Fallar = false; }
    }

    // ---------- Integridad escribiendo directo en la base ----------

    [SqlTheory]
    [InlineData("INSERT dbo.Movimiento (IdUsuario, IdCategoria, Tipo, Monto, Fecha) VALUES (@Id, @categoria, 'G', -1, '2026-01-01')")]
    [InlineData("INSERT dbo.Movimiento (IdUsuario, IdCategoria, Tipo, Monto, Fecha) VALUES (@Id, 999999, 'G', 1, '2026-01-01')")]
    [InlineData("INSERT dbo.Movimiento (IdUsuario, IdCategoria, Tipo, Monto, Fecha) VALUES (@Id, @categoria, 'X', 1, '2026-01-01')")]
    [InlineData("INSERT dbo.Mensaje (IdSolicitud, IdUsuario, Mensaje) VALUES (999999, @Id, 'hola')")]
    public async Task Sql_RechazaDatosInvalidos(string sql)
    {
        var a = await api.CuentaAsync();
        var categoria = await a.CategoriaAsync();
        var error = await Assert.ThrowsAsync<SqlException>(() => api.SqlAsync<int>(sql, new { a.Id, categoria }));
        Assert.Equal(547, error.Number); // viola un CHECK o una FK
    }

    // ---------- Salud ----------

    [SqlFact]
    public async Task Salud_ConSql_EstaListo() =>
        Assert.Equal(HttpStatusCode.OK, (await api.Fabrica.CreateClient().GetAsync("/health/ready")).StatusCode);
}

public class SaludTests
{
    [Fact]
    public void SinClaveJwt_LaApiNoArranca()
    {
        using var fabrica = ApiSqlFixture.Crear("Server=x").WithWebHostBuilder(b => b.UseSetting("Jwt:Clave", ""));
        Assert.ThrowsAny<Exception>(() => fabrica.CreateClient());
    }

    [Fact]
    public async Task SinSql_ElProcesoVivePeroNoEstaListo_YNoDaDetalles()
    {
        await using var fabrica = ApiSqlFixture.Crear("Server=127.0.0.1,1;Database=x;User Id=x;Password=x;Connect Timeout=2;TrustServerCertificate=True;");
        var http = fabrica.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/health/live")).StatusCode);
        var listo = await http.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, listo.StatusCode);
        Assert.Equal("Unhealthy", await listo.Content.ReadAsStringAsync());
    }
}
