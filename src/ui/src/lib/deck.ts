// Presentaciones HTML: contrato en docs/superpowers/specs/2026-10-10-deck-html-moderador-design.md

const BLOCKS = new Set(['P', 'DIV', 'H1', 'H2', 'H3', 'H4', 'H5', 'H6', 'BLOCKQUOTE', 'UL', 'OL', 'SECTION']);

// Formato que conserva el apunte; todo lo demás se desarma (queda su texto) o se descarta.
const KEEP = new Set(['P', 'BR', 'DIV', 'SPAN', 'STRONG', 'B', 'EM', 'I', 'U', 'S', 'MARK', 'SMALL', 'SUB', 'SUP', 'H1', 'H2', 'H3', 'H4', 'H5', 'H6', 'UL', 'OL', 'LI', 'BLOCKQUOTE', 'HR']);
const DROP = new Set(['SCRIPT', 'STYLE', 'TEMPLATE', 'IFRAME', 'OBJECT', 'EMBED', 'SVG', 'MATH', 'IMG', 'VIDEO', 'AUDIO', 'CANVAS', 'NOSCRIPT', 'TEXTAREA', 'SELECT', 'BUTTON', 'INPUT', 'LINK', 'META', 'TITLE', 'HEAD']);
// solo colores literales: nada de url(), var() ni expresiones
const COLOR = /^(#[0-9a-f]{3,8}|[a-z]{3,20}|rgba?\(\s*[\d.%\s,/]+\)|hsla?\(\s*[\d.%\sdeg,/]+\))$/i;
// bloques que pueden ser cajas de color (fondo, borde izquierdo, padding, esquinas, márgenes)
const BOXES = new Set(['DIV', 'P', 'BLOCKQUOTE', 'LI', 'H1', 'H2', 'H3', 'H4', 'H5', 'H6', 'UL', 'OL']);

// largo literal no negativo en px/em dentro de un tope (0 sin unidad también vale)
const length = (value: string, maxPx: number, maxEm: number) => {
  const m = /^(\d*\.?\d+)(px|em)?$/.exec(value);
  if (!m) return false;
  const n = Number(m[1]);
  return m[2] === 'px' ? n <= maxPx : m[2] === 'em' ? n <= maxEm : n === 0;
};
const lengths = (value: string, maxPx: number, maxEm: number) => {
  const parts = value.split(/\s+/);
  return parts.length <= 4 && parts.every((part) => length(part, maxPx, maxEm));
};

/**
 * Estilo en línea seguro del apunte. Texto: color, background-color, font-weight (negrita),
 * font-style: italic y text-decoration: underline (este último solo en línea). Cajas (`block`):
 * además background (solo un color), border-left (`Npx solid color`, N ≤ 12), padding (≤ 40px / 2.5em),
 * border-radius (≤ 16px / 1em) y margin-top/bottom (≤ 32px / 2em). Todo lo demás se descarta.
 */
export function noteStyle(css: string, block: boolean): string {
  const out: string[] = [];
  for (const declaration of css.split(';')) {
    const colon = declaration.indexOf(':');
    if (colon < 0) continue;
    const prop = declaration.slice(0, colon).trim().toLowerCase();
    const value = declaration.slice(colon + 1).trim().replace(/\s+/g, ' ');
    const border = /^(\d*\.?\d+)px solid (.+)$/i.exec(value);
    if ((prop === 'color' || prop === 'background-color') && COLOR.test(value)) out.push(`${prop}: ${value}`);
    else if (prop === 'background' && block && COLOR.test(value)) out.push(`background-color: ${value}`);
    else if (prop === 'font-weight' && /^(bold|[6-9]00)$/i.test(value)) out.push('font-weight: 800');
    else if (prop === 'font-style' && value.toLowerCase() === 'italic') out.push('font-style: italic');
    else if (prop === 'text-decoration' && !block && value.toLowerCase() === 'underline') out.push('text-decoration: underline');
    else if (!block) continue;
    else if (prop === 'border-left' && border && Number(border[1]) <= 12 && COLOR.test(border[2])) out.push(`border-left: ${value}`);
    else if (prop === 'padding' && lengths(value, 40, 2.5)) out.push(`padding: ${value}`);
    else if (prop === 'border-radius' && lengths(value, 16, 1)) out.push(`border-radius: ${value}`);
    else if ((prop === 'margin-top' || prop === 'margin-bottom') && length(value, 32, 2)) out.push(`${prop}: ${value}`);
  }
  return out.join('; ');
}

/** HTML del apunte con solo formato seguro: negrita, cursiva, resaltado, colores, títulos y listas. */
export function sanitizeNotes(html: string): string {
  const source = new DOMParser().parseFromString(`<body>${html}</body>`, 'text/html').body;
  const out = document.implementation.createHTMLDocument('');
  const copy = (from: Node, to: Node) => {
    for (const child of Array.from(from.childNodes)) {
      if (child.nodeType === Node.TEXT_NODE) {
        to.appendChild(out.createTextNode(child.textContent ?? ''));
        continue;
      }
      if (!(child instanceof Element) || DROP.has(child.tagName)) continue;
      // <font color> de editores viejos = <span style="color">
      const tag = child.tagName === 'FONT' ? 'SPAN' : child.tagName;
      if (!KEEP.has(tag)) {
        copy(child, to);
        continue;
      }
      const el = out.createElement(tag);
      const css = child.tagName === 'FONT' ? `color: ${child.getAttribute('color') ?? ''}` : (child.getAttribute('style') ?? '');
      const style = noteStyle(css, BOXES.has(tag));
      if (style) el.setAttribute('style', style);
      copy(child, el);
      to.appendChild(el);
    }
  };
  copy(source, out.body);
  return out.body.innerHTML.trim();
}

// Los decks subidos antes de conservar el formato guardaron texto plano.
const isHtml = (notes: string) => /<\/?[a-z][a-z0-9]*[\s>/]/i.test(notes);

/** HTML listo para mostrar: el apunte saneado, o el texto plano viejo con sus saltos de línea. */
export function notesToHtml(notes: string): string {
  if (isHtml(notes)) return sanitizeNotes(notes);
  const div = document.createElement('div');
  div.textContent = notes;
  return div.innerHTML.replace(/\n/g, '<br>');
}

/** Texto plano del apunte, para el escenario (que no muestra formato). */
export function notesPlain(notes: string): string {
  if (!isHtml(notes)) return notes;
  return notesText(new DOMParser().parseFromString(`<body>${notes}</body>`, 'text/html').body);
}

// Texto plano del apunte: bloques en líneas propias, <li> con viñeta.
export function notesText(node: Node | null): string {
  if (!node) return '';
  let out = '';
  const walk = (n: Node) => {
    if (n.nodeType === Node.TEXT_NODE) {
      out += (n.textContent ?? '').replace(/\s+/g, ' ');
      return;
    }
    if (!(n instanceof Element)) return;
    const tag = n.tagName;
    if (tag === 'BR') {
      out += '\n';
      return;
    }
    if (tag === 'LI') out += '\n• ';
    else if (BLOCKS.has(tag)) out += '\n';
    n.childNodes.forEach(walk);
    if (BLOCKS.has(tag)) out += '\n';
  };
  node.childNodes.forEach(walk);
  return out
    .split('\n')
    .map((line) => line.trim())
    .join('\n')
    .replace(/\n{3,}/g, '\n\n')
    .trim();
}

export interface ParsedDeck {
  title: string;
  notes: string[];
}

export function parseDeck(html: string): ParsedDeck | null {
  const doc = new DOMParser().parseFromString(html, 'text/html');
  const slides = Array.from(doc.querySelectorAll('.slide'));
  if (slides.length === 0) return null;
  return {
    title: doc.title.trim(),
    notes: slides.map((slide) => sanitizeNotes(slide.querySelector('aside.notes')?.innerHTML ?? '')),
  };
}

// Sube la carpeta elegida con <input webkitdirectory>; el entry es el primer .html con diapositivas.
// Nunca falla en silencio: toda falla vuelve como mensaje para el operador. `invalid`: volver a probar no sirve.
// `delivery`: viene del sitio de la iglesia, con su propio título; el host decide cuándo entra al servicio.
export async function uploadDeck(
  files: File[],
  delivery?: { id: string; version: number; title: string },
): Promise<{ id: string; title: string } | { error: string; invalid?: true }> {
  for (const file of files.filter((f) => f.name.toLowerCase().endsWith('.html'))) {
    let html: string;
    try {
      html = await file.text();
    } catch {
      return { error: 'No se pudieron leer los archivos. Si la carpeta está dentro de un .zip, descomprimilo primero y elegí la carpeta descomprimida.' };
    }
    const parsed = parseDeck(html);
    if (!parsed) continue;
    const form = new FormData();
    for (const f of files) form.append('files', f, f.webkitRelativePath || f.name);
    const entry = file.webkitRelativePath || file.name;
    const title = delivery?.title || parsed.title || entry.split('/')[0]!;
    form.append('entry', entry);
    form.append('title', title);
    form.append('notes', JSON.stringify(parsed.notes));
    if (delivery) {
      form.append('delivery', delivery.id);
      form.append('deliveryVersion', String(delivery.version));
    }
    try {
      const response = await fetch('/api/decks/upload', { method: 'POST', body: form });
      if (response.ok) return { id: ((await response.json()) as { id: string }).id, title };
      return { error: (await response.text()) || `Error del servidor (${response.status})` };
    } catch (error) {
      return { error: `No se pudo subir la presentación: ${error instanceof Error ? error.message : String(error)}` };
    }
  }
  return { error: 'La carpeta no tiene un .html con diapositivas (class="slide")', invalid: true };
}
