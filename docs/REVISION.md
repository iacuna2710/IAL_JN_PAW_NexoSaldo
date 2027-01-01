# Revisión de NexoSaldo antes de publicar

Fecha: 31 de diciembre de 2026 · Rama `sprint4/solicitudes` (PR #8) · Entorno: pruebas, con cuentas ficticias.

## Resumen

| Nivel | Pruebas | Qué cubre |
|---|---|---|
| E2E (navegador + Docker) | 8 | HTTPS, acceso, recuperación, gasto repetido, solicitud con PDF, chat, atención |
| API: unitarias e integración | 115 | Reglas, permisos, transacciones, concurrencia, SignalR, salud |
| WEB: unitarias | 62 | Validadores, sesión, errores, cliente de la API |

**Se puede entregar como proyecto del curso. No se debe publicar en internet** hasta resolver la sección "Pendiente".

## Resultado por control

Estados: **Cumple** (ya estaba y se comprobó), **Corregido** (falló y se arregló), **Parcial**, **Pendiente**, **No aplica**.

| Control | Estado | Evidencia |
|---|---|---|
| 01.1 API REST | Cumple | Crear devuelve 201 y el id. Con monto 0 el formulario explica el error y conserva lo escrito (e2e). |
| 01.2 DTO y validación | Corregido | El registro por API aceptaba claves de 1 letra y correos inválidos, y recortaba sin avisar los nombres largos. Ahora responde 400. El dueño sale siempre del token. |
| 01.3 Dependencias | Cumple | Correo, Gemini, tokens y hash se sustituyen en las pruebas. Las reglas de gastos no dependen de la base. |
| 01.4 Transacciones | Cumple | Con un fallo simulado en la segunda escritura no queda el movimiento. La bitácora y el PDF se guardan fuera de la transacción. |
| 01.5 Modelos y relaciones | Cumple | Claves foráneas en todas las tablas. Una categoría con movimientos se desactiva, no se borra. |
| 01.6 Reintentos | Corregido | Migración 012. Cinco envíos simultáneos del mismo formulario dejan una fila; la misma clave con otros datos da 409. |
| 02.1 Integridad | Cumple | SQL rechaza monto negativo, tipo inválido y referencias inexistentes aunque se escriba directo. |
| 02.2 Relaciones | Cumple | Categoría → movimientos y solicitud → mensajes. No hay relaciones de muchos a muchos. |
| 02.3 Totales | Cumple | 2 × 500 + 250 = 1250, calculado en SQL con `DECIMAL(18,2)`. |
| 02.4 Consultas | Parcial | Cada listado usa un procedimiento, sin consulta por fila (revisado en el código, no medido con carga). |
| 02.5 Paginación | Parcial | Movimientos: 45 filas de la misma fecha dan 20, 20 y 5, sin repetir. Solicitudes y chat no paginan. |
| 02.6 Migración y respaldo | Cumple | Las migraciones se aplican dos veces sin error. Respaldo restaurado en otra base en 0,5 s, con los mismos conteos en 14 tablas. |
| 03.1 JWT | Cumple | Sin token, vencido, con otra audiencia u otra firma: 401. |
| 03.2 Roles | Cumple | Ver la tabla de permisos. Atender una solicitud queda en la bitácora. |
| 03.3 Propiedad | Cumple | B recibe 404, 422 o lista vacía ante los datos de A, y estos quedan intactos. |
| 03.4 Reglas por registro | Cumple | El navegador no consulta la base. Los procedimientos filtran por usuario. |
| 03.5 Excepciones | Corregido | La respuesta no muestra SQL ni trazas. La WEB ahora registra el `X-Correlation-Id` de la API. |
| 03.6 Secretos y transporte | Corregido | La clave JWT salió del repositorio y sin clave la API no arranca. Docker atiende por HTTPS, HTTP redirige y todas las cookies llevan `Secure` (e2e). SignalR carga con SRI. Ver pendiente 1. |
| 04.1 Unitarias | Cumple | Con errores puestos a propósito (monto cero, sin transacción, chat ajeno visible) las pruebas fallan. |
| 04.2 Pruebas de API | Corregido | Comprueban respuesta y filas en una base temporal. Dos corridas seguidas pasan. |
| 04.3 Casos con IA | Cumple | El caso del chat ajeno no detectaba el error simulado; se corrigió la prueba. |
| 04.4 Métricas y alertas | Pendiente | No hay volumen, p95 ni avisos. |
| 04.5 Estado del servicio | Corregido | `/health/live` y `/health/ready`. Con SQL caído: 200 y 503. |
| 04.6 Seguimiento | Parcial | Identificador compartido entre API y WEB. Sin trazas de tiempos. |
| 05.1 Publicación automática | Corregido | El CI corre SQL y e2e, y solo construye las imágenes si todo pasa. `main` exige esos checks. |
| 05.2 Entornos | Parcial | Docker corre como `Production` y los e2e usan su propia base. No hay un servidor definido. |
| 05.3 Contenedores | Cumple | Imagen por etapas, usuario sin privilegios y sin claves dentro. Solo el proxy publica puertos; SQL solo desde la propia PC. |
| Dependencias | Corregido | `Microsoft.Bcl.Cryptography` 10.0.2 tenía una vulnerabilidad alta; se fijó la 10.0.16. |
| 05.4 y 05.5 Réplicas, microservicios | No aplica | Una sola instancia. La sesión y SignalR viven en memoria: con varias copias habría que cambiarlo. |
| 05.6 Reversión | Parcial | La 012 solo agrega una tabla y parámetros opcionales, así que es compatible con la versión anterior por diseño. No se ensayó el regreso. |

## Permisos comprobados

| Acción | Sin sesión | Dueño | Otro usuario | Admin asignado | Otro admin |
|---|---|---|---|---|---|
| Ver o cambiar un movimiento o categoría | No (401) | Sí | No (404) | No | No |
| Ver una solicitud | No | Sí | No (404) | Sí | No |
| Ver el PDF | No | Sí | No (404) | Sí | No |
| Cancelar una solicitud | No | Sí | No (422) | No | No |
| Atender una solicitud | No | No (403) | No (403) | Sí | No (422) |
| Leer y escribir en el chat | No (401) | Sí | No | Sí | No |

Las respuestas con código se probaron. Las demás celdas "No" salen de la misma regla del servidor (dueño o administrador asignado).

## Lo que el PR dejó sin verificar

| Punto | Resultado |
|---|---|
| Chat en Docker | Comprobado: ambos sentidos, contador del menú y HTML mostrado como texto. |
| Chat con HTTPS | Comprobado: `wss://`, sin errores ni avisos en la consola del navegador. |
| SignalR sin SRI | Corregido. Si cdnjs no responde, el chat no abre; el resto de la app sigue. |
| Correos | Gmail aceptó los dos (recuperación y solicitud atendida). La llegada a la bandeja la confirma el dueño de la cuenta. |
| Gemini caído o sin cuota | Cambiado: el mensaje se envía sin moderar y queda una advertencia en el log. Si Gemini censura el texto, se bloquea. |

## Pendiente

| # | Riesgo | Cambio mínimo | Prueba |
|---|---|---|---|
| 1 | **Crítico al publicar.** La contraseña de SQL por defecto está en el repositorio. Hoy SQL solo se alcanza desde la propia PC. | Definir `DB_PASSWORD` en `.env` (con una base ya creada hay que cambiarla también en SQL). | La contraseña del repositorio no conecta. |
| 2 | **Al publicar.** El certificado actual solo sirve para `localhost`. | Un dominio en `SITIO` y su certificado en `SITIO_TLS`. | El navegador abre el dominio sin avisos. |
| 3 | La clave JWT vieja sigue en el historial de Git. Ya no firma nada aquí, pero sí en una copia del proyecto sin actualizar. | Actualizar todas las copias y no reutilizarla. | Un token firmado con ella da 401. |
| 4 | Cambiar la clave o el rol no invalida el JWT: sigue sirviendo hasta 60 minutos. | Guardar una versión de sesión por usuario y compararla. | Tras cambiar la clave, el token viejo da 401. |
| 5 | Si falla el guardado del PDF, la solicitud queda sin adjunto y no se puede volver a subir. | Permitir adjuntarlo desde la bandeja. | Con la carpeta sin permisos, reintentar lo guarda. |
| 6 | Dos registros simultáneos con el mismo correo: uno puede recibir 503 en vez de 409 (no se guarda dos veces). | Traducir los errores 2601 y 2627 a 409. | Dos registros a la vez dan 200 y 409. |
| 7 | El historial del chat y las solicitudes se cargan completos. | Paginar por id. | Con 500 mensajes llegan los últimos 50. |
| 8 | La API acepta `X-Cliente-Ip` de cualquiera: la IP de la bitácora se puede falsear. | Aceptarla solo desde la WEB. | Una llamada directa con esa cabecera guarda la IP real. |
| 9 | Sin métricas ni alertas. | OpenTelemetry y un panel. | Un error provocado aparece en el panel. |
