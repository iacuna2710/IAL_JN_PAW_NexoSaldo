import { defineConfig } from '@playwright/test';

// Las pruebas corren contra el docker-compose completo en un proyecto aparte (ver stack.ts):
// base nueva en cada corrida, sin tocar sus datos.
export default defineConfig({
  testDir: './tests',
  timeout: 120_000,
  workers: 1,
  reporter: 'list',
  globalSetup: './stack.ts',
  // Edge viene con Windows y App Control lo permite (el Chromium de Playwright queda bloqueado).
  // En otro equipo: E2E_CHANNEL=chrome, o CHROMIUM_PATH=<ruta a un chrome.exe>.
  use: {
    baseURL: 'https://localhost:7280',
    ignoreHTTPSErrors: true, // el stack de pruebas usa un certificado propio
    headless: true,
    trace: 'retain-on-failure',
    channel: process.env.CHROMIUM_PATH ? undefined : (process.env.E2E_CHANNEL ?? 'msedge'),
    launchOptions: { executablePath: process.env.CHROMIUM_PATH || undefined },
  },
});
