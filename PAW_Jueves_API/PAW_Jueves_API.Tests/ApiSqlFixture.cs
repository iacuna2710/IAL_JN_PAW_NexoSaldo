using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using PAW_Jueves_API.Services;

namespace PAW_Jueves_API.Tests;

/// <summary>
/// API real sobre una base temporal creada igual que en docker-compose (Respaldo.sql + migraciones).
/// El correo y Gemini son falsos: ninguna prueba envía mensajes ni gasta cuota.
/// </summary>
public sealed class ApiSqlFixture : IAsyncLifetime
{
    private readonly string _base = "NexoSaldoTest_" + Guid.NewGuid().ToString("N");
    private string _master = "";
    private WebApplicationFactory<Program>? _fabrica;

    public string Cadena { get; private set; } = "";
    public CorreoFalso Correo { get; } = new();
    public GeminiFalso Gemini { get; } = new();
    public WebApplicationFactory<Program> Fabrica => _fabrica!;

    public async Task InitializeAsync()
    {
        var servidor = Environment.GetEnvironmentVariable("NEXOSALDO_TEST_SQL");
        if (string.IsNullOrWhiteSpace(servidor)) return; // [SqlFact] omite las pruebas

        _master = new SqlConnectionStringBuilder(servidor) { InitialCatalog = "master" }.ConnectionString;
        Cadena = new SqlConnectionStringBuilder(servidor) { InitialCatalog = _base }.ConnectionString;

        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz != null && !Directory.Exists(Path.Combine(raiz.FullName, "BD", "Migraciones"))) raiz = raiz.Parent;
        var bd = Path.Combine(raiz!.FullName, "BD");
        var migraciones = Directory.GetFiles(Path.Combine(bd, "Migraciones"), "*.sql").Order().ToArray();

        await using var conexion = new SqlConnection(_master);
        await conexion.OpenAsync();
        // db-init vuelve a aplicar TODAS las migraciones en cada arranque: por eso van dos veces.
        foreach (var script in new[] { Path.Combine(bd, "Respaldo.sql") }.Concat(migraciones).Concat(migraciones))
            foreach (var lote in Regex.Split((await File.ReadAllTextAsync(script)).Replace("[JN_BD]", $"[{_base}]"),
                         @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase))
                if (!string.IsNullOrWhiteSpace(lote)) await conexion.ExecuteAsync(lote);

        _fabrica = Crear(Cadena).WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.AddSingleton<ICorreoService>(Correo);
            s.AddSingleton<IGeminiService>(Gemini);
        }));
    }

    public static WebApplicationFactory<Program> Crear(string cadena) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b => b
            .UseEnvironment("Development")
            .UseSetting("Jwt:Clave", "clave-solo-para-pruebas-de-integracion-123456")
            .UseSetting("Gemini:ApiKey", "")
            .UseSetting("Correo:Clave", "")
            .UseSetting("Variables:ConnectionString", cadena));

    public async Task DisposeAsync()
    {
        if (_fabrica == null) return;
        await _fabrica.DisposeAsync();
        SqlConnection.ClearAllPools();
        await using var conexion = new SqlConnection(_master);
        // Solo se elimina la base con nombre aleatorio creada aquí.
        await conexion.ExecuteAsync($"ALTER DATABASE [{_base}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_base}]");
    }

    public async Task<T> SqlAsync<T>(string sql, object? parametros = null)
    {
        await using var conexion = new SqlConnection(Cadena);
        return (await conexion.ExecuteScalarAsync<T>(sql, parametros))!;
    }

    /// <summary>Crea una cuenta ficticia y un cliente con su token.</summary>
    public async Task<Cuenta> CuentaAsync(int idRol = 1)
    {
        var clave = Guid.NewGuid().ToString("N")[..18];
        var id = await SqlAsync<int>("""
            INSERT dbo.Usuario (Identificacion, NombreCompleto, CorreoElectronico, Contrasenna, Estado, IdRol)
            VALUES (@clave, 'Cuenta ' + @clave, @clave + '@example.com', 'x', 1, @idRol); SELECT CAST(SCOPE_IDENTITY() AS INT);
            """, new { clave, idRol });
        var token = Fabrica.Services.GetRequiredService<ITokenService>()
            .Generar(id, "Cuenta " + clave, idRol == 2 ? "Administrador" : "Usuario");
        var http = Fabrica.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return new Cuenta(id, http);
    }

    public sealed record Cuenta(int Id, HttpClient Http)
    {
        /// <summary>Primera categoría activa del tipo pedido (se crean solas al consultarlas).</summary>
        public async Task<int> CategoriaAsync(string tipo = "G") =>
            (await Http.GetFromJsonAsync<List<Models.CategoriaResponse>>("/api/categorias"))!.First(c => c.Tipo == tipo).IdCategoria;
    }

    public sealed class CorreoFalso : ICorreoService
    {
        public bool Fallar { get; set; }

        public Task EnviarRecuperacionAsync(string correo, string nombre, string enlace, CancellationToken cancellationToken) => Responder();

        public Task EnviarSolicitudAtendidaAsync(string correo, string nombre, int idSolicitud, string titulo, string solucion,
            CancellationToken cancellationToken) => Responder();

        private Task Responder() => Fallar ? Task.FromException(new IOException("SMTP caído")) : Task.CompletedTask;
    }

    public sealed class GeminiFalso : IGeminiService
    {
        public ResultadoIA Resultado { get; set; } = new("OK", ErrorGemini.Ninguno);
        public bool Habilitado => true;
        public string Modelo => "prueba";

        public Task<ResultadoIA> GenerarAsync(string instruccionSistema, IReadOnlyList<MensajeIA> mensajes,
            CancellationToken cancellationToken = default) => Task.FromResult(Resultado);
    }
}

// Una sola base para todas las clases SQL; dentro de la colección corren en serie.
[CollectionDefinition("sql")]
public sealed class ColeccionSql : ICollectionFixture<ApiSqlFixture>;
