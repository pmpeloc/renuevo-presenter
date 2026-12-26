import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: './e2e',
  timeout: 30_000,
  // el estado de proyección es compartido: los tests deben correr en serie
  workers: 1,
  fullyParallel: false,
  use: {
    baseURL: 'http://127.0.0.1:7788',
    viewport: { width: 1920, height: 1080 },
  },
  webServer: {
    command: '..\\host\\bin\\Debug\\net10.0-windows\\RenuevoPresenter.Host.exe --server-only',
    url: 'http://127.0.0.1:7788/healthz',
    reuseExistingServer: true,
    // RENUEVO_SITE_URL: sitio de mentira que levanta deliveries.spec.ts; el resto del tiempo no contesta nadie
    // RENUEVO_NO_SYNC / RENUEVO_CONFIG: los E2E jamás deben tocar el Supabase real ni los ajustes reales del operador
    env: { RENUEVO_PORT: '7788', RENUEVO_DB: 'e2e-library.db', RENUEVO_MEDIA: 'e2e-media', RENUEVO_PPTX: 'e2e-pptx', RENUEVO_DECKS: 'e2e-decks', RENUEVO_CONFIG: 'e2e-config.json', RENUEVO_NO_SYNC: '1', RENUEVO_SITE_URL: 'http://127.0.0.1:7799', RENUEVO_DELIVERIES: 'e2e-deliveries', RENUEVO_TELEMETRY: 'e2e-telemetry' },
  },
});
