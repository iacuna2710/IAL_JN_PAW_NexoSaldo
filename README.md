# Proyecto JN (PAW_Jueves)

Aplicación web de **gastos personales** hecha en ASP.NET Core 10:

- **PAW_Jueves**: WEB MVC (vistas Razor, plantilla Spark Admin). No se conecta a la BD: llama a la API.
- **PAW_Jueves_API**: API REST con Dapper y procedimientos almacenados sobre SQL Server. Autenticación con JWT.
- **BD**: respaldo inicial (`BD/Respaldo.sql`) y migraciones (`BD/Migraciones/*.sql`).

Funcionalidades: registro e inicio de sesión (BCrypt, JWT, límite de intentos), Mi cuenta (foto de perfil, datos),
Settings (contraseña, moneda, tema), bitácora de actividad, Lock Screen, categorías y movimientos con presupuestos
y alertas, dashboard con gráficos y un **asistente con IA (Gemini)**: chat y resumen del mes.

## 1. Base de datos

```bash
docker compose up -d db
docker compose up db-init
```

`db-init` restaura el respaldo si la BD no existe y después aplica **todas** las migraciones en orden
(son idempotentes: se pueden correr varias veces). Para ver la BD en SSMS: servidor `localhost,14330`, usuario `sa`.

La API en desarrollo (perfiles `http`, `https` y `Container` de Visual Studio) usa esa misma BD.

## 2. Clave de Gemini (asistente IA)

La clave **nunca** se escribe en el código ni en `appsettings.json`. Sin clave todo funciona menos el asistente,
que muestra "no configurado".

1. Cree una clave gratis en [Google AI Studio](https://aistudio.google.com/apikey).
2. Guárdela según cómo ejecute la API:

   **Visual Studio o `dotnet run`** (también sirve para el perfil Container, que monta los user-secrets):

   ```bash
   dotnet user-secrets set "Gemini:ApiKey" "SU_CLAVE" --project PAW_Jueves_API/PAW_Jueves_API
   ```

   Queda en su perfil de Windows (`%APPDATA%\Microsoft\UserSecrets\...`), fuera del repositorio.

   **docker-compose**: copie `.env.example` como `.env` y complete `GEMINI_API_KEY`. El archivo `.env` está en `.gitignore`.

3. Reinicie la API.

El modelo se cambia sin tocar código con `Gemini:Modelo` (por defecto `gemini-flash-lite-latest`, un alias que
Google actualiza solo). Si el asistente dice que Gemini está saturado (503) o sin cuota (429), pruebe otro modelo
disponible para su clave, por ejemplo `gemini-3.5-flash` o `gemini-3.1-flash-lite`:

```bash
dotnet user-secrets set "Gemini:Modelo" "NOMBRE_DEL_MODELO" --project PAW_Jueves_API/PAW_Jueves_API
```

**Privacidad:** a Gemini solo se envían totales agregados del mes (por categoría), nunca el nombre, correo,
identificación ni las descripciones de los movimientos. En el plan gratuito Google puede usar las consultas
para mejorar sus productos.

## 3. Ejecutar

Antes de la primera vez, cree la clave que firma las sesiones (JWT). Sin ella la API no arranca. Cada equipo usa la suya:

```powershell
$b = New-Object byte[] 64; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); $clave = [Convert]::ToBase64String($b)
dotnet user-secrets set "Jwt:Clave" $clave --project PAW_Jueves_API/PAW_Jueves_API
```

Para Docker, copie `.env.example` como `.env` y ponga en `JWT_CLAVE` una clave generada igual (`$clave` la muestra).

- **Visual Studio**: abra las dos soluciones e inicie la API y la WEB (perfil `https` o `Container`).
- **Todo con Docker**: `docker compose up --build` → https://localhost:7280 (http://localhost:5051 redirige).
  La API no se publica; para usar `/scalar`, ejecútela con Visual Studio o `dotnet run`.

Docker crea su propio certificado y el navegador avisa. Para evitarlo, use el de desarrollo de .NET:

```powershell
dotnet dev-certs https --trust
New-Item -ItemType Directory -Force certs
dotnet dev-certs https -ep certs/localhost.pem --format Pem --no-password
```

y en `.env`: `SITIO_TLS=/certs/localhost.pem /certs/localhost.key`. La carpeta `certs` no se versiona.

## 4. Pruebas

```powershell
# Unitarias e integración. Con esta variable se usa una base temporal que se borra al terminar.
$env:NEXOSALDO_TEST_SQL = 'Server=localhost;Integrated Security=True;TrustServerCertificate=True'
dotnet test PAW_Jueves/PAW_Jueves.Tests
dotnet test PAW_Jueves_API/PAW_Jueves_API.Tests

# E2E: levanta su propio docker-compose y lo borra al final. Apague antes su NexoSaldo (usa los mismos puertos).
cd e2e
npm ci
npm test
```

Ninguna prueba envía correos ni gasta cuota de Gemini. El CI (GitHub Actions) corre todo en cada pull request.
Resultado de la última revisión y pendientes: [docs/REVISION.md](docs/REVISION.md).

Estado de la API: `/health/live` (el proceso responde) y `/health/ready` (además llega a SQL).

## 5. Recuperación de acceso, roles y errores

Aplicar `BD/Migraciones/007_RecuperacionRolesErrores.sql` después de las migraciones anteriores
(con Docker: `docker compose up db-init`). Los usuarios existentes y nuevos reciben el rol
`Usuario`; ningún usuario se convierte automáticamente en administrador. La respuesta de login,
la sesión y el JWT incluyen el rol. El encabezado muestra nombre, rol y foto o iniciales.
No se añade un panel administrativo.

La recuperación requiere configurar los siguientes secretos de la API, mediante `dotnet user-secrets set`
con `--project PAW_Jueves_API/PAW_Jueves_API`, o variables de entorno con `__` en lugar de `:`:

| Clave | Valor |
|---|---|
| `Recuperacion:Clave` | 64 bytes aleatorios codificados en Base64, generados para esta instalación |
| `Correo:Servidor` | Servidor SMTP, por ejemplo `smtp.gmail.com` |
| `Correo:Puerto` | `587` (STARTTLS) o `465` (TLS desde la conexión) |
| `Correo:Cuenta` | Cuenta remitente y usuario SMTP |
| `Correo:Clave` | Contraseña de aplicación SMTP |
| `Variables:LinkForgot` | URL pública terminada en `/Home/ChangePassword/`, HTTPS excepto localhost |

En PowerShell, genere y guarde la clave sin imprimirla:

```powershell
$claveRecuperacion = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(64))
dotnet user-secrets set "Recuperacion:Clave" $claveRecuperacion --project PAW_Jueves_API/PAW_Jueves_API
Remove-Variable claveRecuperacion
```

Para Docker, completar las variables correspondientes de `.env.example` en `.env`.
Sin configuración SMTP o clave de recuperación, Login y el resto del sistema siguen disponibles,
pero la recuperación falla explícitamente. No se registra el enlace ni se devuelve en la respuesta.
La API espera la aceptación del correo por SMTP; esto no garantiza su entrega a la bandeja de entrada.

El enlace vence en una hora y es de un solo uso. SQL guarda solamente su huella SHA-256;
el consumo y la actualización BCrypt se realizan en una misma transacción. Rotar la clave invalida
los enlaces anteriores. Los JWT ya emitidos conservan su vencimiento actual.
Los errores técnicos de la API se guardan en `dbo.Error` y en `ILogger`; si SQL falla, queda el log.

Las pruebas SQL son opcionales y usan una base temporal aislada, que eliminan al terminar.
La cuenta necesita permisos para crear y eliminar esa base. Ejemplo en PowerShell:

```powershell
$env:NEXOSALDO_TEST_SQL = 'Server=localhost;Integrated Security=True;TrustServerCertificate=True'
dotnet test PAW_Jueves_API/PAW_Jueves_API.Tests
Remove-Item Env:NEXOSALDO_TEST_SQL
```

Sin esa variable, las pruebas de integración SQL aparecen como omitidas. Las pruebas de recuperación
unitarias usan un correo falso y no envían mensajes reales.

## 6. Solicitudes de soporte y chat

El usuario registra una solicitud con un PDF y se asigna al administrador activo con menos solicitudes abiertas.
Ese administrador la atiende y el usuario recibe la solución por correo. Mientras está abierta, ambos pueden
chatear en tiempo real (SignalR). Solo ellos dos ven la solicitud, el PDF y los mensajes.

Con clave de Gemini, los mensajes se moderan (insultos y deportes). Si Gemini no responde o no tiene cuota,
el mensaje se envía sin moderar y queda una advertencia en el log.

Migraciones: 008 a 010 (solicitudes), 011 (chat) y 012 (evita duplicados si un formulario se envía dos veces).
