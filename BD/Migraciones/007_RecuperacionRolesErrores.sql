USE [JN_BD]
GO

IF OBJECT_ID('dbo.Rol', 'U') IS NULL
    CREATE TABLE dbo.Rol (IdRol SMALLINT NOT NULL PRIMARY KEY, NombreRol NVARCHAR(100) NOT NULL UNIQUE);
IF NOT EXISTS (SELECT 1 FROM dbo.Rol WHERE IdRol = 1)
    INSERT dbo.Rol VALUES (1, N'Usuario');
IF NOT EXISTS (SELECT 1 FROM dbo.Rol WHERE IdRol = 2)
    INSERT dbo.Rol VALUES (2, N'Administrador');
IF COL_LENGTH('dbo.Usuario', 'IdRol') IS NULL
    ALTER TABLE dbo.Usuario ADD IdRol SMALLINT NOT NULL CONSTRAINT DF_Usuario_IdRol DEFAULT (1);
GO
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_Usuario_Rol')
    ALTER TABLE dbo.Usuario ADD CONSTRAINT FK_Usuario_Rol FOREIGN KEY (IdRol) REFERENCES dbo.Rol(IdRol);
GO

CREATE OR ALTER PROCEDURE dbo.sp_ConsultarCredenciales
    @CorreoElectronico NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT U.IdUsuario, U.NombreCompleto, U.CorreoElectronico, U.Contrasenna,
           U.FotoPerfil, U.Moneda, U.IdRol, R.NombreRol
    FROM dbo.Usuario U INNER JOIN dbo.Rol R ON R.IdRol = U.IdRol
    WHERE U.CorreoElectronico = @CorreoElectronico AND U.Estado = 1;
END
GO

IF OBJECT_ID('dbo.RecuperacionAcceso', 'U') IS NULL
    CREATE TABLE dbo.RecuperacionAcceso (
        Huella CHAR(64) NOT NULL PRIMARY KEY,
        IdUsuario INT NOT NULL REFERENCES dbo.Usuario(IdUsuario),
        Vence DATETIME2 NOT NULL,
        Consumido BIT NOT NULL CONSTRAINT DF_Recuperacion_Consumido DEFAULT (0)
    );
GO
CREATE OR ALTER PROCEDURE dbo.sp_GuardarRecuperacion
    @Huella CHAR(64), @IdUsuario INT, @Vence DATETIME2
AS
BEGIN
    SET NOCOUNT ON;
    DELETE dbo.RecuperacionAcceso WHERE Vence < DATEADD(DAY, -1, SYSUTCDATETIME());
    INSERT dbo.RecuperacionAcceso (Huella, IdUsuario, Vence) VALUES (@Huella, @IdUsuario, @Vence);
END
GO
CREATE OR ALTER PROCEDURE dbo.sp_RestablecerContrasenna
    @Huella CHAR(64), @IdUsuario INT, @Contrasenna NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        -- El bloqueo impide que dos solicitudes consuman el mismo enlace.
        UPDATE dbo.RecuperacionAcceso WITH (UPDLOCK)
        SET Consumido = 1
        WHERE Huella = @Huella AND IdUsuario = @IdUsuario AND Consumido = 0
          AND Vence > SYSUTCDATETIME();
        IF @@ROWCOUNT = 0
        BEGIN
            ROLLBACK;
            SELECT CAST(0 AS BIT);
            RETURN;
        END;
        UPDATE dbo.Usuario SET Contrasenna = @Contrasenna WHERE IdUsuario = @IdUsuario AND Estado = 1;
        IF @@ROWCOUNT = 0
        BEGIN
            ROLLBACK;
            SELECT CAST(0 AS BIT);
            RETURN;
        END;
        -- Un reset invalida también los demás enlaces pendientes de ese usuario.
        UPDATE dbo.RecuperacionAcceso SET Consumido = 1 WHERE IdUsuario = @IdUsuario AND Consumido = 0;
        COMMIT;
        SELECT CAST(1 AS BIT);
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END
GO

IF OBJECT_ID('dbo.Error', 'U') IS NULL
    CREATE TABLE dbo.Error (
        IdError BIGINT IDENTITY PRIMARY KEY,
        IdUsuario INT NULL,
        Error NVARCHAR(MAX) NOT NULL,
        FechaHora DATETIME2 NOT NULL,
        Origen NVARCHAR(500) NOT NULL
    );
GO
CREATE OR ALTER PROCEDURE dbo.sp_RegistrarError
    @IdUsuario INT = NULL, @Error NVARCHAR(MAX), @Origen NVARCHAR(500)
AS
BEGIN
    SET NOCOUNT ON;
    INSERT dbo.Error (IdUsuario, Error, FechaHora, Origen)
    VALUES (@IdUsuario, @Error, SYSUTCDATETIME(), @Origen);
END
GO
IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersion WHERE Version = 7)
    INSERT dbo.SchemaVersion (Version, Descripcion) VALUES (7, N'Recuperación de acceso de uso único, roles y errores');
GO
