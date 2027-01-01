using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using PAW_Jueves_API.Hubs;
using PAW_Jueves_API.Models;
using PAW_Jueves_API.Services;

namespace PAW_Jueves_API.Tests;

/// <summary>Chat con un cliente SignalR real contra el hub y la base temporal.</summary>
[Collection("sql")]
public class ChatHubIntegrationTests(ApiSqlFixture api) : IAsyncLifetime
{
    private ApiSqlFixture.Cuenta _usuario = null!, _admin = null!;
    private int _id;

    public async Task InitializeAsync()
    {
        if (api.Cadena == "") return;
        _usuario = await api.CuentaAsync();
        _admin = await api.CuentaAsync(idRol: 2);
        _id = await api.SqlAsync<int>("""
            INSERT dbo.Solicitud (Titulo, Descripcion, FechaRegistro, IdUsuarioRegular, IdUsuarioAdmin, IdEstado)
            VALUES ('Chat', 'Prueba', SYSUTCDATETIME(), @u, @a, 1); SELECT CAST(SCOPE_IDENTITY() AS INT);
            """, new { u = _usuario.Id, a = _admin.Id });
        api.Gemini.Resultado = new("OK", ErrorGemini.Ninguno);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<HubConnection> ConectarAsync(int idUsuario, string? token = null)
    {
        token ??= api.Fabrica.Services.GetRequiredService<ITokenService>().GenerarTicketChat(idUsuario);
        var conexion = new HubConnectionBuilder().WithUrl("http://localhost" + ChatHub.Ruta, o =>
        {
            o.Transports = HttpTransportType.LongPolling; // el servidor de pruebas en memoria no abre sockets
            o.HttpMessageHandlerFactory = _ => api.Fabrica.Server.CreateHandler();
            o.AccessTokenProvider = () => Task.FromResult<string?>(token);
        }).Build();
        await conexion.StartAsync();
        return conexion;
    }

    private Task<int> Guardados() => api.SqlAsync<int>("SELECT COUNT(*) FROM dbo.Mensaje WHERE IdSolicitud = @_id", new { _id });

    [SqlFact]
    public async Task UsuarioYAdmin_SeEscribenEnVivo_YQuedaElHistorial()
    {
        await using var usuario = await ConectarAsync(_usuario.Id);
        await using var admin = await ConectarAsync(_admin.Id);
        var alAdmin = new TaskCompletionSource<MensajeSolicitud>();
        var alUsuario = new TaskCompletionSource<MensajeSolicitud>();
        var aviso = new TaskCompletionSource<int>();
        admin.On<MensajeSolicitud>("Mensaje", m => { if (m.IdUsuario == _usuario.Id) alAdmin.TrySetResult(m); });
        admin.On<int>("NuevoMensaje", id => aviso.TrySetResult(id));
        usuario.On<MensajeSolicitud>("Mensaje", m => { if (m.IdUsuario == _admin.Id) alUsuario.TrySetResult(m); });
        await usuario.InvokeAsync("Unirse", _id);
        await admin.InvokeAsync("Unirse", _id);

        await usuario.InvokeAsync("Enviar", _id, "Hola, necesito ayuda");
        await admin.InvokeAsync("Enviar", _id, "Con gusto");

        Assert.Equal("Hola, necesito ayuda", (await alAdmin.Task.WaitAsync(TimeSpan.FromSeconds(10))).Mensaje);
        Assert.Equal("Con gusto", (await alUsuario.Task.WaitAsync(TimeSpan.FromSeconds(10))).Mensaje);
        Assert.Equal(_id, await aviso.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        var historial = await _usuario.Http.GetFromJsonAsync<List<MensajeSolicitud>>($"/api/chat/{_id}/mensajes");
        Assert.Equal(["Hola, necesito ayuda", "Con gusto"], historial!.Select(m => m.Mensaje));
    }

    [SqlTheory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task UnTercero_NoEntraNiEscribe(int idRol)
    {
        var tercero = await api.CuentaAsync(idRol);
        await using var conexion = await ConectarAsync(tercero.Id);

        await Assert.ThrowsAsync<HubException>(() => conexion.InvokeAsync("Unirse", _id));
        await Assert.ThrowsAsync<HubException>(() => conexion.InvokeAsync("Enviar", _id, "hola"));
        Assert.Equal(0, await Guardados());
    }

    [SqlFact]
    public async Task ElTokenDeSesion_NoAbreElChat()
    {
        var token = _usuario.Http.DefaultRequestHeaders.Authorization!.Parameter;
        await Assert.ThrowsAsync<HttpRequestException>(() => ConectarAsync(_usuario.Id, token));
    }

    [SqlFact]
    public async Task SolicitudCerrada_NoAceptaMensajes()
    {
        await api.SqlAsync<int>("UPDATE dbo.Solicitud SET IdEstado = 2 WHERE IdSolicitud = @_id", new { _id });
        await using var usuario = await ConectarAsync(_usuario.Id);

        await Assert.ThrowsAsync<HubException>(() => usuario.InvokeAsync("Enviar", _id, "hola"));
        Assert.Equal(0, await Guardados());
    }

    [SqlFact]
    public async Task Limites_VacioYMuyLargoSeRechazan_2000Pasa()
    {
        await using var usuario = await ConectarAsync(_usuario.Id);

        await Assert.ThrowsAsync<HubException>(() => usuario.InvokeAsync("Enviar", _id, "   "));
        await Assert.ThrowsAsync<HubException>(() => usuario.InvokeAsync("Enviar", _id, new string('a', 2001)));
        await usuario.InvokeAsync("Enviar", _id, new string('a', 2000));
        Assert.Equal(1, await Guardados());
    }

    [SqlTheory]
    [InlineData(null, ErrorGemini.LimiteCuota, 1)]     // sin cuota: el soporte sigue
    [InlineData("DEPORTES", ErrorGemini.Ninguno, 0)]   // moderado
    [InlineData(null, ErrorGemini.SinRespuesta, 0)]    // Gemini censuró el contenido
    public async Task Moderacion(string? texto, ErrorGemini error, int guardados)
    {
        api.Gemini.Resultado = new(texto, error);
        await using var usuario = await ConectarAsync(_usuario.Id);

        var envio = Record.ExceptionAsync(() => usuario.InvokeAsync("Enviar", _id, "hola"));
        Assert.Equal(guardados == 0, await envio is HubException);
        Assert.Equal(guardados, await Guardados());
    }
}
