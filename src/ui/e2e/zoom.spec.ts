import { expect, test, type Locator } from '@playwright/test';

const box = async (locator: Locator) => (await locator.boundingBox())!;

// La netbook del reporte: 1366x768 con Windows al 150 % = 911x465 px de página.
test.describe('pantalla chica', () => {
  test.use({ viewport: { width: 911, height: 465 } });

  test('el operador se achica solo y las columnas no se pisan', async ({ page }) => {
    await page.goto('/operator');
    await expect(page.locator('html')).toHaveCSS('zoom', /^0\.58/);

    // la pestaña "Presentaciones" ya no queda debajo de la columna derecha
    const tabs = await box(page.locator('[data-tab="pptx"]'));
    const right = await box(page.locator('[data-pos="top"]'));
    expect(tabs.x + tabs.width).toBeLessThan(right.x);
    // ni los botones de arriba se salen de la ventana
    const live = await box(page.locator('[data-outputs-btn]'));
    expect(live.x + live.width).toBeLessThanOrEqual(911);
    // y el panel de medios termina justo en el borde de abajo
    const panel = await box(page.locator('[data-media-panel]'));
    expect(Math.round(panel.y + panel.height)).toBe(465);
    await page.screenshot({ path: 'test-results/zoom-netbook.png' });
  });

  test('con zoom, el borde del panel de medios sigue al mouse', async ({ page }) => {
    await page.goto('/operator');
    const handle = await box(page.locator('[data-media-resize]'));
    await page.mouse.move(handle.x + handle.width / 2, handle.y + handle.height / 2);
    await page.mouse.down();
    await page.mouse.move(handle.x + handle.width / 2, 200, { steps: 5 });
    await page.mouse.up();

    const panel = await box(page.locator('[data-media-panel]'));
    expect(Math.abs(panel.y - 200)).toBeLessThan(6); // el borde quedó donde se soltó el mouse
  });

  test('las ventanas (Ajustes) usan el alto disponible y no media pantalla', async ({ page }) => {
    await page.goto('/operator');
    await page.locator('[data-shortcuts-btn]').click();
    const panel = await box(page.locator('[data-shortcuts-panel]'));
    expect(panel.y).toBeGreaterThanOrEqual(0);
    expect(panel.y + panel.height).toBeLessThanOrEqual(465);
    await page.screenshot({ path: 'test-results/zoom-netbook-atajos.png' });
  });
});

test('en una pantalla grande no cambia nada', async ({ page }) => {
  await page.goto('/operator');
  await expect(page.locator('html')).toHaveCSS('zoom', '1');
});

test('el remoto y las salidas no se achican', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto('/remote');
  await expect(page.locator('html')).toHaveCSS('zoom', '1');
});
