import { expect, test, type Locator, type Page } from '@playwright/test';

const box = async (locator: Locator) => (await locator.boundingBox())!;

// arrastra una manija desde su centro hasta (x, y) de la ventana
async function drag(page: Page, handle: Locator, to: { x?: number; y?: number }) {
  const from = await box(handle);
  const start = { x: from.x + from.width / 2, y: from.y + from.height / 2 };
  await page.mouse.move(start.x, start.y);
  await page.mouse.down();
  await page.mouse.move(to.x ?? start.x, to.y ?? start.y, { steps: 5 });
  await page.mouse.up();
}

test('las columnas del operador se estiran y achican arrastrando sus bordes, y se recuerda', async ({ page }) => {
  await page.goto('/operator');
  const left = page.locator('[data-left-column]');
  const right = page.locator('[data-right-column]');
  expect((await box(left)).width).toBe(350); // como siempre, hasta que se toque

  // columna izquierda (SERVICIO y CANCIONES): más ancha
  await drag(page, page.locator('[data-left-resize]'), { x: 500 });
  expect(Math.abs((await box(left)).width - 500)).toBeLessThan(6);

  // columna derecha (pantallas): más ancha, y las vistas previas crecen con ella
  const previewBefore = (await box(page.locator('[data-stage-mini-current]'))).width;
  await drag(page, page.locator('[data-right-resize]'), { x: 1920 - 600 });
  expect(Math.abs((await box(right)).x - (1920 - 600))).toBeLessThan(6);
  expect((await box(page.locator('[data-stage-mini-current]'))).width).toBeGreaterThan(previewBefore + 100);

  // borde entre SERVICIO y CANCIONES: SERVICIO más chico, CANCIONES más grande
  const serviceBefore = (await box(page.locator('[data-service-box]'))).height;
  const handle = await box(page.locator('[data-service-resize]'));
  await drag(page, page.locator('[data-service-resize]'), { y: handle.y - 120 });
  const serviceAfter = (await box(page.locator('[data-service-box]'))).height;
  expect(Math.abs(serviceBefore - serviceAfter - 120)).toBeLessThan(8);
  await page.screenshot({ path: 'test-results/layout-resized.png' });

  // nada se pisa: la grilla del centro sigue entre las dos columnas
  const tabs = await box(page.locator('[data-tab="songs"]'));
  expect(tabs.x).toBeGreaterThanOrEqual((await box(left)).x + (await box(left)).width);

  await page.reload();
  expect(Math.abs((await box(left)).width - 500)).toBeLessThan(6);
  expect(Math.abs((await box(right)).x - (1920 - 600))).toBeLessThan(6);
  expect(Math.abs((await box(page.locator('[data-service-box]'))).height - serviceAfter)).toBeLessThan(3);
});

test('las columnas no se pueden achicar hasta desaparecer', async ({ page }) => {
  await page.goto('/operator');
  await drag(page, page.locator('[data-left-resize]'), { x: 5 });
  expect((await box(page.locator('[data-left-column]'))).width).toBe(240);
  await drag(page, page.locator('[data-right-resize]'), { x: 1915 });
  expect((await box(page.locator('[data-right-column]'))).width).toBeGreaterThanOrEqual(280);
  await drag(page, page.locator('[data-service-resize]'), { y: 70 });
  expect((await box(page.locator('[data-service-box]'))).height).toBeGreaterThanOrEqual(149);
});

test.describe('pantalla chica', () => {
  test.use({ viewport: { width: 911, height: 465 } });

  test('con zoom, el borde de la columna sigue al mouse', async ({ page }) => {
    await page.goto('/operator');
    await drag(page, page.locator('[data-left-resize]'), { x: 300 });
    const left = await box(page.locator('[data-left-column]'));
    expect(Math.abs(left.x + left.width - 300)).toBeLessThan(6);
  });
});
