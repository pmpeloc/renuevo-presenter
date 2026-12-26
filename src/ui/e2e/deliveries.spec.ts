import { expect, test } from '@playwright/test';
import { createHash } from 'node:crypto';
import { createServer, type Server } from 'node:http';
import { crc32 } from 'node:zlib';

// Un sitio de mentira que cumple el contrato con elrenuevo.ar (RENUEVO_SITE_URL en playwright.config.ts).
const base = 'http://127.0.0.1:7788';
const site = 'http://127.0.0.1:7799';
const id = '33333333-3333-4333-8333-333333333333';
let server: Server;
let sent: { version: number; title: string; file: Buffer } | null = null;
let receipts: { id: string; version: number; status: string; slides: number | null }[] = [];

const api = async (path: string, body: unknown = {}) => {
  const response = await fetch(`${base}/api/${path}`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });
  if (!response.ok) throw new Error(`${path}: ${response.status}`);
};

/** .zip sin comprimir, con lo mínimo que pide el formato. */
function zip(files: Record<string, string>): Buffer {
  const parts: Buffer[] = [];
  const index: Buffer[] = [];
  let offset = 0;
  for (const [path, text] of Object.entries(files)) {
    const name = Buffer.from(path);
    const data = Buffer.from(text);
    const common = Buffer.alloc(26);
    common.writeUInt16LE(20, 0);
    common.writeUInt16LE(0x0800, 2);
    common.writeUInt32LE(crc32(data), 10);
    common.writeUInt32LE(data.length, 14);
    common.writeUInt32LE(data.length, 18);
    common.writeUInt16LE(name.length, 22);
    const local = Buffer.concat([Buffer.from('PK\x03\x04'), common, name, data]);
    const tail = Buffer.alloc(14);
    tail.writeUInt32LE(offset, 10);
    index.push(Buffer.concat([Buffer.from('PK\x01\x02\x14\x00'), common, tail, name]));
    parts.push(local);
    offset += local.length;
  }
  const directory = Buffer.concat(index);
  const end = Buffer.alloc(18);
  end.writeUInt16LE(index.length, 4);
  end.writeUInt16LE(index.length, 6);
  end.writeUInt32LE(directory.length, 8);
  end.writeUInt32LE(offset, 12);
  return Buffer.concat([...parts, directory, Buffer.from('PK\x05\x06'), end]);
}

const deck = (word: string) =>
  zip({
    'Predica/index.html': `<!doctype html><title>Otro título</title><section class="slide"><h1>${word}</h1><aside class="notes"><p>Apunte <strong>${word}</strong></p></aside></section><section class="slide">Dos</section>`,
    'Predica/img/a b.txt': 'x',
  });

const today = () => {
  const now = new Date();
  return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}-${String(now.getDate()).padStart(2, '0')}`;
};

test.beforeAll(async () => {
  server = createServer((request, response) => {
    if (request.url === '/archivo') return void response.end(sent!.file);
    if (request.headers['x-church-code'] !== 'prueba-e2e') return void response.writeHead(401).end();
    if (request.method === 'POST') {
      let body = '';
      request.on('data', (chunk) => (body += chunk));
      request.on('end', () => {
        receipts.push(JSON.parse(body));
        response.writeHead(204).end();
      });
      return;
    }
    const deliveries = sent && [
      {
        id, version: sent.version, date: today(), meeting: 'Reunión General', title: sent.title, kind: 'zip', size: sent.file.length,
        sha256: createHash('sha256').update(sent.file).digest('hex'), url: `${site}/archivo`,
      },
    ];
    response.writeHead(200, { 'Content-Type': 'application/json' }).end(JSON.stringify({ today: today(), deliveries: deliveries ?? [] }));
  });
  await new Promise<void>((done) => server.listen(7799, '127.0.0.1', done));
  await api('system/church-code', { code: 'prueba-e2e' });
});

test.afterAll(async () => {
  server.closeAllConnections();
  await new Promise((done) => server.close(done));
});

test('lo que se sube al sitio aparece en el servicio, y una corrección no toca lo que está al aire', async ({ page }) => {
  await api('service/clear');
  // la base de los E2E se conserva entre corridas: cada corrida manda una versión nueva
  const version = Math.floor(Date.now() / 1000);
  await page.goto('/operator');
  await page.locator('[data-service-toggle]').click();

  sent = { version, title: 'Prédica del sitio', file: deck(`Uno ${version}`) };
  await api('deliveries/check');
  const item = page.locator('[data-service-item]', { hasText: 'Prédica del sitio' });
  await expect(item).toHaveCount(1, { timeout: 15_000 });
  await expect(page.locator('[data-delivery-notice]')).toContainText('2 placas');
  await expect(page.locator('[data-live-chip]')).toHaveCount(0); // nunca se proyecta sola
  await expect.poll(() => receipts.at(-1), { timeout: 15_000 }).toMatchObject({ id, version, status: 'ready', slides: 2 });

  await item.click();
  const cards = page.locator('[data-deck-card]');
  await expect(cards).toHaveCount(2);
  await page.locator('[data-service-close]').click(); // el panel tapa las primeras diapositivas
  await cards.first().click();
  await expect(page.locator('[data-live-pill]')).toContainText('Prédica del sitio');

  // corrección con la vieja al aire
  sent = { version: version + 1, title: 'Prédica corregida', file: deck(`Nuevo ${version}`) };
  await api('deliveries/check');
  const notice = page.locator('[data-delivery-notice]', { hasText: 'Hay una versión nueva de «Prédica corregida»' });
  await expect(notice).toBeVisible({ timeout: 15_000 });
  await page.locator('[data-service-toggle]').click();
  // el aviso no tapa las pestañas ni los botones de la ventana del servicio
  await page.setViewportSize({ width: 1366, height: 768 });
  await page.locator('[data-clear-service]').click({ trial: true });
  await page.locator('[data-service-close]').click({ trial: true });
  await page.getByRole('button', { name: 'Pantalla negra' }).click({ trial: true });
  await page.setViewportSize({ width: 1920, height: 1080 });
  await expect(page.locator('[data-service-item]')).toHaveCount(1);
  await expect(page.locator('[data-service-item]')).toContainText('Prédica corregida');
  await expect(page.locator('[data-live-pill]')).toContainText('Prédica del sitio · 1/2');
  await expect(notice).toBeVisible();

  // el operador pasa a la nueva cuando quiere
  await page.locator('[data-service-item]').click();
  await expect(page.locator('[data-deck-card]')).toHaveCount(2);
  await page.locator('[data-service-close]').click();
  await page.locator('[data-deck-card]').first().click();
  await expect(page.locator('[data-live-pill]')).toContainText('Prédica corregida · 1/2');
  await expect(notice).toHaveCount(0); // ya cumplió: se va solo
});

test('un .zip sin diapositivas no entra al servicio y el sitio se entera', async ({ page }) => {
  await api('service/clear');
  await page.goto('/operator');
  const version = Math.floor(Date.now() / 1000) + 100;
  sent = { version, title: 'Rara', file: zip({ 'a.html': '<p>nada</p>' }) };
  await api('deliveries/check');
  await expect.poll(() => receipts.at(-1), { timeout: 15_000 }).toMatchObject({ version, status: 'error', slides: null });
  expect(await (await fetch(`${base}/api/service`)).json()).toEqual([]);
});
