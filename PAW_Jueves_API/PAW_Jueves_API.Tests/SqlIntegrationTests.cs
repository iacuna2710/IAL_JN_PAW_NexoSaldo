using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using PAW_Jueves_API.Models;
using PAW_Jueves_API.Services;

namespace PAW_Jueves_API.Tests;

public sealed class SqlFactAttribute : FactAttribute
{
    public SqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("NEXOSALDO_TEST_SQL")))
            Skip = "Defina NEXOSALDO_TEST_SQL para ejecutar en una base temporal aislada.";
    }
}

public sealed class SqlTheoryAttribute : TheoryAttribute
{
    public SqlTheoryAttribute() => Skip = new SqlFactAttribute().Skip;
}

[Collection("sql")]
public class SqlIntegrationTests(ApiSqlFixture api)
{
    [SqlFact]
    public async Task Migraciones_Roles_RecuperacionAtomica_YErrores()
    {
        await using var conexion = new SqlConnection(api.Cadena);
        await conexion.ExecuteAsync("INSERT dbo.Usuario (Identificacion, NombreCompleto, CorreoElectronico, Contrasenna, Estado) VALUES ('prueba', 'Ana Prueba', 'ana@example.com', 'Anterior123', 1)");

        var usuario = await conexion.QuerySingleAsync<CredencialesUsuario>("sp_ConsultarCredenciales",
            new { CorreoElectronico = "ana@example.com" }, commandType: CommandType.StoredProcedure);
        Assert.Equal(1, usuario.IdRol);
        Assert.Equal("Usuario", usuario.NombreRol);
        // Una inserción sin rol (como sp_RegistrarUsuario) recibe Usuario por defecto.
        await conexion.ExecuteAsync("INSERT dbo.Usuario (Identificacion, NombreCompleto, CorreoElectronico, Contrasenna, Estado) VALUES ('nuevo', 'Nueva', 'nueva@example.com', 'HashPrueba', 1)");
        Assert.Equal(1, await conexion.ExecuteScalarAsync<int>("SELECT IdRol FROM dbo.Usuario WHERE Identificacion = 'nuevo'"));

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Variables:ConnectionString"] = api.Cadena }).Build();
        var store = new RecuperacionStore(config);
        var huella = new string('A', 64);
        var hash = new HashService().Hashear("NuevaClave123");
        await store.GuardarAsync(huella, usuario.IdUsuario, DateTime.UtcNow.AddHours(1), default);
        var consumos = await Task.WhenAll(
            store.ConsumirAsync(huella, usuario.IdUsuario, hash, default),
            store.ConsumirAsync(huella, usuario.IdUsuario, hash, default));
        Assert.Single(consumos, x => x);
        var credenciales = await conexion.QuerySingleAsync<CredencialesUsuario>("sp_ConsultarCredenciales",
            new { CorreoElectronico = "ana@example.com" }, commandType: CommandType.StoredProcedure);
        Assert.Equal(ResultadoVerificacion.Correcta, new HashService().Verificar("NuevaClave123", credenciales.Contrasenna));
        Assert.Equal(ResultadoVerificacion.Incorrecta, new HashService().Verificar("Anterior123", credenciales.Contrasenna));

        var recuperacion = new RecuperacionService(store, new PasswordService(config), new HashService(), new CorreoService(config), config);
        var tokens = new TokenService(Microsoft.Extensions.Options.Options.Create(new PAW_Jueves_API.Options.JwtOptions
        { Clave = "clave-solo-para-pruebas-de-integracion-123456", Emisor = "prueba", Audiencia = "prueba", MinutosExpiracion = 10 }));
        var bitacora = new BitacoraService(config, new Microsoft.AspNetCore.Http.HttpContextAccessor(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<BitacoraService>.Instance);
        var home = new PAW_Jueves_API.Controllers.HomeController(config, recuperacion, new HashService(), tokens, bitacora);
        var login = Assert.IsType<Microsoft.AspNetCore.Mvc.OkObjectResult>(await home.Login(
            new LoginRequestModel { CorreoElectronico = "ana@example.com", Contrasenna = "NuevaClave123" }, default));
        var respuesta = Assert.IsType<LoginResponse>(login.Value);
        Assert.Equal("Usuario", respuesta.NombreRol);
        Assert.Equal(1, respuesta.IdRol);
        Assert.NotEmpty(respuesta.Token);

        var vencido = new string('B', 64);
        await store.GuardarAsync(vencido, usuario.IdUsuario, DateTime.UtcNow.AddMinutes(-1), default);
        Assert.False(await store.ConsumirAsync(vencido, usuario.IdUsuario, hash, default));
        Assert.False(await store.ConsumirAsync(new string('C', 64), usuario.IdUsuario, hash, default));

        var inactivo = new string('D', 64);
        await store.GuardarAsync(inactivo, usuario.IdUsuario, DateTime.UtcNow.AddHours(1), default);
        await conexion.ExecuteAsync("UPDATE dbo.Usuario SET Estado = 0 WHERE IdUsuario = @IdUsuario", new { usuario.IdUsuario });
        Assert.False(await store.ConsumirAsync(inactivo, usuario.IdUsuario, hash, default));
        Assert.False(await conexion.ExecuteScalarAsync<bool>("SELECT Consumido FROM dbo.RecuperacionAcceso WHERE Huella = @Huella", new { Huella = inactivo }));

        await new RegistroErrorService(config).RegistrarAsync(usuario.IdUsuario, new Exception("Prueba controlada"), "/api/prueba", default);
        Assert.Equal(1, await conexion.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.Error WHERE IdUsuario = @IdUsuario AND Origen = '/api/prueba'", new { usuario.IdUsuario }));
    }
}
