import { expect, test } from '@playwright/test';

const base = 'http://127.0.0.1:7788';
const orange = 'rgb(255, 106, 26)';

async function api(path: string, body: unknown = {}) {
  const response = await fetch(`${base}/api/${path}`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });
  if (!response.ok) throw new Error(`${path}: ${response.status}`);
}

test.beforeEach(async () => {
  await api('projection/clear', { on: false });
});
test.afterEach(async () => {
  await api('projection/clear', { on: false });
});

test('por defecto 1, 2 y 3 cambian entre letras, diapositivas y Biblia', async ({ page }) => {
  await page.goto('/operator');
  await page.keyboard.press('3');
  await expect(page.locator('[data-tab="bible"]')).toHaveCSS('color', orange);
  await page.keyboard.press('2');
  await expect(page.locator('[data-tab="pptx"]')).toHaveCSS('color', orange);
  await page.keyboard.press('1');
  await expect(page.locator('[data-tab="songs"]')).toHaveCSS('color', orange);

  // escribiendo en un cuadro de texto el atajo no actúa
  await page.locator('[data-search]').fill('');
  await page.locator('[data-search]').press('3');
  await expect(page.locator('[data-search]')).toHaveValue('3');
  await expect(page.locator('[data-tab="songs"]')).toHaveCSS('color', orange);
});

// Después de mover un control deslizante (tamaño de miniaturas, barra del video) el teclado
// quedaba "muerto": las teclas iban al control y no pasaban de diapositiva ni actuaban los atajos.
test('el teclado sigue funcionando después de tocar un control deslizante', async ({ page }) => {
  await api('projection/live', { id: 'e2e-teclado', title: 'Teclado', kind: 'bible', slides: [{ text: 'uno' }, { text: 'dos' }, { text: 'tres' }], index: 0 });
  await page.goto('/operator');
  const size = page.locator('[data-grid-size]');
  await size.focus(); // como queda después de arrastrarlo con el mouse
  await expect(size).toBeFocused();

  await page.keyboard.press('ArrowRight');
  await expect(page.locator('[data-live-pill]')).toContainText('2/3');
  await expect(size).toHaveValue('5'); // la flecha pasó de diapositiva, no movió el control
  await page.keyboard.press('ArrowLeft');
  await expect(page.locator('[data-live-pill]')).toContainText('1/3');
  await page.keyboard.press('3');
  await expect(page.locator('[data-tab="bible"]')).toHaveCSS('color', orange);

  // en un cuadro de texto, en cambio, las teclas son para escribir
  await page.keyboard.press('1');
  await page.locator('[data-search]').fill('');
  await page.locator('[data-search]').press('ArrowRight');
  await expect(page.locator('[data-live-pill]')).toContainText('1/3');
});

test('los atajos de pantalla negra y EN VIVO ponen y sacan con la misma tecla', async ({ page }) => {
  await page.goto('/operator');
  await page.locator('[data-shortcuts-btn]').click();
  await page.locator('[data-shortcut="black"]').click();
  await page.keyboard.press('F6');
  await page.locator('[data-shortcut="outputs"]').click();
  await page.keyboard.press('F7');
  await page.locator('[data-shortcuts-close]').click();

  for (let round = 0; round < 2; round++) {
    await page.keyboard.press('F6');
    await expect(page.locator('[data-black-btn]')).toHaveCSS('background-color', orange);
    await page.keyboard.press('F6');
    await expect(page.locator('[data-black-btn]')).not.toHaveCSS('background-color', orange);

    await page.keyboard.press('F7');
    await expect(page.locator('[data-outputs-btn]')).not.toHaveCSS('background-color', orange);
    await page.keyboard.press('F7');
    await expect(page.locator('[data-outputs-btn]')).toHaveCSS('background-color', orange);
  }
});

test('se asigna F2 a "quitar la letra", funciona, se recuerda y se puede sacar', async ({ page }) => {
  await page.goto('/operator');
  await page.locator('[data-shortcuts-btn]').click();
  const clear = page.locator('[data-shortcut="clear"]');
  await expect(clear).toHaveText('Sin atajo');

  await clear.click();
  await expect(clear).toHaveText('Apretá una tecla…');
  await page.keyboard.press('ArrowRight'); // reservada: sigue esperando
  await expect(clear).toHaveText('Apretá una tecla…');
  await page.keyboard.press('F2');
  await expect(clear).toHaveText('F2');
  // mientras se elige la tecla no se dispara nada en la proyección
  await expect(page.locator('[data-clear-btn]')).not.toHaveCSS('background-color', orange);

  // una tecla ya usada pasa a la acción nueva
  await page.locator('[data-shortcut="black"]').click();
  await page.keyboard.press('1');
  await expect(page.locator('[data-shortcut="black"]')).toHaveText('1');
  await expect(page.locator('[data-shortcut="tabSongs"]')).toHaveText('Sin atajo');
  await page.locator('[data-shortcut="black"]').click();
  await page.keyboard.press('Delete');
  await expect(page.locator('[data-shortcut="black"]')).toHaveText('Sin atajo');
  await page.locator('[data-shortcuts-close]').click();

  await page.keyboard.press('F2');
  await expect(page.locator('[data-clear-btn]')).toHaveCSS('background-color', orange);
  await page.keyboard.press('F2');
  await expect(page.locator('[data-clear-btn]')).not.toHaveCSS('background-color', orange);

  // queda guardado en esta compu
  await page.reload();
  await page.keyboard.press('F2');
  await expect(page.locator('[data-clear-btn]')).toHaveCSS('background-color', orange);

  // restablecer vuelve a los de fábrica
  await page.locator('[data-shortcuts-btn]').click();
  await page.locator('[data-shortcuts-reset]').click();
  await expect(clear).toHaveText('Sin atajo');
  await expect(page.locator('[data-shortcut="tabSongs"]')).toHaveText('1');
});
