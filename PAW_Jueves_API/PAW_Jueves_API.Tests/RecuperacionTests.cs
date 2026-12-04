using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using PAW_Jueves_API.Models;
using PAW_Jueves_API.Services;

namespace PAW_Jueves_API.Tests;

public class RecuperacionTests
{
    private static IConfiguration Configuracion() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Recuperacion:Clave"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)),
        ["Variables:LinkForgot"] = "https://nexosaldo.example/Home/ChangePassword/"
    }).Build();

    [Fact]
    public void Token_ValidoAlteradoVencidoYOtraClave()
    {
        var password = new PasswordService(Configuracion());
        var token = password.Cifrar("15", TimeSpan.FromHours(1));
        Assert.Equal("15", password.Descifrar(token));
        var alterado = (token[0] == 'A' ? "B" : "A") + token[1..];
        Assert.Empty(password.Descifrar(alterado));
        Assert.Empty(password.Descifrar(password.Cifrar("15", TimeSpan.FromMinutes(-1))));
        Assert.Empty(password.Descifrar("incorrecto"));
        Assert.Empty(new PasswordService(Configuracion()).Descifrar(token));
    }

    [Fact]
    public void SinClave_NoUsaSecretoPredeterminado()
    {
        var password = new PasswordService(new ConfigurationBuilder().Build());
        Assert.Throws<InvalidOperationException>(() => password.Cifrar("1", TimeSpan.FromHours(1)));
    }

    [Fact]
    public async Task FlujoCompleto_GuardaHuellaYHash_YRechazaReutilizacion()
    {
        var config = Configuracion();
        var store = new StoreFalso();
        var correo = new CorreoFalso();
        var servicio = new RecuperacionService(store, new PasswordService(config), new HashService(), correo, config);
        await servicio.SolicitarAsync("ana@example.com", default);
        var token = correo.Enlace!.Split('/')[^1];
        Assert.Equal(64, store.Huella!.Length);
        Assert.DoesNotContain(token, store.Huella);
        Assert.True(await servicio.RestablecerAsync(token, "NuevaClave123", default));
        Assert.Equal(ResultadoVerificacion.Correcta, new HashService().Verificar("NuevaClave123", store.Hash!));
        Assert.False(await servicio.RestablecerAsync(token, "OtraClave123", default));
        Assert.False(await servicio.RestablecerAsync("alterado", "OtraClave123", default));
    }

    [Fact]
    public async Task FalloSmtp_SePropaga_SinConfirmarExito()
    {
        var config = Configuracion();
        var correo = new CorreoFalso { Fallar = true };
        var servicio = new RecuperacionService(new StoreFalso(), new PasswordService(config), new HashService(), correo, config);
        await Assert.ThrowsAsync<IOException>(() => servicio.SolicitarAsync("ana@example.com", default));
    }

    [Fact]
    public async Task CorreoDesconocido_NoGeneraTokenNiCorreo()
    {
        var config = Configuracion();
        var store = new StoreFalso { Existe = false };
        var correo = new CorreoFalso();
        await new RecuperacionService(store, new PasswordService(config), new HashService(), correo, config)
            .SolicitarAsync("desconocido@example.com", default);
        Assert.Null(store.Huella);
        Assert.Null(correo.Enlace);
    }

    [Fact]
    public void Modelo_RechazaConfirmacionDiferente()
    {
        var model = new ChangePasswordRequestModel { Token = "token", ContrasennaNueva = "ClaveValida123", ConfirmarContrasenna = "OtraClave123" };
        var resultados = new List<ValidationResult>();
        Assert.False(Validator.TryValidateObject(model, new ValidationContext(model), resultados, true));
        Assert.Contains(resultados, r => r.MemberNames.Contains(nameof(model.ConfirmarContrasenna)));
    }

    private sealed class CorreoFalso : ICorreoService
    {
        public string? Enlace { get; private set; }
        public bool Fallar { get; init; }
        public async Task EnviarRecuperacionAsync(string correo, string nombre, string enlace, CancellationToken cancellationToken)
        {
            await Task.Yield(); // Detecta también llamadas no esperadas con await.
            if (Fallar) throw new IOException("SMTP no disponible");
            Enlace = enlace;
        }

        public Task EnviarSolicitudAtendidaAsync(string correo, string nombre, int idSolicitud, string titulo, string solucion,
            CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class StoreFalso : IRecuperacionStore
    {
        public bool Existe { get; init; } = true;
        public string? Huella { get; private set; }
        public string? Hash { get; private set; }
        public Task<UsuarioResponse?> BuscarAsync(string correo, CancellationToken cancellationToken) =>
            Task.FromResult(Existe ? new UsuarioResponse { IdUsuario = 15, NombreCompleto = "Ana" } : null);
        public Task GuardarAsync(string huella, int idUsuario, DateTime vence, CancellationToken cancellationToken)
        {
            Huella = huella;
            return Task.CompletedTask;
        }
        public Task<bool> ConsumirAsync(string huella, int idUsuario, string hash, CancellationToken cancellationToken)
        {
            if (huella != Huella || Hash != null) return Task.FromResult(false);
            Hash = hash;
            return Task.FromResult(true);
        }
    }
}
