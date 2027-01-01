import { expect, type Browser, type Page } from '@playwright/test';
import { existsSync } from 'node:fs';

/** Página con la sesión iniciada. La sesión se guarda para no repetir el login entre pruebas. */
export async function entrar(browser: Browser, quien: 'USUARIO' | 'OTRO' | 'ADMIN'): Promise<Page> {
  const correo = process.env[`E2E_${quien}`]!;
  const archivo = `test-results/.sesion-${correo}.json`;
  if (existsSync(archivo)) return (await browser.newContext({ storageState: archivo })).newPage();

  const page = await (await browser.newContext()).newPage();
  await expect(async () => {
    await page.goto('/Home/Login');
    await page.fill('#CorreoElectronico', correo);
    await page.fill('#Contrasenna', 'Clave-E2E-12345');
    await page.click('#btn-submit');
    // La WEB permite 5 accesos por minuto: si ya se gastaron, se espera a que pase la ventana.
    await expect(page.locator('form[action="/Home/Logout"]')).toBeAttached({ timeout: 3_000 });
  }).toPass({ timeout: 75_000, intervals: [5_000] });
  await page.context().storageState({ path: archivo });
  return page;
}
