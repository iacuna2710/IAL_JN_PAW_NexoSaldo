import { test, expect } from '@playwright/test';
import { entrar } from './sesion';

test('un gasto enviado dos veces queda una sola vez, y se puede borrar', async ({ browser }) => {
  const page = await entrar(browser, 'USUARIO');
  await page.goto('/Movimientos/Crear');
  await page.selectOption('#IdCategoria', { label: 'Comida' });
  await page.fill('#Monto', '1250.50');
  await page.fill('#Descripcion', 'Almuerzo e2e');

  // El mismo formulario dos veces a la vez, como un doble clic con la red lenta
  const estados = await page.evaluate(() => {
    const f = document.querySelector<HTMLFormElement>('form[action^="/Movimientos/Crear"]')!;
    const enviar = () => fetch(f.action, { method: 'POST', body: new URLSearchParams(new FormData(f) as any) }).then(r => r.status);
    return Promise.all([enviar(), enviar()]);
  });
  expect(estados).toEqual([200, 200]);

  await page.goto('/Movimientos/Index');
  const fila = page.locator('tr', { hasText: 'Almuerzo e2e' });
  await expect(fila).toHaveCount(1);
  await expect(fila).toContainText(/1.250,50/);

  page.on('dialog', d => d.accept());
  await fila.getByTitle('Eliminar').click();
  await expect(page.locator('body')).toContainText('Se eliminó el movimiento');
  await expect(fila).toHaveCount(0);
});

test('monto cero: el formulario explica el problema y no guarda', async ({ browser }) => {
  const page = await entrar(browser, 'USUARIO');
  await page.goto('/Movimientos/Crear');
  await page.selectOption('#IdCategoria', { label: 'Comida' });
  await page.fill('#Monto', '0');
  await page.fill('#Descripcion', 'Gasto en cero');
  await page.locator('form[action^="/Movimientos/Crear"]').evaluate((f: HTMLFormElement) => { f.noValidate = true; });
  await page.getByRole('button', { name: 'Guardar' }).click();

  await expect(page.locator('.alert-danger')).toContainText('El monto debe ser mayor que 0');
  await expect(page.locator('#Descripcion')).toHaveValue('Gasto en cero'); // conserva lo escrito
  await page.goto('/Movimientos/Index');
  await expect(page.locator('tr', { hasText: 'Gasto en cero' })).toHaveCount(0);
});
