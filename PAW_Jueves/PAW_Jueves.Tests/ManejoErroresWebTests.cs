using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using PAW_Jueves.Middleware;

namespace PAW_Jueves.Tests;

public class ManejoErroresWebTests
{
    private static async Task<(DefaultHttpContext Http, string Cuerpo)> Ejecutar(Exception error, Action<HttpRequest> configurar)
    {
        var http = new DefaultHttpContext();
        http.Response.Body = new MemoryStream();
        configurar(http.Request);
        var middleware = new ManejoErroresMiddleware(_ => throw error, NullLogger<ManejoErroresMiddleware>.Instance);
        await middleware.InvokeAsync(http);
        http.Response.Body.Position = 0;
        return (http, await new StreamReader(http.Response.Body).ReadToEndAsync());
    }

    [Fact]
    public async Task Fetch_ApiApagada_Responde502ConMensaje()
    {
        var (http, cuerpo) = await Ejecutar(new HttpRequestException("detalle privado"),
            r => r.Headers["Sec-Fetch-Dest"] = "empty");
        Assert.Equal(502, http.Response.StatusCode);
        Assert.Contains("API", cuerpo);
        Assert.DoesNotContain("detalle privado", cuerpo);
    }

    [Fact]
    public async Task Fetch_ErrorGenerico_Responde500()
    {
        var (http, _) = await Ejecutar(new InvalidOperationException("x"), r => r.Headers.Accept = "application/json");
        Assert.Equal(500, http.Response.StatusCode);
    }

    [Fact]
    public async Task Fetch_Timeout_Responde504()
    {
        var (http, _) = await Ejecutar(new TaskCanceledException(), r => r.Headers["Sec-Fetch-Dest"] = "empty");
        Assert.Equal(504, http.Response.StatusCode);
    }

    [Fact]
    public async Task Pagina_Normal_RelanzaParaElExceptionHandler()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Ejecutar(new InvalidOperationException("x"), r => r.Headers["Sec-Fetch-Dest"] = "document"));
    }
}
