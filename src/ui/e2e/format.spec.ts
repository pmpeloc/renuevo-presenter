import { expect, test } from '@playwright/test';

const base = 'http://127.0.0.1:7788';
const yellow = 'rgb(255, 212, 0)';
const white = 'rgb(255, 255, 255)';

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

const defaultDisplay = { position: 'middle', blackBox: true, fontFamily: 'Outfit', sizeVh: 10 };

test.beforeEach(async () => {
  await api('projection/display', defaultDisplay);
  await api('projection/black', { on: false });
  await api('projection/clear', { on: false });
  await api('projection/outputs', { on: true });
});
test.afterAll(async () => {
  await api('projection/display', defaultDisplay);
});

test('el formato por partes de una canción sale en la pantalla y no ensucia escenario ni remoto', async ({ page, browser }) => {
  await api('projection/live', {
    title: 'Con formato',
    kind: 'song',
    slides: [{ text: 'Santo [b]Santo[/b]\n[color=#FFD400][u]Rey[/u] de reyes[/color] [size=150]¡Aleluya![/size]' }, { text: '[i]segunda[/i]' }],
  });

  await page.goto('/output/public');
  const content = page.locator('[data-slide-content]');
  await expect(content).toHaveText('Santo Santo\nRey de reyes ¡Aleluya!', { useInnerText: true }); // ninguna marca a la vista
  await expect(content.getByText('Santo', { exact: true }).last()).toHaveCSS('font-weight', '900');
  const rey = content.getByText('Rey', { exact: true });
  await expect(rey).toHaveCSS('color', yellow);
  await expect(rey).toHaveCSS('text-decoration-line', 'underline');
  await expect(content.getByText('de reyes')).toHaveCSS('color', yellow);
  // tamaño 150 % respecto del resto de la letra
  const baseSize = parseFloat(await content.evaluate((el) => getComputedStyle(el).fontSize));
  const bigSize = parseFloat(await content.getByText('¡Aleluya!').evaluate((el) => getComputedStyle(el).fontSize));
  expect(bigSize / baseSize).toBeCloseTo(1.5, 1);
  await page.screenshot({ path: 'test-results/public-rich.png' });

  const stage = await browser.newPage();
  await stage.goto('/output/stage');
  await expect(stage.getByTestId('stage-current-text')).toHaveText('Santo Santo\nRey de reyes ¡Aleluya!', { useInnerText: true });
  await expect(stage.getByTestId('stage-next-text')).toHaveText('segunda');

  const phone = await browser.newPage({ viewport: { width: 390, height: 844 } });
  await phone.goto('/remote');
  await expect(phone.locator('[data-remote-slide]').first()).toContainText('Rey de reyes');
  await expect(phone.locator('[data-remote-slide]').first()).not.toContainText('[');
});

test('un versículo con corchetes no se toma como formato', async ({ page }) => {
  await api('projection/live', { title: 'Juan 1', kind: 'bible', slides: [{ text: 'siete [u] ocho [b]palabras[/b]', reference: 'Prueba 1:1' }] });
  await page.goto('/output/public');
  await expect(page.locator('[data-slide-text]')).toHaveText('siete [u] ocho [b]palabras[/b]');
});

test('en el editor se selecciona una palabra y se le da negrita y color; la vista previa lo muestra', async ({ page }) => {
  const title = `Formato ${Date.now()}`;
  await page.goto('/operator');
  await page.locator('[data-new-song]').click();
  await page.locator('[data-title-input]').fill(title);
  const lyrics = page.locator('[data-lyrics-input]');
  await lyrics.fill('Santo es el Señor');

  // el formato está tras el botón de arriba a la derecha y se despliega hacia abajo
  await expect(page.locator('[data-format-bar]')).toHaveCount(0);
  await page.locator('[data-format-menu-btn]').click();
  await expect(page.locator('[data-format-bar]')).toBeVisible();
  // seleccionar "Santo" y aplicar negrita + amarillo
  await lyrics.evaluate((el: HTMLTextAreaElement) => el.setSelectionRange(0, 5));
  await page.locator('[data-format="b"]').click();
  await expect(lyrics).toHaveValue('[b]Santo[/b] es el Señor');
  await page.locator('[data-format-color="#FFD400"]').click();
  await expect(lyrics).toHaveValue('[color=#FFD400][b]Santo[/b][/color] es el Señor');
  // la vista previa de al lado ya lo muestra con formato y sin marcas
  const preview = page.locator('.editor-grid [data-slide-text]').first();
  await expect(preview).toHaveText('Santo es el Señor');
  await expect(preview.getByText('Santo', { exact: true })).toHaveCSS('color', yellow);

  // sin selección, el botón actúa sobre la línea del cursor
  await lyrics.evaluate((el: HTMLTextAreaElement) => el.setSelectionRange(el.value.length, el.value.length));
  await page.locator('[data-format="i"]').click();
  await expect(lyrics).toHaveValue('[i][color=#FFD400][b]Santo[/b][/color] es el Señor[/i]');
  // y "Quitar formato" deja la letra limpia
  await lyrics.evaluate((el: HTMLTextAreaElement) => el.setSelectionRange(0, 0));
  await page.locator('[data-format="clear"]').click();
  await expect(lyrics).toHaveValue('Santo es el Señor');

  await lyrics.evaluate((el: HTMLTextAreaElement) => el.setSelectionRange(12, 17));
  await page.locator('[data-format="u"]').click();
  await page.locator('[data-save-btn]').click();

  // se busca igual que siempre, aunque la letra tenga marcas
  await page.locator('[data-search]').fill('el señor');
  await page.locator('[data-result]', { hasText: title }).click();
  const card = page.locator('[data-slide-card]').first();
  await expect(card.locator('[data-slide-text]')).toHaveText('Santo es el Señor');
  await expect(card.getByText('Señor', { exact: true })).toHaveCSS('text-decoration-line', 'underline');
});

test('Ajustes: estilo general separado para canciones y para versículos', async ({ page, browser }) => {
  await api('projection/live', { title: 'Canción', kind: 'song', slides: [{ text: 'Sublime gracia' }] });
  await page.goto('/operator');
  await page.locator('[data-settings-btn]').click();
  await page.locator('[data-style-color="song:#FFD400"]').click();
  await page.locator('[data-style-toggle="song:italic"]').click();
  await page.locator('[data-style-toggle="song:bold"]').click(); // viene prendida: se apaga
  await page.locator('[data-style-toggle="verse:underline"]').click();

  const output = await browser.newPage();
  await output.goto('/output/public');
  const text = output.locator('[data-slide-text]');
  await expect(text).toHaveCSS('color', yellow);
  await expect(text).toHaveCSS('font-style', 'italic');
  await expect(text).toHaveCSS('font-weight', '400');
  await expect(text).toHaveCSS('text-decoration-line', 'none'); // el subrayado es solo de los versículos

  await api('projection/live', { title: 'Juan 3', kind: 'bible', slides: [{ text: 'Porque de tal manera', reference: 'Juan 3:16 · RVR1960' }] });
  await expect(text).toHaveText('Porque de tal manera');
  await expect(text).toHaveCSS('text-decoration-line', 'underline');
  await expect(text).toHaveCSS('color', white); // el amarillo es solo de las canciones
  await expect(text).toHaveCSS('font-weight', '700');
  await expect(text).toHaveCSS('font-style', 'normal');
  // la cita no hereda el subrayado
  await expect(output.getByText('Juan 3:16 · RVR1960')).toHaveCSS('text-decoration-line', 'none');
});
