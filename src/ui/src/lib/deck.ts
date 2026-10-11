// Presentaciones HTML: contrato en docs/superpowers/specs/2026-10-10-deck-html-moderador-design.md

const BLOCKS = new Set(['P', 'DIV', 'H1', 'H2', 'H3', 'H4', 'H5', 'H6', 'BLOCKQUOTE', 'UL', 'OL', 'SECTION']);

// Texto plano del apunte: bloques en líneas propias, <li> con viñeta.
// ponytail: se pierde negrita/itálica; agregar HTML saneado si hace falta.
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
    notes: slides.map((slide) => notesText(slide.querySelector('aside.notes'))),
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
