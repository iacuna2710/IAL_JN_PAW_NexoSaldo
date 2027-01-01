import { test, expect } from '@playwright/test';

const id = Date.now().toString();
const correo = `e2e${id}@example.com`;
const clave = 'Clave-E2E-12345';

test('registro de usuario nuevo y login con esas credenciales', async ({ page }) => {
  await page.goto('/Home/Register');
  await page.fill('#Identificacion', id);
  await page.fill('#NombreCompleto', 'Usuario E2E');
  await page.fill('#CorreoElectronico', correo);
  await page.fill('#Contrasenna', clave);
  await page.click('#btn-submit');
  // Registrarse NO inicia sesión: vuelve al Login (en "/"). Se comprueba por contenido, no por URL.
  const salir = page.locator('form[action="/Home/Logout"]');
  await expect(page.locator('#loginForm')).toBeVisible();
  await expect(salir).toHaveCount(0);

  await page.fill('#CorreoElectronico', correo);
  await page.fill('#Contrasenna', clave);
  await page.click('#btn-submit');
  await expect(salir).toBeAttached(); // con sesión iniciada aparece el menú con "Logout"
});

test('credenciales incorrectas no inician sesión', async ({ page }) => {
  await page.goto('/Home/Login');
  await page.fill('#CorreoElectronico', correo);
  await page.fill('#Contrasenna', 'Incorrecta-123456');
  await page.click('#btn-submit');
  await expect(page.locator('#loginForm')).toBeVisible();
  await expect(page.locator('form[action="/Home/Logout"]')).toHaveCount(0);
});

test('recuperación responde igual para un correo inexistente (sin enumeración)', async ({ page }) => {
  await page.goto('/Home/Forgot');
  await page.fill('#CorreoElectronico', `noexiste${id}@example.com`);
  await page.click('#btn-submit');
  await expect(page.locator('body')).toContainText('Si el correo está registrado');
  await expect(page.locator('body')).not.toContainText('Ha ocurrido un problema');
});

test('enlace de recuperación inválido no rompe la página', async ({ page }) => {
  await page.goto('/Home/ChangePassword/token-invalido');
  await expect(page.locator('body')).not.toContainText('Ha ocurrido un problema');
});

test('HTTP redirige a HTTPS y las cookies solo viajan cifradas', async ({ page, request }) => {
  const r = await request.get('http://localhost:5051/Home/Login?a=1', { maxRedirects: 0 });
  expect(r.status()).toBe(308);
  expect(r.headers().location).toBe('https://localhost:7280/Home/Login?a=1');

  await page.goto('/Home/Login');
  const cookies = await page.context().cookies();
  expect(cookies.length).toBeGreaterThan(0);
  expect(cookies.filter(c => !c.secure)).toEqual([]);
});
