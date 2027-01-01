import { execFileSync } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { createConnection } from 'node:net';
import { join } from 'node:path';

const raiz = join(__dirname, '..');
// "-p nexosaldo-e2e": contenedores y volúmenes propios. El "down -v" del final solo borra esos.
const compose = (...args: string[]) =>
  execFileSync('docker', ['compose', '-p', 'nexosaldo-e2e', '-f', 'docker-compose.yml', '-f', 'docker-compose.e2e.yml', ...args],
    { cwd: raiz, stdio: ['ignore', 'inherit', 'inherit'] });

const ocupado = (port: number) => new Promise<boolean>(listo => {
  const s = createConnection({ port, host: '127.0.0.1' });
  s.once('connect', () => { s.destroy(); listo(true); }).once('error', () => listo(false));
});

/** Levanta todo, crea las cuentas ficticias y devuelve la función que lo borra. */
export default async function preparar() {
  // Mandan sobre lo que haya en .env
  process.env.JWT_CLAVE ||= randomBytes(64).toString('base64');
  process.env.SITIO_TLS = 'internal';

  const borrar = () => compose('down', '-v');
  if (process.env.E2E_CONSERVAR !== 'usar') {
    for (const puerto of [5051, 7280, 5135, 14330])
      if (await ocupado(puerto))
        throw new Error(`El puerto ${puerto} está en uso. Apague su NexoSaldo (docker compose stop) antes de correr los e2e.`);
    try {
      compose('up', '-d', '--build', '--wait', 'proxy');
    } catch (error) {
      compose('logs', '--tail', '60');
      borrar();
      throw error;
    }
  }

  // Por la API y no por la WEB, que solo permite 5 accesos por minuto.
  const id = Date.now().toString();
  for (const rol of ['usuario', 'otro', 'admin']) {
    const correo = `${rol}${id}@example.com`;
    const r = await fetch('http://localhost:5135/api/Home/Register', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ identificacion: rol[0] + id, nombreCompleto: `E2E ${rol}`, correoElectronico: correo, contrasenna: 'Clave-E2E-12345' }),
    });
    if (!r.ok) throw new Error(`No se pudo crear la cuenta ${rol}: ${r.status}`);
    process.env[`E2E_${rol.toUpperCase()}`] = correo;
  }
  compose('exec', '-T', 'db', 'bash', '-c',
    `/opt/mssql-tools18/bin/sqlcmd -b -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -C -d JN_BD -Q "UPDATE dbo.Usuario SET IdRol = 2 WHERE CorreoElectronico = '${process.env.E2E_ADMIN}'"`);

  // E2E_CONSERVAR=1 deja el stack encendido para revisarlo; E2E_CONSERVAR=usar repite las pruebas sobre él.
  return process.env.E2E_CONSERVAR ? undefined : borrar;
}
