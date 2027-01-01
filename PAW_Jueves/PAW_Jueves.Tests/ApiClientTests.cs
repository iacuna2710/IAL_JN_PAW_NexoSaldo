using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using PAW_Jueves.Services;

namespace PAW_Jueves.Tests;

public class ApiClientTests
{
    private sealed class Api(HttpStatusCode estado) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var respuesta = new HttpResponseMessage(estado) { Content = new StringContent("{}") };
            respuesta.Headers.Add("X-Correlation-Id", "abc123");
            return Task.FromResult(respuesta);
        }
    }

    private sealed class Registro : ILogger<ApiClient>
    {
        public List<string> Lineas { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lineas.Add(formatter(state, exception));
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, 1)]
    [InlineData(HttpStatusCode.NotFound, 0)]
    public async Task Solo5xx_RegistraLaCorrelacion_SinLaConsulta(HttpStatusCode estado, int lineas)
    {
        var log = new Registro();
        var cliente = new ApiClient(new HttpClient(new Api(estado)) { BaseAddress = new Uri("http://api/api/") }, new HttpContextAccessor(), log);

        await cliente.GetAsync<object>("movimientos?dato=privado");

        Assert.Equal(lineas, log.Lineas.Count);
        Assert.All(log.Lineas, l => { Assert.Contains("abc123", l); Assert.DoesNotContain("privado", l); });
    }
}
