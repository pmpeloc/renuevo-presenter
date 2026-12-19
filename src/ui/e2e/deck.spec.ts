import { expect, test } from '@playwright/test';
import { mkdirSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';

const base = 'http://127.0.0.1:7788';
const folder = resolve('test-results/e2e-deck-html');

async function api(path: string, body: unknown = {}) {
  const response = await fetch(`${base}/api/${path}`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });
  if (!response.ok) throw new Error(`${path}: ${response.status}`);
}

// deck mínimo que cumple el contrato: .slide + aside.notes + #N/hashchange
const deckHtml = `<!doctype html><html><head><title>Deck E2E</title>
<style>.slide{display:none}.slide.active{display:block}.notes{display:none}</style></head><body>
<section class="slide"><h1>Uno</h1><aside class="notes"><p>Primer apunte con <strong>negrita</strong>, <mark>resaltado</mark> y <span style="color: #ff0000">rojo</span><script>window.bad = 1</script><img src="x"><a href="https://ejemplo.com" onclick="bad()">enlace</a></p></aside></section>
<section class="slide"><h1>Dos</h1><aside class="notes"><ul><li>Punto A</li><li>Punto B</li></ul></aside></section>
<section class="slide"><h1>Tres</h1><aside class="notes"><p>Tercer apunte</p><div style="background: #3a1414; border-left: 4px solid #e05555; padding: .5em .8em; border-radius: 8px; color: #ffb3b3; position: fixed; width: 9999px" data-x="1"><strong>Juan 3:16</strong> caja <u>roja</u> <span style="text-decoration: underline; background: url(x.png)">subrayada</span></div></aside></section>
<script>
const show = () => {
  const n = Math.max(1, parseInt(location.hash.slice(1)) || 1);
  document.querySelectorAll('.slide').forEach((s, i) => s.classList.toggle('active', i === n - 1));
  document.body.dataset.slide = String(n);
};
addEventListener('hashchange', show); show();
</script></body></html>`;

test.beforeAll(() => {
  mkdirSync(resolve(folder, 'img'), { recursive: true });
  writeFileSync(resolve(folder, 'index.html'), deckHtml);
  writeFileSync(resolve(folder, 'notas.html'), '<html><body>bosquejo aparte</body></html>');
  writeFileSync(resolve(folder, 'img/a.txt'), 'x');
});

test('subir una carpeta HTML, proyectarla y verla en la vista moderador', async ({ page, browser }) => {
  await api('service/clear');
  await api('projection/black', { on: false });
  await api('projection/clear', { on: false });

  await page.goto('/operator');
  await page.locator('[data-deck-input]').setInputFiles(folder);
  await page.locator('[data-service-toggle]').click(); // el servicio es una ventana aparte
  const item = page.locator('[data-service-item]', { hasText: 'Deck E2E' });
  await expect(item).toBeVisible();
  // al terminar la carga ya se ven las diapositivas, pero nada sale en vivo sin clic del operador
  const cards = page.locator('[data-deck-card]');
  await expect(cards).toHaveCount(3);
  await expect(page.locator('[data-live-chip]')).toHaveCount(0);
  await item.click();
  await expect(cards).toHaveCount(3);
  await cards.nth(1).click();
  await expect(cards.nth(1).locator('[data-live-chip]')).toBeVisible();

  const output = await browser.newPage();
  await output.goto('/output/public');
  const frame = output.frameLocator('[data-deck-frame]');
  await expect(frame.locator('body')).toHaveAttribute('data-slide', '2');

  // Limpiar saca la presentación de la salida y de la vista previa; de nuevo, vuelve donde estaba
  const preview = page.locator('[data-right-column] [data-deck-frame]');
  await expect(preview).toHaveCount(1);
  await page.locator('[data-clear-btn]').click();
  await expect(output.locator('[data-deck-frame]')).toHaveCount(0);
  await expect(preview).toHaveCount(0);
  await page.locator('[data-clear-btn]').click();
  await expect(frame.locator('body')).toHaveAttribute('data-slide', '2');
  await expect(preview).toHaveCount(1);

  const phone = await browser.newPage({ viewport: { width: 390, height: 844 } });
  await phone.goto('/remote');
  await expect(phone.locator('[data-moderator-notes]')).toContainText('Punto A');
  await expect(phone.locator('[data-moderator-thumb]')).toHaveCount(3);

  // cambiar de diapositiva no debe recrear las miniaturas (cada iframe es el deck completo)
  await phone.locator('[data-moderator-thumb] iframe').first().evaluate((el) => ((el as unknown as { keep: boolean }).keep = true));
  await phone.locator('[data-remote-next]').click();
  await expect(phone.locator('[data-moderator-notes]')).toContainText('Tercer apunte');
  expect(await phone.locator('[data-moderator-thumb] iframe').first().evaluate((el) => (el as unknown as { keep?: boolean }).keep)).toBe(true);
  // la salida pública sigue al deck solo por hashchange (sin recargar)
  await expect(frame.locator('body')).toHaveAttribute('data-slide', '3');
  await phone.screenshot({ path: 'test-results/deck-moderator.png' });

  await phone.locator('[data-moderator-thumb]').nth(0).click();
  await expect(phone.locator('[data-moderator-notes]')).toContainText('Primer apunte');
  await expect(frame.locator('body')).toHaveAttribute('data-slide', '1');
});

test('el remoto sigue en el deck si la compu proyecta otra cosa, y lo retoma con un toque', async ({ browser }) => {
  const items = (await (await fetch(`${base}/api/service`)).json()) as { kind: string; refId: string; title: string }[];
  const deck = items.find((i) => i.kind === 'html' && i.title.includes('Deck E2E'))!;
  await api('projection/deck', { id: deck.refId, index: 1 });

  const phone = await browser.newPage({ viewport: { width: 390, height: 844 } });
  await phone.goto('/remote');
  await expect(phone.locator('[data-moderator-notes]')).toContainText('Punto A');
  await expect(phone.locator('[data-remote-offair]')).toHaveCount(0);

  // la compu pasa a un versículo: el celular no cambia de vista
  await api('projection/live', { id: 'e2e-versiculo', title: 'Versículo', kind: 'bible', slides: [{ text: 'Porque de tal manera' }], index: 0 });
  await expect(phone.locator('[data-remote-offair]')).toBeVisible();
  await expect(phone.locator('[data-moderator-notes]')).toContainText('Punto A');
  await expect(phone.locator('[data-moderator-thumb]')).toHaveCount(3);

  // tocar una diapositiva vuelve a poner el deck en vivo en esa posición
  await phone.locator('[data-moderator-thumb]').nth(2).click();
  await expect(phone.locator('[data-remote-offair]')).toHaveCount(0);
  await expect(phone.locator('[data-remote-pill]')).toHaveText('3/3');
  await expect(phone.locator('[data-moderator-notes]')).toContainText('Tercer apunte');
  await phone.screenshot({ path: 'test-results/deck-remote-retake.png' });
});

test('fuera del aire, las flechas del celular mueven la presentación y no lo que puso la compu', async ({ browser }) => {
  const items = (await (await fetch(`${base}/api/service`)).json()) as { kind: string; refId: string; title: string }[];
  const deck = items.find((i) => i.kind === 'html' && i.title.includes('Deck E2E'))!;
  await api('projection/deck', { id: deck.refId, index: 0 });

  const phone = await browser.newPage({ viewport: { width: 390, height: 844 } });
  await phone.goto('/remote');
  await expect(phone.locator('[data-moderator-notes]')).toContainText('Primer apunte');

  // la compu muestra un pasaje de varios versículos mientras el que predica sigue con su celular
  await api('projection/live', { id: 'e2e-pasaje', title: 'Pasaje', kind: 'bible', slides: [{ text: 'v1' }, { text: 'v2' }, { text: 'v3' }, { text: 'v4' }], index: 0 });
  await expect(phone.locator('[data-remote-offair]')).toBeVisible();
  await expect(phone.locator('[data-remote-pill]')).toHaveText('1/4');

  // "siguiente" avanza SU presentación y la devuelve al aire; no pasa de versículo
  await phone.locator('[data-remote-next]').click();
  await expect(phone.locator('[data-remote-offair]')).toHaveCount(0);
  await expect(phone.locator('[data-moderator-notes]')).toContainText('Punto A');
  await expect(phone.locator('[data-remote-pill]')).toHaveText('2/3'); // en vivo: el deck (3), no el pasaje (4)

  // y "anterior" igual
  await api('projection/live', { id: 'e2e-pasaje', title: 'Pasaje', kind: 'bible', slides: [{ text: 'v1' }, { text: 'v2' }], index: 1 });
  await expect(phone.locator('[data-remote-offair]')).toBeVisible();
  await phone.locator('[data-remote-prev]').click();
  await expect(phone.locator('[data-moderator-notes]')).toContainText('Primer apunte');
  await expect(phone.locator('[data-remote-pill]')).toHaveText('1/3');
});

test('en la notebook: modo predicación con apunte con formato, próximas, avance y teclado', async ({ browser }) => {
  const items = (await (await fetch(`${base}/api/service`)).json()) as { kind: string; refId: string; title: string }[];
  const deck = items.find((i) => i.kind === 'html' && i.title.includes('Deck E2E'))!;
  await api('projection/deck', { id: deck.refId, index: 0 });

  const notebook = await browser.newPage({ viewport: { width: 1366, height: 768 } });
  await notebook.goto('/remote');
  await expect(notebook.locator('[data-moderator-wide]')).toBeVisible();
  await expect(notebook.locator('[data-moderator-thumb]')).toHaveCount(0); // la tira es del celular

  // el formato del deck llega saneado: negrita, resaltado y color sí; script, imagen y enlace no
  const notes = notebook.locator('[data-moderator-notes-text]');
  await expect(notes.locator('strong')).toHaveText('negrita');
  await expect(notes.locator('strong')).toHaveCSS('color', 'rgb(255, 255, 255)'); // fuera de una caja, en blanco
  await expect(notes.locator('mark')).toHaveText('resaltado');
  await expect(notes.locator('span', { hasText: 'rojo' })).toHaveCSS('color', 'rgb(255, 0, 0)');
  await expect(notes).toContainText('enlace');
  await expect(notes.locator('script, img, a, [onclick]')).toHaveCount(0);
  expect(await notebook.evaluate(() => (window as unknown as { bad?: number }).bad)).toBeUndefined();
  // el apunte entra sin scroll
  const box = notebook.locator('[data-moderator-notes]');
  expect(await box.evaluate((el) => el.scrollHeight <= el.clientHeight)).toBe(true);

  // las próximas que quedan (2 de 3) y cuánto falta
  await expect(notebook.locator('[data-moderator-upcoming]')).toHaveCount(2);
  await expect(notebook.locator('[data-deck-left]')).toHaveText('faltan 2');
  await notebook.locator('[data-moderator-upcoming]').nth(1).click();
  await expect(notebook.locator('[data-remote-pill]')).toHaveText('3/3');
  await expect(notebook.locator('[data-deck-left]')).toHaveText('última');
  await expect(notebook.locator('[data-moderator-upcoming]')).toHaveCount(0);

  // teclado / control de presentaciones; la barra de avance salta a cualquiera
  await notebook.keyboard.press('ArrowLeft');
  await expect(notebook.locator('[data-remote-pill]')).toHaveText('2/3');
  await notebook.keyboard.press('PageDown');
  await expect(notebook.locator('[data-remote-pill]')).toHaveText('3/3');
  await notebook.locator('[data-deck-progress-step]').nth(0).click();
  await expect(notebook.locator('[data-remote-pill]')).toHaveText('1/3');

  // la compu pone un versículo; tocar la diapositiva actual la vuelve a poner al aire
  await api('projection/live', { id: 'e2e-pasaje', title: 'Pasaje', kind: 'bible', slides: [{ text: 'v1' }], index: 0 });
  await expect(notebook.locator('[data-remote-offair]')).toBeVisible();
  await notebook.locator('[data-moderator-current]').click();
  await expect(notebook.locator('[data-remote-offair]')).toHaveCount(0);
  await expect(notebook.locator('[data-remote-pill]')).toHaveText('1/3');
  await notebook.screenshot({ path: 'test-results/remote-notebook-predicacion.png' });

  // el escenario muestra el apunte en texto plano, sin etiquetas
  const stage = await browser.newPage();
  await stage.goto('/output/stage');
  await expect(stage.getByTestId('stage-current-text')).toContainText('Primer apunte con negrita, resaltado y rojo');
  await expect(stage.getByTestId('stage-current-text')).not.toContainText('<');

  // en una ventana angosta vuelve la vista de celular
  await notebook.setViewportSize({ width: 600, height: 800 });
  await expect(notebook.locator('[data-moderator-wide]')).toHaveCount(0);
  await expect(notebook.locator('[data-moderator-thumb]')).toHaveCount(3);
});

// va último: borra el deck que usan los tests de arriba
// Cajas de color como en el bosquejo HTML (versículo en rojo): fondo, borde izquierdo, padding y esquinas
test('el apunte muestra las cajas de color del deck en el celular y en la notebook', async ({ browser }) => {
  const items = (await (await fetch(`${base}/api/service`)).json()) as { kind: string; refId: string; title: string }[];
  const deck = items.find((i) => i.kind === 'html' && i.title.includes('Deck E2E'))!;
  await api('projection/deck', { id: deck.refId, index: 2 });

  for (const viewport of [{ width: 390, height: 844 }, { width: 1366, height: 768 }]) {
    const page = await browser.newPage({ viewport });
    await page.goto('/remote');
    const box = page.locator('[data-moderator-notes-text] div', { hasText: 'Juan 3:16' });
    await expect(box).toHaveCSS('background-color', 'rgb(58, 20, 20)');
    await expect(box).toHaveCSS('border-left-width', '4px');
    await expect(box).toHaveCSS('border-left-style', 'solid');
    await expect(box).toHaveCSS('border-left-color', 'rgb(224, 85, 85)');
    await expect(box).toHaveCSS('border-top-left-radius', '8px');
    expect(parseFloat(await box.evaluate((el) => getComputedStyle(el).paddingLeft))).toBeGreaterThan(0);
    // lo peligroso no pasa: ni position, ni width, ni atributos, ni url()
    await expect(box).toHaveCSS('position', 'static');
    await expect(box).not.toHaveAttribute('data-x');
    expect(await box.getAttribute('style')).not.toMatch(/position|width|url/);
    // la negrita no pisa el color de la caja y el subrayado se ve
    await expect(box.locator('strong')).toHaveCSS('color', 'rgb(255, 179, 179)');
    await expect(box.locator('u')).toHaveCSS('text-decoration-line', 'underline');
    await expect(box.locator('span', { hasText: 'subrayada' })).toHaveCSS('text-decoration-line', 'underline');
    // con cajas, el apunte sigue entrando sin scroll
    const notes = page.locator('[data-moderator-notes]');
    expect(await notes.evaluate((el) => el.scrollHeight <= el.clientHeight)).toBe(true);
    await page.screenshot({ path: `test-results/remote-caja-${viewport.width}.png` });
    await page.close();
  }
});

test('una presentación HTML guardada se borra desde Diapositivas, pero no mientras está al aire', async ({ page }) => {
  const service = async () => (await (await fetch(`${base}/api/service`)).json()) as { kind: string; refId: string; title: string }[];
  const deck = (await service()).find((i) => i.kind === 'html' && i.title.includes('Deck E2E'))!;
  await api('projection/deck', { id: deck.refId, index: 0 });

  await page.goto('/operator');
  await page.locator('[data-left-list="slides"]').click();
  await expect(page.locator('[data-presentation-group="html"]')).toHaveText('HTML');
  const row = page.locator('[data-presentation="html"]', { hasText: 'Deck E2E' });
  await expect(row).toHaveCount(1);
  // la lista HTML se contrae y se expande como las secciones de Ajustes, y se recuerda
  await page.locator('[data-presentation-toggle="html"]').click();
  await expect(row).toHaveCount(0);
  await page.reload();
  await expect(row).toHaveCount(0);
  await page.locator('[data-presentation-toggle="html"]').click();
  await expect(row).toHaveCount(1);
  const remove = row.locator('[data-delete-presentation]');

  // al aire: avisa y no la borra
  let alerted = '';
  page.once('dialog', (dialog) => {
    alerted = dialog.message();
    void dialog.accept();
  });
  await remove.click();
  await expect(remove).toHaveText('¿Borrar?'); // el primer clic solo pregunta
  await remove.click();
  await expect.poll(() => alerted).toContain('No se puede borrar');
  await expect(row).toHaveCount(1);

  // con otra cosa en pantalla sí: desaparece de la lista y del servicio
  await api('projection/live', { id: 'e2e-versiculo', title: 'Versículo', kind: 'bible', slides: [{ text: 'Porque de tal manera' }], index: 0 });
  await remove.click();
  await remove.click();
  await expect(row).toHaveCount(0);
  expect((await service()).some((i) => i.refId === deck.refId)).toBe(false);
});
