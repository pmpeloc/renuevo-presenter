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
    const right = await box(page.locator('[data-look]'));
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

  test('las ventanas (Atajos, Ajustes) entran enteras aunque su contenido sea más alto que la pantalla', async ({ page }) => {
    await page.goto('/operator');
    await page.locator('[data-settings-btn]').click();
    await page.locator('[data-shortcuts-btn]').click();
    const panel = await box(page.locator('[data-shortcuts-panel]'));
    expect(panel.y).toBeGreaterThanOrEqual(0);
    expect(panel.y + panel.height).toBeLessThanOrEqual(465);
    await page.screenshot({ path: 'test-results/zoom-netbook-atajos.png' });
    await page.locator('[data-shortcuts-close]').click();

    // Ajustes es larga: tiene que quedar dentro de la pantalla y desplazarse por dentro
    const settings = await box(page.locator('[data-settings-panel]'));
    expect(settings.y).toBeGreaterThanOrEqual(0);
    expect(settings.y + settings.height).toBeLessThanOrEqual(465);
    await page.screenshot({ path: 'test-results/zoom-netbook-ajustes.png' });
  });
});

// Reporte del dueño: en la netbook la ventana del editor de letras quedaba corrida hacia
// abajo, sin verse Guardar/Cancelar. La ventana tiene que entrar entera en cualquier tamaño.
for (const [width, height] of [[911, 465], [962, 495], [1366, 716], [800, 420], [640, 260], [1920, 1080]]) {
  test(`el editor de letras entra entero en una ventana de ${width}x${height}`, async ({ page }) => {
    await page.setViewportSize({ width, height });
    await page.goto('/operator');
    await page.locator('[data-new-song]').click();
    // una canción normal, de muchas diapositivas: la vista previa es más alta que la pantalla
    await page.locator('[data-lyrics-input]').fill(Array.from({ length: 24 }, (_, i) => `estrofa ${i + 1}\nsegunda línea`).join('\n\n'));

    const editor = await box(page.locator('[data-song-editor]'));
    expect(editor.y).toBeGreaterThanOrEqual(0);
    expect(editor.y + editor.height).toBeLessThanOrEqual(height);
    expect(editor.x).toBeGreaterThanOrEqual(0);
    expect(editor.x + editor.width).toBeLessThanOrEqual(width);
    // y sus botones quedan a la vista y se pueden tocar
    for (const button of ['[data-save-btn]', '[data-cancel-btn]', '[data-format-menu-btn]', '[data-lyrics-width-btn]']) {
      const b = await box(page.locator(button));
      expect(b.y).toBeGreaterThanOrEqual(0);
      expect(b.y + b.height).toBeLessThanOrEqual(height);
    }
    await page.locator('[data-cancel-btn]').click();
    await expect(page.locator('[data-song-editor]')).toHaveCount(0);
  });
}

// Reporte del dueño: en la netbook (1366x768) Ajustes obligaba a desplazarse para ver todo.
// 1366x698 es lo que queda de esa pantalla sin la barra de tareas ni el título de la ventana.
for (const [width, height] of [[1366, 698], [1366, 768], [1920, 1080]]) {
  test(`Ajustes entra entera, sin desplazarse, en una ventana de ${width}x${height}`, async ({ page }) => {
    await page.setViewportSize({ width, height });
    await page.goto('/operator');
    await page.locator('[data-settings-btn]').click();
    const panel = page.locator('[data-settings-panel]');
    await expect(page.locator('[data-remote-qr]').first()).toBeVisible(); // ya cargó todo su contenido
    const size = await panel.evaluate((el) => ({ content: el.scrollHeight, shown: el.clientHeight }));
    expect(size.content).toBeLessThanOrEqual(size.shown);
    const b = await box(panel);
    expect(b.y).toBeGreaterThanOrEqual(0);
    expect(b.y + b.height).toBeLessThanOrEqual(height);
    await page.screenshot({ path: `test-results/ajustes-${width}x${height}.png` });
  });
}

test('en una pantalla grande no cambia nada', async ({ page }) => {
  await page.goto('/operator');
  await expect(page.locator('html')).toHaveCSS('zoom', '1');
});

test('el remoto y las salidas no se achican', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto('/remote');
  await expect(page.locator('html')).toHaveCSS('zoom', '1');
});
