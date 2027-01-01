import { test, expect, type Page } from '@playwright/test';
import { entrar } from './sesion';

const enviar = async (page: Page, texto: string) => {
  await page.fill('#chat-texto', texto);
  await page.getByRole('button', { name: 'Enviar' }).click();
};

test('solicitud con PDF, chat en vivo, atención y permisos', async ({ browser }) => {
  const usuario = await entrar(browser, 'USUARIO');
  const admin = await entrar(browser, 'ADMIN');
  const errores: string[] = [];
  for (const p of [usuario, admin]) p.on('console', m => { if (m.type() === 'error') errores.push(m.text()); });

  await usuario.goto('/Solicitudes/Nueva');
  await usuario.fill('#Titulo', 'No veo mis gastos');
  await usuario.fill('#Descripcion', 'La lista aparece vacía desde ayer');
  await usuario.setInputFiles('#archivo', { name: 'captura.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.4\n%%EOF') });
  await usuario.getByRole('button', { name: 'Enviar solicitud' }).click();
  const aviso = usuario.getByText(/Se registró la solicitud #\d+\. La atenderá E2E admin/);
  await expect(aviso).toBeVisible();
  const id = (await aviso.textContent())!.match(/#(\d+)/)![1];

  // El administrador está en otra página: le aparece el contador en el menú
  await admin.goto('/Solicitudes/Asignadas');
  await expect(admin.locator('body')).toContainText('No veo mis gastos');
  await admin.waitForTimeout(1_500); // que termine de conectarse al hub; esta página no muestra el estado
  await usuario.goto(`/Chat/Index/${id}`);
  await expect(usuario.locator('#chat-estado')).toHaveText('Conectado');
  await expect(usuario.locator('#chat-texto')).toBeEnabled();
  await enviar(usuario, '<img src=x onerror="document.title=1"> hola');
  await expect(admin.locator('[data-chat-contador]')).toHaveText('1');

  // Chat en los dos sentidos; el HTML se ve como texto
  await admin.goto(`/Chat/Index/${id}`);
  await expect(admin.locator('#chat-mensajes')).toContainText('<img src=x onerror="document.title=1"> hola');
  await expect(admin.locator('#chat-mensajes img')).toHaveCount(0);
  await expect(admin.locator('#chat-texto')).toBeEnabled();
  await enviar(admin, 'Ya lo reviso 👍');
  await expect(usuario.locator('#chat-mensajes')).toContainText('Ya lo reviso 👍');

  // El dueño y el administrador abren el PDF; otra cuenta no
  for (const p of [usuario, admin]) expect((await p.request.get(`/Solicitudes/Pdf/${id}`)).status()).toBe(200);
  const otro = await entrar(browser, 'OTRO');
  expect((await otro.request.get(`/Solicitudes/Pdf/${id}`)).status()).toBe(404);
  expect(await (await otro.request.get(`/Chat/Mensajes/${id}`)).json()).toEqual([]);

  await admin.goto(`/Solicitudes/Atender/${id}`);
  await admin.fill('#solucion', 'Se corrigió el filtro del mes');
  await admin.getByRole('button', { name: 'Marcar como atendida' }).click();
  await expect(admin.locator('body')).toContainText('no se pudo enviar el correo'); // sin SMTP a propósito

  await usuario.goto('/Solicitudes/Index');
  await expect(usuario.locator('body')).toContainText('Se corrigió el filtro del mes');
  expect(errores).toEqual([]);
});
