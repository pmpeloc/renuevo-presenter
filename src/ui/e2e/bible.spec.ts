import { expect, test } from '@playwright/test';
import { mkdirSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';

const base = 'http://127.0.0.1:7788';

async function api(path: string, body: unknown = {}) {
  const response = await fetch(`${base}/api/${path}`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });
  if (!response.ok) throw new Error(`${path}: ${response.status}`);
  const text = await response.text();
  return text ? JSON.parse(text) : null;
}

const xml = `<?xml version="1.0" encoding="UTF-8"?>
<bible translation="Prueba">
  <testament name="New">
    <book number="43">
      <chapter number="3">
        <verse number="16">Porque de tal manera amó Dios al mundo</verse>
        <verse number="17">Porque no envió Dios a su Hijo para condenar al mundo</verse>
        <verse number="18">El que en él cree no es condenado</verse>
      </chapter>
    </book>
  </testament>
</bible>`;

test.beforeAll(async () => {
  mkdirSync('test-results', { recursive: true });
  const path = resolve('test-results/e2e-bible.xml');
  writeFileSync(path, xml, 'utf8');
  await api('import/bible', { path, code: 'PRUEBA', name: 'Versión de prueba' });
  await api('import/bible', { path, code: 'OTRA', name: 'Otra versión' });
});

test('la pestaña Biblias proyecta un versículo con su referencia', async ({ page }) => {
  await page.goto('/operator');
  await page.locator('[data-tab="bible"]').click();
  await expect(page.locator('[data-version="PRUEBA"]')).toBeVisible();

  const cards = page.locator('[data-verse-card]');
  await expect(cards).toHaveCount(3);
  await cards.nth(1).click();
  await expect(page.locator('[data-live-pill]')).toContainText('Juan 3 · 2/3');
  await expect(cards.nth(1).locator('[data-live-chip]')).toBeVisible();
  await page.screenshot({ path: 'test-results/bible-tab.png' });
});

// Pedido del dueño: cada cuadro decía "Juan 3:16" arriba; ahora lleva solo el número, abajo.
test('cada versículo lleva solo su número, abajo', async ({ page }) => {
  await page.goto('/operator');
  await page.locator('[data-tab="bible"]').click();
  await page.locator('[data-version="PRUEBA"]').click();
  const card = page.locator('[data-verse-card]').first();
  const number = card.locator('[data-verse-number]');
  await expect(number).toHaveText('16');
  await expect(card).not.toContainText('Juan');
  const cardBox = (await card.boundingBox())!;
  const numberBox = (await number.boundingBox())!;
  expect(numberBox.y).toBeGreaterThan(cardBox.y + cardBox.height / 2);
});

test('buscar por referencia salta al versículo', async ({ page }) => {
  await page.goto('/operator');
  await page.locator('[data-tab="bible"]').click();
  await page.locator('[data-bible-search]').fill('jn 3 18');
  const highlighted = page.locator('[data-verse-card]', { hasText: 'no es condenado' });
  await expect(highlighted).toHaveCSS('border-color', 'rgb(163, 155, 144)');
});

test('buscar por texto lista coincidencias y navega', async ({ page }) => {
  await page.goto('/operator');
  await page.locator('[data-tab="bible"]').click();
  await page.locator('[data-bible-search]').fill('condenar al mundo');
  const match = page.locator('[data-match]');
  await expect(match).toHaveCount(1);
  await expect(match).toContainText('Juan 3:17');
  await match.click();
  await expect(page.locator('[data-verse-card]')).toHaveCount(3);
});

// Pedido del dueño: en plena reunión, cambiar de versión para mirar no debe tocar la pantalla.
test('cambiar de versión no cambia lo que se está proyectando; recién sale al elegir un versículo', async ({ page, browser }) => {
  await fetch(`${base}/api/projection/clear`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ on: false }) });
  await page.goto('/operator');
  await page.locator('[data-tab="bible"]').click();
  await page.locator('[data-version="PRUEBA"]').click();
  await page.locator('[data-verse-card]').nth(1).click();
  await expect(page.locator('[data-live-pill]')).toContainText('Juan 3 · 2/3');
  const output = await browser.newPage();
  await output.goto('/output/public');
  await expect(output.locator('[data-slide-content]')).toContainText('Juan 3:17 · PRUEBA');

  // se cambia de versión: el operador ve la otra, la pantalla sigue con la que estaba
  await page.locator('[data-version="OTRA"]').click();
  await expect(page.locator('[data-version="OTRA"]')).toHaveCSS('background-color', 'rgb(255, 106, 26)');
  await expect(page.locator('[data-verse-card]')).toHaveCount(3);
  await expect(page.locator('[data-verse-card] [data-live-chip]')).toHaveCount(0); // nada de esta versión está en vivo
  await expect(page.locator('[data-live-pill]')).toContainText('Juan 3 · 2/3');
  await expect(output.locator('[data-slide-content]')).toContainText('Juan 3:17 · PRUEBA');

  // recién al elegir un versículo sale en la versión nueva
  await page.locator('[data-verse-card]').nth(0).click();
  await expect(output.locator('[data-slide-content]')).toContainText('Juan 3:16 · OTRA');
  await expect(page.locator('[data-verse-card]').nth(0).locator('[data-live-chip]')).toBeVisible();
  await output.close();
});

test('en modo tabla se elige libro por testamento y después capítulo; el modo se recuerda', async ({ page }) => {
  await page.goto('/operator');
  await page.locator('[data-tab="bible"]').click();
  // por defecto sigue la cascada de siempre
  await expect(page.locator('[data-book]')).toBeVisible();

  await page.locator('[data-bible-layout="table"]').click();
  await expect(page.locator('[data-book]')).toHaveCount(0);
  const firstCard = page.locator('[data-verse-card]').first();
  const cardBefore = (await firstCard.boundingBox())!;
  await page.locator('[data-book-picker]').click();
  // la tabla es una ventana encima de todo: no empuja los versículos, y se cierra tocando afuera
  await expect(page.locator('[data-book-overlay]')).toHaveCSS('position', 'fixed');
  expect((await firstCard.boundingBox())!.y).toBe(cardBefore.y);
  const table = (await page.locator('[data-book-table]').boundingBox())!;
  expect(table.y).toBeGreaterThan(0);
  expect(table.y + table.height).toBeLessThan(1080);
  await page.screenshot({ path: 'test-results/bible-table.png' });
  await page.mouse.click(10, 10);
  await expect(page.locator('[data-book-table]')).toHaveCount(0);
  await page.locator('[data-book-picker]').click();
  // la versión de prueba solo trae Juan: aparece bajo Nuevo Testamento y no hay sección vacía de Antiguo
  await expect(page.locator('[data-testament="nt"]')).toHaveText('NUEVO TESTAMENTO');
  await expect(page.locator('[data-testament="ot"]')).toHaveCount(0);
  await expect(page.locator('[data-testament="nt"]')).toHaveCSS('font-size', '11px'); // rótulo chico

  await page.locator('[data-book-cell="43"]').click();
  await page.locator('[data-chapter-cell="3"]').click();
  await expect(page.locator('[data-book-table]')).toHaveCount(0); // se cierra sola al elegir
  await expect(page.locator('[data-book-picker]')).toContainText('Juan 3');
  await expect(page.locator('[data-verse-card]')).toHaveCount(3);

  await page.reload();
  await page.locator('[data-tab="bible"]').click();
  await expect(page.locator('[data-book-picker]')).toBeVisible();
  await page.locator('[data-bible-layout="list"]').click();
  await expect(page.locator('[data-book]')).toBeVisible();
});

test('en modo menú los libros quedan siempre a la vista y el libro elegido muestra sus capítulos', async ({ page }) => {
  await page.goto('/operator');
  await page.locator('[data-tab="bible"]').click();
  await page.locator('[data-bible-layout="menu"]').click();

  // sin desplegables ni botón: el menú está siempre abierto al lado de los versículos
  await expect(page.locator('[data-book]')).toHaveCount(0);
  await expect(page.locator('[data-book-picker]')).toHaveCount(0);
  const nav = page.locator('[data-bible-nav]');
  await expect(nav.locator('[data-testament="nt"]')).toHaveText('NUEVO TESTAMENTO');
  await expect(nav.locator('[data-nav-book="43"]')).toHaveText('Juan');
  await expect(nav.locator('[data-nav-chapter="3"]')).toHaveCSS('background-color', 'rgb(255, 106, 26)'); // capítulo actual

  // elegir otro capítulo y volver: los versículos siguen el menú
  await nav.locator('[data-nav-chapter="1"]').click();
  await expect(page.locator('[data-verse-card]')).toHaveCount(0); // la versión de prueba solo trae el capítulo 3
  await nav.locator('[data-nav-chapter="3"]').click();
  const cards = page.locator('[data-verse-card]');
  await expect(cards).toHaveCount(3);
  // el menú queda a la izquierda de los versículos, sin taparlos
  const navBox = (await nav.boundingBox())!;
  const cardBox = (await cards.first().boundingBox())!;
  expect(navBox.x + navBox.width).toBeLessThanOrEqual(cardBox.x);
  await page.screenshot({ path: 'test-results/bible-menu.png' });

  await page.reload();
  await page.locator('[data-tab="bible"]').click();
  await expect(page.locator('[data-bible-nav]')).toBeVisible(); // el modo se recuerda
  await page.locator('[data-bible-layout="list"]').click();
  await expect(page.locator('[data-bible-nav]')).toHaveCount(0);
  await expect(page.locator('[data-book]')).toBeVisible();
});

test('el tamaño de los cuadros es independiente en cascada, tabla y menú (y del de las canciones)', async ({ page }) => {
  await page.goto('/operator');
  const size = page.locator('[data-grid-size]');
  const columns = async () =>
    (await page.locator('[data-verse-card]').first().evaluate((el) => getComputedStyle(el.parentElement!).gridTemplateColumns)).split(' ').length;
  await page.locator('[data-tab="bible"]').click();

  await size.fill('2'); // cascada: cuadros chicos (6 columnas)
  expect(await columns()).toBe(6);
  await page.locator('[data-bible-layout="table"]').click();
  await expect(size).toHaveValue('5'); // la tabla no hereda el de la cascada
  await size.fill('6'); // tabla: cuadros grandes (2 columnas)
  expect(await columns()).toBe(2);
  await page.locator('[data-bible-layout="menu"]').click();
  await expect(size).toHaveValue('5');
  await size.fill('4');

  // cada forma conserva el suyo, también después de recargar
  await page.reload();
  await page.locator('[data-tab="bible"]').click();
  await expect(size).toHaveValue('4');
  expect(await columns()).toBe(4);
  await page.locator('[data-bible-layout="table"]').click();
  await expect(size).toHaveValue('6');
  await page.locator('[data-bible-layout="list"]').click();
  await expect(size).toHaveValue('2');
  expect(await columns()).toBe(6);

  // y las canciones siguen con su propio tamaño
  await page.locator('[data-tab="songs"]').click();
  await expect(size).toHaveValue('5');
});

test('la Biblia recuerda versión y pasaje al cambiar de pestaña y al recargar', async ({ page }) => {
  await page.goto('/operator');
  await page.locator('[data-tab="bible"]').click();
  await page.locator('[data-version="OTRA"]').click();
  await page.locator('[data-bible-search]').fill('jn 3 18');
  const highlighted = page.locator('[data-verse-card]', { hasText: 'no es condenado' });
  await expect(highlighted).toHaveCSS('border-color', 'rgb(163, 155, 144)');

  const expectRemembered = async () => {
    await expect(page.locator('[data-version="OTRA"]')).toHaveCSS('background-color', 'rgb(255, 106, 26)');
    await expect(highlighted).toHaveCSS('border-color', 'rgb(163, 155, 144)');
  };
  await page.locator('[data-tab="songs"]').click();
  await page.locator('[data-tab="bible"]').click();
  await expectRemembered();

  await page.reload();
  await page.locator('[data-tab="bible"]').click();
  await expectRemembered();
});
