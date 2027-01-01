using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace PAW_Jueves_API.Services;

/// <summary>La API está lista si puede consultar la base. La excepción la registra el framework, no sale al cliente.</summary>
public sealed class SaludSql(IConfiguration configuration) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await using var conexion = new SqlConnection(configuration["Variables:ConnectionString"]);
        await conexion.ExecuteScalarAsync(new CommandDefinition("SELECT MAX(Version) FROM dbo.SchemaVersion", cancellationToken: cancellationToken));
        return HealthCheckResult.Healthy();
    }
}
