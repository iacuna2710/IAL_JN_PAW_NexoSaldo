using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using PAW_Jueves_API.Models;

namespace PAW_Jueves_API.Services;

public sealed class RecuperacionStore(IConfiguration configuration) : IRecuperacionStore
{
    private SqlConnection Conexion() => new(configuration["Variables:ConnectionString"]);

    public async Task<UsuarioResponse?> BuscarAsync(string correo, CancellationToken cancellationToken)
    {
        await using var conexion = Conexion();
        return await conexion.QueryFirstOrDefaultAsync<UsuarioResponse>(new CommandDefinition(
            "sp_ConsultarCorreo", new { CorreoElectronico = correo }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
    }

    public async Task GuardarAsync(string huella, int idUsuario, DateTime vence, CancellationToken cancellationToken)
    {
        await using var conexion = Conexion();
        await conexion.ExecuteAsync(new CommandDefinition("sp_GuardarRecuperacion",
            new { Huella = huella, IdUsuario = idUsuario, Vence = vence }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
    }

    public async Task<bool> ConsumirAsync(string huella, int idUsuario, string hash, CancellationToken cancellationToken)
    {
        await using var conexion = Conexion();
        return await conexion.ExecuteScalarAsync<bool>(new CommandDefinition("sp_RestablecerContrasenna",
            new { Huella = huella, IdUsuario = idUsuario, Contrasenna = hash }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
    }
}
