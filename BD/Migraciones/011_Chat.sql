-- Migración 011: chat entre el usuario y el administrador asignado a una solicitud. Idempotente.
USE [JN_BD]
GO

IF OBJECT_ID(N'dbo.Mensaje', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Mensaje
    (
        IdMensaje   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Mensaje PRIMARY KEY,
        IdSolicitud INT NOT NULL CONSTRAINT FK_Mensaje_Solicitud REFERENCES dbo.Solicitud (IdSolicitud),
        IdUsuario   INT NOT NULL CONSTRAINT FK_Mensaje_Usuario REFERENCES dbo.Usuario (IdUsuario),
        Mensaje     NVARCHAR(2000) NOT NULL,
        FechaHora   DATETIME2 NOT NULL CONSTRAINT DF_Mensaje_FechaHora DEFAULT SYSUTCDATETIME()
    );
    CREATE INDEX IX_Mensaje_Solicitud ON dbo.Mensaje (IdSolicitud, IdMensaje);
END
GO

-- Historial: solo si quien pregunta creó la solicitud o la tiene asignada.
CREATE OR ALTER PROCEDURE dbo.sp_ConsultarMensajes
    @IdSolicitud INT, @IdUsuario INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT M.IdMensaje, M.IdSolicitud, M.IdUsuario, U.NombreCompleto AS NombreUsuario, M.Mensaje, M.FechaHora
    FROM dbo.Mensaje M
    INNER JOIN dbo.Solicitud S ON S.IdSolicitud = M.IdSolicitud
    INNER JOIN dbo.Usuario U ON U.IdUsuario = M.IdUsuario
    WHERE M.IdSolicitud = @IdSolicitud
      AND (S.IdUsuarioRegular = @IdUsuario OR S.IdUsuarioAdmin = @IdUsuario)
    ORDER BY M.IdMensaje;
END
GO

-- Guarda el mensaje solo si es participante y la solicitud sigue abierta. Sin filas = no se guardó.
CREATE OR ALTER PROCEDURE dbo.sp_RegistrarMensaje
    @IdSolicitud INT, @IdUsuario INT, @Mensaje NVARCHAR(2000)
AS
BEGIN
    SET NOCOUNT ON;
    INSERT dbo.Mensaje (IdSolicitud, IdUsuario, Mensaje)
    SELECT S.IdSolicitud, @IdUsuario, @Mensaje
    FROM dbo.Solicitud S
    WHERE S.IdSolicitud = @IdSolicitud AND S.IdEstado = 1
      AND (S.IdUsuarioRegular = @IdUsuario OR S.IdUsuarioAdmin = @IdUsuario);

    IF @@ROWCOUNT = 0 RETURN;

    SELECT M.IdMensaje, M.IdSolicitud, M.IdUsuario, U.NombreCompleto AS NombreUsuario, M.Mensaje, M.FechaHora,
           CASE WHEN S.IdUsuarioRegular = @IdUsuario THEN S.IdUsuarioAdmin ELSE S.IdUsuarioRegular END AS IdDestinatario
    FROM dbo.Mensaje M
    INNER JOIN dbo.Solicitud S ON S.IdSolicitud = M.IdSolicitud
    INNER JOIN dbo.Usuario U ON U.IdUsuario = M.IdUsuario
    WHERE M.IdMensaje = SCOPE_IDENTITY();
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersion WHERE Version = 11)
    INSERT dbo.SchemaVersion (Version, Descripcion) VALUES (11, N'Chat de las solicitudes de soporte');
GO
