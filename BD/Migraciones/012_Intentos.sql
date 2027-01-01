-- Migración 012: clave por intento. Si el mismo formulario llega dos veces (doble clic, red cortada),
-- el segundo envío devuelve el registro ya creado en vez de duplicarlo. Idempotente.
-- Es una tabla aparte y no un índice filtrado en Movimiento: sqlcmd crea los procedimientos con
-- QUOTED_IDENTIFIER OFF y SQL Server rechaza escrituras así en tablas con índices filtrados.
USE [JN_BD]
GO

IF OBJECT_ID(N'dbo.Intento', N'U') IS NULL
    CREATE TABLE dbo.Intento
    (
        IdUsuario   INT              NOT NULL CONSTRAINT FK_Intento_Usuario REFERENCES dbo.Usuario (IdUsuario),
        Clave       UNIQUEIDENTIFIER NOT NULL,
        Huella      BINARY(32)       NOT NULL, -- SHA-256 de los datos: la misma clave no sirve para otros datos
        IdResultado INT              NOT NULL,
        Fecha       DATETIME2(0)     NOT NULL CONSTRAINT DF_Intento_Fecha DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_Intento PRIMARY KEY (IdUsuario, Clave)
    );
GO

-- Devuelve el id y si ya existía. Id = -1: la clave ya se usó con otros datos.
CREATE OR ALTER PROCEDURE dbo.sp_CrearMovimiento
    @IdUsuario   INT,
    @IdCategoria INT,
    @Tipo        CHAR(1),
    @Monto       DECIMAL(18, 2),
    @Fecha       DATE,
    @Descripcion NVARCHAR(250) = NULL,
    @Clave       UNIQUEIDENTIFIER = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON; -- cualquier error deshace las dos escrituras

    DECLARE @Id INT, @Previa BINARY(32);
    DECLARE @Huella BINARY(32) = HASHBYTES('SHA2_256',
        CONCAT(N'Movimiento|', @IdCategoria, N'|', @Tipo, N'|', @Monto, N'|', CONVERT(CHAR(8), @Fecha, 112), N'|', @Descripcion));

    BEGIN TRANSACTION;

    IF @Clave IS NOT NULL
    BEGIN
        -- UPDLOCK + HOLDLOCK: un envío simultáneo con la misma clave espera aquí a que termine el primero
        SELECT @Id = IdResultado, @Previa = Huella
        FROM dbo.Intento WITH (UPDLOCK, HOLDLOCK)
        WHERE IdUsuario = @IdUsuario AND Clave = @Clave;

        IF @Id IS NOT NULL
        BEGIN
            COMMIT;
            SELECT CASE WHEN @Previa = @Huella THEN @Id ELSE -1 END AS IdMovimiento, CAST(1 AS BIT) AS Repetido;
            RETURN;
        END
    END

    INSERT INTO dbo.Movimiento (IdUsuario, IdCategoria, Tipo, Monto, Fecha, Descripcion)
    VALUES (@IdUsuario, @IdCategoria, @Tipo, @Monto, @Fecha, NULLIF(LTRIM(RTRIM(@Descripcion)), ''));
    SET @Id = SCOPE_IDENTITY();

    IF @Clave IS NOT NULL
        INSERT dbo.Intento (IdUsuario, Clave, Huella, IdResultado) VALUES (@IdUsuario, @Clave, @Huella, @Id);

    COMMIT;
    SELECT @Id AS IdMovimiento, CAST(0 AS BIT) AS Repetido;
END
GO

-- Igual que en la 009 (Id = 0: no hay administradores activos), más la clave por intento (Id = -1).
CREATE OR ALTER PROCEDURE dbo.sp_RegistrarSolicitud
    @Titulo NVARCHAR(200), @Descripcion NVARCHAR(4000), @IdUsuarioRegular INT, @Clave UNIQUEIDENTIFIER = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Id INT, @Previa BINARY(32), @IdUsuarioAdmin INT;
    -- NVARCHAR(MAX): sin el CAST, CONCAT cortaría el texto en 4000 caracteres
    DECLARE @Huella BINARY(32) = HASHBYTES('SHA2_256', CONCAT(CAST(N'Solicitud|' AS NVARCHAR(MAX)), @Titulo, N'|', @Descripcion));

    BEGIN TRANSACTION;

    IF @Clave IS NOT NULL
    BEGIN
        SELECT @Id = IdResultado, @Previa = Huella
        FROM dbo.Intento WITH (UPDLOCK, HOLDLOCK)
        WHERE IdUsuario = @IdUsuarioRegular AND Clave = @Clave;

        IF @Id IS NOT NULL
        BEGIN
            COMMIT;
            SELECT CASE WHEN @Previa = @Huella THEN @Id ELSE -1 END AS IdSolicitud, CAST(1 AS BIT) AS Repetido;
            RETURN;
        END
    END

    -- Reparte la carga: el administrador activo con menos solicitudes abiertas (empate al azar).
    SELECT TOP 1 @IdUsuarioAdmin = U.IdUsuario
    FROM dbo.Usuario U
    LEFT JOIN dbo.Solicitud S ON S.IdUsuarioAdmin = U.IdUsuario AND S.IdEstado = 1
    WHERE U.IdRol = 2 AND U.Estado = 1
    GROUP BY U.IdUsuario
    ORDER BY COUNT(S.IdSolicitud), NEWID();

    IF @IdUsuarioAdmin IS NULL
    BEGIN
        COMMIT;
        SELECT 0 AS IdSolicitud, CAST(0 AS BIT) AS Repetido;
        RETURN;
    END

    INSERT dbo.Solicitud (Titulo, Descripcion, FechaRegistro, IdUsuarioRegular, IdUsuarioAdmin, IdEstado)
    VALUES (@Titulo, @Descripcion, SYSUTCDATETIME(), @IdUsuarioRegular, @IdUsuarioAdmin, 1);
    SET @Id = SCOPE_IDENTITY();

    IF @Clave IS NOT NULL
        INSERT dbo.Intento (IdUsuario, Clave, Huella, IdResultado) VALUES (@IdUsuarioRegular, @Clave, @Huella, @Id);

    COMMIT;
    SELECT @Id AS IdSolicitud, CAST(0 AS BIT) AS Repetido;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersion WHERE Version = 12)
    INSERT dbo.SchemaVersion (Version, Descripcion) VALUES (12, N'Clave por intento en movimientos y solicitudes');
GO
