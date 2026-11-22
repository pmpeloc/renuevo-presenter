// Presentaciones HTML: contrato en docs/superpowers/specs/2026-10-10-deck-html-moderador-design.md

const BLOCKS = new Set(['P', 'DIV', 'H1', 'H2', 'H3', 'H4', 'H5', 'H6', 'BLOCKQUOTE', 'UL', 'OL', 'SECTION']);

// Formato que conserva el apunte; todo lo demás se desarma (queda su texto) o se descarta.
const KEEP = new Set(['P', 'BR', 'DIV', 'SPAN', 'STRONG', 'B', 'EM', 'I', 'U', 'S', 'MARK', 'SMALL', 'SUB', 'SUP', 'H1', 'H2', 'H3', 'H4', 'H5', 'H6', 'UL', 'OL', 'LI', 'BLOCKQUOTE', 'HR']);
const DROP = new Set(['SCRIPT', 'STYLE', 'TEMPLATE', 'IFRAME', 'OBJECT', 'EMBED', 'SVG', 'MATH', 'IMG', 'VIDEO', 'AUDIO', 'CANVAS', 'NOSCRIPT', 'TEXTAREA', 'SELECT', 'BUTTON', 'INPUT', 'LINK', 'META', 'TITLE', 'HEAD']);
// solo colores literales: nada de url(), var() ni expresiones
const COLOR = /^(#[0-9a-f]{3,8}|[a-z]{3,20}|rgba?\(\s*[\d.%\s,/]+\)|hsla?\(\s*[\d.%\sdeg,/]+\))$/i;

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
      const style = (child as HTMLElement).style;
      const color = child.tagName === 'FONT' ? (child.getAttribute('color') ?? '') : style?.color ?? '';
      const background = style?.backgroundColor ?? '';
      const weight = style?.fontWeight ?? '';
      if (COLOR.test(color.trim())) el.style.color = color.trim();
      if (COLOR.test(background.trim())) el.style.backgroundColor = background.trim();
      if (/^(bold|[6-9]00)$/.test(weight)) el.style.fontWeight = '800';
      if (style?.fontStyle === 'italic') el.style.fontStyle = 'italic';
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
// Nunca falla en silencio: toda falla vuelve como mensaje para el operador.
export async function uploadDeck(files: File[]): Promise<{ id: string; title: string } | { error: string }> {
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
    const title = parsed.title || entry.split('/')[0]!;
    form.append('entry', entry);
    form.append('title', title);
    form.append('notes', JSON.stringify(parsed.notes));
    try {
      const response = await fetch('/api/decks/upload', { method: 'POST', body: form });
      if (response.ok) return { id: ((await response.json()) as { id: string }).id, title };
      return { error: (await response.text()) || `Error del servidor (${response.status})` };
    } catch (error) {
      return { error: `No se pudo subir la presentación: ${error instanceof Error ? error.message : String(error)}` };
    }
  }
  return { error: 'La carpeta no tiene un .html con diapositivas (class="slide")' };
}
