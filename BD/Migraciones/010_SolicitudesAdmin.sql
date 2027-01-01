-- Migración 010: el administrador atiende las solicitudes que tiene asignadas (estado 2 = Atendido,
-- con su solución y fecha de finalización). Idempotente, como las anteriores.
USE [JN_BD]
GO

-- Solicitudes asignadas a un administrador: primero las abiertas, luego las más recientes.
CREATE OR ALTER PROCEDURE dbo.sp_ConsultarSolicitudesAdmin
    @IdUsuarioAdmin INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT S.IdSolicitud, S.Titulo, S.Descripcion, S.FechaRegistro, S.FechaFinalizacion, S.Solucion,
           S.IdEstado, SE.NombreEstado, A.NombreCompleto AS NombreAdmin, U.NombreCompleto AS NombreUsuario
    FROM dbo.Solicitud S
    INNER JOIN dbo.Usuario A ON A.IdUsuario = S.IdUsuarioAdmin
    INNER JOIN dbo.Usuario U ON U.IdUsuario = S.IdUsuarioRegular
    INNER JOIN dbo.SolicitudEstado SE ON SE.IdEstado = S.IdEstado
    WHERE S.IdUsuarioAdmin = @IdUsuarioAdmin
    ORDER BY CASE WHEN S.IdEstado = 1 THEN 0 ELSE 1 END, S.FechaRegistro DESC;
END
GO

-- Una solicitud, si el usuario es quien la creó o el administrador asignado (para el detalle y el PDF).
CREATE OR ALTER PROCEDURE dbo.sp_ConsultarSolicitud
    @IdSolicitud INT, @IdUsuario INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT S.IdSolicitud, S.Titulo, S.Descripcion, S.FechaRegistro, S.FechaFinalizacion, S.Solucion,
           S.IdEstado, SE.NombreEstado, A.NombreCompleto AS NombreAdmin, U.NombreCompleto AS NombreUsuario
    FROM dbo.Solicitud S
    INNER JOIN dbo.Usuario A ON A.IdUsuario = S.IdUsuarioAdmin
    INNER JOIN dbo.Usuario U ON U.IdUsuario = S.IdUsuarioRegular
    INNER JOIN dbo.SolicitudEstado SE ON SE.IdEstado = S.IdEstado
    WHERE S.IdSolicitud = @IdSolicitud
      AND (S.IdUsuarioRegular = @IdUsuario OR S.IdUsuarioAdmin = @IdUsuario);
END
GO

CREATE OR ALTER PROCEDURE dbo.sp_AtenderSolicitud
    @IdSolicitud INT, @IdUsuarioAdmin INT, @Solucion NVARCHAR(4000)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.Solicitud
    SET IdEstado = 2, FechaFinalizacion = SYSUTCDATETIME(), Solucion = @Solucion
    WHERE IdSolicitud = @IdSolicitud AND IdUsuarioAdmin = @IdUsuarioAdmin AND IdEstado = 1;

    -- Sin filas = no existe, no es suya o ya no está abierta. Si se atendió, devuelve a quién avisar por correo.
    IF @@ROWCOUNT = 0 RETURN;

    SELECT U.CorreoElectronico, U.NombreCompleto, S.Titulo
    FROM dbo.Solicitud S INNER JOIN dbo.Usuario U ON U.IdUsuario = S.IdUsuarioRegular
    WHERE S.IdSolicitud = @IdSolicitud;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersion WHERE Version = 10)
    INSERT dbo.SchemaVersion (Version, Descripcion) VALUES (10, N'Atención de solicitudes por el administrador');
GO
