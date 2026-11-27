-- Migración 008: solicitudes de soporte (tickets), tomadas del Respaldo.sql del profesor.
-- Cada solicitud se asigna al Administrador (IdRol = 2) con menos solicitudes abiertas.
-- Idempotente, como las anteriores.
USE [JN_BD]
GO

IF OBJECT_ID('dbo.SolicitudEstado', 'U') IS NULL
    CREATE TABLE dbo.SolicitudEstado (
        IdEstado INT NOT NULL PRIMARY KEY,
        NombreEstado NVARCHAR(200) NOT NULL UNIQUE
    );
IF NOT EXISTS (SELECT 1 FROM dbo.SolicitudEstado WHERE IdEstado = 1) INSERT dbo.SolicitudEstado VALUES (1, N'Abierto');
IF NOT EXISTS (SELECT 1 FROM dbo.SolicitudEstado WHERE IdEstado = 2) INSERT dbo.SolicitudEstado VALUES (2, N'Atendido');
IF NOT EXISTS (SELECT 1 FROM dbo.SolicitudEstado WHERE IdEstado = 3) INSERT dbo.SolicitudEstado VALUES (3, N'Cancelado');
GO

IF OBJECT_ID('dbo.Solicitud', 'U') IS NULL
    CREATE TABLE dbo.Solicitud (
        IdSolicitud INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        Titulo NVARCHAR(200) NOT NULL,
        Descripcion NVARCHAR(4000) NOT NULL,
        FechaRegistro DATETIME2 NOT NULL,
        FechaFinalizacion DATETIME2 NULL,
        IdUsuarioRegular INT NOT NULL CONSTRAINT FK_Solicitud_UsuarioRegular REFERENCES dbo.Usuario(IdUsuario),
        IdUsuarioAdmin INT NOT NULL CONSTRAINT FK_Solicitud_UsuarioAdmin REFERENCES dbo.Usuario(IdUsuario),
        IdEstado INT NOT NULL CONSTRAINT FK_Solicitud_SolicitudEstado REFERENCES dbo.SolicitudEstado(IdEstado),
        Solucion NVARCHAR(4000) NULL
    );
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

    IF @IdUsuarioAdmin IS NULL
        THROW 50008, N'No hay administradores activos para atender la solicitud.', 1;

    INSERT dbo.Solicitud (Titulo, Descripcion, FechaRegistro, IdUsuarioRegular, IdUsuarioAdmin, IdEstado)
    VALUES (@Titulo, @Descripcion, SYSUTCDATETIME(), @IdUsuarioRegular, @IdUsuarioAdmin, 1);
END
GO

CREATE OR ALTER PROCEDURE dbo.sp_CancelarSolicitud
    @IdSolicitud INT, @IdUsuarioRegular INT
AS
BEGIN
    -- Sin SET NOCOUNT: la API usa las filas afectadas (0 = no existe, no es suya o ya no está abierta).
    UPDATE dbo.Solicitud
    SET IdEstado = 3, FechaFinalizacion = SYSUTCDATETIME(), Solucion = N'Solicitud cancelada por el usuario'
    WHERE IdSolicitud = @IdSolicitud AND IdUsuarioRegular = @IdUsuarioRegular AND IdEstado = 1;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersion WHERE Version = 8)
    INSERT dbo.SchemaVersion (Version, Descripcion) VALUES (8, N'Solicitudes de soporte (tickets)');
GO
