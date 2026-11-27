import { defineConfig } from '@playwright/test';

// Levanta API (5135) y WEB (5051) reales contra el SQL local (appsettings: localhost, Windows auth).
// Se ejecuta "dotnet X.dll" y no "dotnet run": Windows (App Control) puede bloquear el .exe generado.
export default defineConfig({
  testDir: './tests',
  timeout: 60_000,
  workers: 1,
  // Edge viene con Windows y App Control lo permite (el Chromium de Playwright queda bloqueado).
  // En otro equipo: E2E_CHANNEL=chrome, o CHROMIUM_PATH=<ruta a un chrome.exe>.
  use: {
    baseURL: 'http://localhost:5051',
    headless: true,
    channel: process.env.CHROMIUM_PATH ? undefined : (process.env.E2E_CHANNEL ?? 'msedge'),
    launchOptions: { executablePath: process.env.CHROMIUM_PATH || undefined },
  },
  webServer: [
    {
      command: 'dotnet build -v q && dotnet bin/Debug/net10.0/PAW_Jueves_API.dll',
      cwd: '../PAW_Jueves_API/PAW_Jueves_API',
      url: 'http://localhost:5135/openapi/v1.json',
      reuseExistingServer: true,
      timeout: 180_000,
      env: { ASPNETCORE_URLS: 'http://localhost:5135', ASPNETCORE_ENVIRONMENT: 'Development' },
    },
    {
      command: 'dotnet build -v q && dotnet bin/Debug/net10.0/PAW_Jueves.dll',
      cwd: '../PAW_Jueves/PAW_Jueves',
      url: 'http://localhost:5051/Home/Login',
      reuseExistingServer: true,
      timeout: 180_000,
      env: {
        ASPNETCORE_URLS: 'http://localhost:5051',
        ASPNETCORE_ENVIRONMENT: 'Development',
        Variables__ApiBaseUrl: 'http://localhost:5135/api/',
      },
    },
  ],
});
