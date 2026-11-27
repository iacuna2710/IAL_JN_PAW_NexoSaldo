using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;

namespace PAW_Jueves_API.Services;

public sealed class RegistroErrorService(IConfiguration configuration) : IRegistroErrorService
{
    public async Task RegistrarAsync(int? idUsuario, Exception error, string origen, CancellationToken cancellationToken)
    {
        // El registro no debe prolongar indefinidamente un error causado por una BD caída.
        var cadena = new SqlConnectionStringBuilder(configuration["Variables:ConnectionString"]) { ConnectTimeout = 3 };
        await using var conexion = new SqlConnection(cadena.ConnectionString);
        await conexion.ExecuteAsync(new CommandDefinition("sp_RegistrarError",
            new { IdUsuario = idUsuario, Error = error.ToString(), Origen = origen[..Math.Min(origen.Length, 500)] },
            commandType: CommandType.StoredProcedure, commandTimeout: 3, cancellationToken: cancellationToken));
    }
}
