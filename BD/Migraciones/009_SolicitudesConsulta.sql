-- Migración 009: consulta de solicitudes y registrar devuelve el id (commits del profesor del 26-nov).
-- sp_RegistrarSolicitud ahora devuelve IdSolicitud (0 si no hay administradores activos), así la WEB
-- puede guardar el PDF con ese id. Idempotente, como las anteriores.
USE [JN_BD]
GO

CREATE OR ALTER PROCEDURE dbo.sp_RegistrarSolicitud
    @Titulo NVARCHAR(200), @Descripcion NVARCHAR(4000), @IdUsuarioRegular INT
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @IdUsuarioAdmin INT;

    -- Reparte la carga: el administrador activo con menos solicitudes abiertas (empate al azar).
    SELECT TOP 1 @IdUsuarioAdmin = U.IdUsuario
    FROM dbo.Usuario U
    LEFT JOIN dbo.Solicitud S ON S.IdUsuarioAdmin = U.IdUsuario AND S.IdEstado = 1
    WHERE U.IdRol = 2 AND U.Estado = 1
    GROUP BY U.IdUsuario
    ORDER BY COUNT(S.IdSolicitud), NEWID();

    -- Sin administradores devuelve 0 en vez de THROW: la API responde 422 con un mensaje claro
    -- (el middleware trataría el THROW como "no se pudo conectar con la BD").
    IF @IdUsuarioAdmin IS NULL
    BEGIN
        SELECT 0 AS IdSolicitud;
        RETURN;
    END

    INSERT dbo.Solicitud (Titulo, Descripcion, FechaRegistro, IdUsuarioRegular, IdUsuarioAdmin, IdEstado)
    VALUES (@Titulo, @Descripcion, SYSUTCDATETIME(), @IdUsuarioRegular, @IdUsuarioAdmin, 1);

    SELECT CAST(SCOPE_IDENTITY() AS INT) AS IdSolicitud;
END
GO

CREATE OR ALTER PROCEDURE dbo.sp_ConsultarSolicitudesUsuario
    @IdUsuario INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT S.IdSolicitud, S.Titulo, S.Descripcion, S.FechaRegistro, S.FechaFinalizacion, S.Solucion,
           S.IdEstado, SE.NombreEstado, U.NombreCompleto AS NombreAdmin
    FROM dbo.Solicitud S
    INNER JOIN dbo.Usuario U ON U.IdUsuario = S.IdUsuarioAdmin
    INNER JOIN dbo.SolicitudEstado SE ON SE.IdEstado = S.IdEstado
    WHERE S.IdUsuarioRegular = @IdUsuario
    ORDER BY S.FechaRegistro DESC;
END
GO

-- Una solicitud, solo si es del usuario (la WEB lo usa antes de entregar el PDF).
CREATE OR ALTER PROCEDURE dbo.sp_ConsultarSolicitud
    @IdSolicitud INT, @IdUsuario INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT S.IdSolicitud, S.Titulo, S.Descripcion, S.FechaRegistro, S.FechaFinalizacion, S.Solucion,
           S.IdEstado, SE.NombreEstado, U.NombreCompleto AS NombreAdmin
    FROM dbo.Solicitud S
    INNER JOIN dbo.Usuario U ON U.IdUsuario = S.IdUsuarioAdmin
    INNER JOIN dbo.SolicitudEstado SE ON SE.IdEstado = S.IdEstado
    WHERE S.IdSolicitud = @IdSolicitud AND S.IdUsuarioRegular = @IdUsuario;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersion WHERE Version = 9)
    INSERT dbo.SchemaVersion (Version, Descripcion) VALUES (9, N'Consulta de solicitudes y id al registrar');
GO
