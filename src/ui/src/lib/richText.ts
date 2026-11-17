// Formato por partes dentro de la letra de una canción. La letra sigue siendo texto
// plano (se sincroniza y se busca igual que siempre) con marcas cortas:
//   [b]negrita[/b]  [i]cursiva[/i]  [u]subrayado[/u]
//   [color=#FFD400]color[/color]  [size=150]tamaño en %[/size]
// Solo en minúscula y con valores válidos: "[B]" o "[Am]" (acordes) quedan como texto.
// Si se cambia esta gramática, cambiar también SongStore.StripMarkup en el host.

/** Paleta rápida de colores de texto (editor de canciones y Ajustes). */
export const TEXT_COLORS = ['#FFFFFF', '#FFD400', '#FF6A1A', '#FF4D4D', '#6FE06F', '#5CC8FF', '#C792EA'];

export type RichTag = 'b' | 'i' | 'u' | 'color' | 'size';

export interface RichSegment {
  text: string;
  b?: boolean;
  i?: boolean;
  u?: boolean;
  color?: string;
  size?: number;
}

const TAG = /\[(?:(b|i|u)|color=(#[0-9A-Fa-f]{6})|size=(\d{2,3})|\/(b|i|u|color|size))\]/g;

const validSize = (size: number) => size >= 25 && size <= 400;

/** Parte el texto en tramos con su formato. Nunca devuelve marcas crudas ni lanza. */
export function parseRich(text: string): RichSegment[] {
  const segments: RichSegment[] = [];
  const depth = { b: 0, i: 0, u: 0 };
  const colors: string[] = [];
  const sizes: number[] = [];
  let pending = '';
  const flush = () => {
    if (!pending) return;
    const segment: RichSegment = { text: pending };
    if (depth.b > 0) segment.b = true;
    if (depth.i > 0) segment.i = true;
    if (depth.u > 0) segment.u = true;
    if (colors.length) segment.color = colors[colors.length - 1];
    if (sizes.length) segment.size = sizes[sizes.length - 1];
    segments.push(segment);
    pending = '';
  };

  let last = 0;
  for (const match of text.matchAll(TAG)) {
    const [raw, simple, color, size, closing] = match;
    if (size && !validSize(Number(size))) continue; // fuera de rango: queda como texto
    pending += text.slice(last, match.index);
    last = match.index + raw.length;
    flush();
    if (simple) depth[simple as 'b' | 'i' | 'u']++;
    else if (color) colors.push(color);
    else if (size) sizes.push(Number(size));
    else if (closing === 'color') colors.pop();
    else if (closing === 'size') sizes.pop();
    else if (closing) depth[closing as 'b' | 'i' | 'u'] = Math.max(0, depth[closing as 'b' | 'i' | 'u'] - 1);
  }
  pending += text.slice(last);
  flush();
  // un cierre suelto parte el texto en dos tramos iguales: se vuelven a unir
  return segments.reduce<RichSegment[]>((merged, segment) => {
    const previous = merged[merged.length - 1];
    if (previous && sameFormat(previous, segment)) previous.text += segment.text;
    else merged.push(segment);
    return merged;
  }, []);
}

const sameFormat = (a: RichSegment, b: RichSegment) =>
  a.b === b.b && a.i === b.i && a.u === b.u && a.color === b.color && a.size === b.size;

/** El texto sin marcas (escenario, remoto, búsquedas). */
export function stripRich(text: string): string {
  return text.replace(TAG, (raw, _simple, _color, size) => (size && !validSize(Number(size)) ? raw : ''));
}

export interface Edit {
  value: string;
  start: number;
  end: number;
}

/**
 * Botón de formato del editor: marca lo seleccionado (o la línea del cursor si no hay
 * selección), línea por línea para que cada diapositiva quede con sus marcas completas.
 * Repetir b/i/u sobre algo ya marcado lo desmarca; repetir color/tamaño cambia el valor.
 */
export function applyTag(value: string, start: number, end: number, tag: RichTag, tagValue?: string): Edit {
  if (start === end) {
    start = value.lastIndexOf('\n', start - 1) + 1;
    const lineEnd = value.indexOf('\n', end);
    end = lineEnd === -1 ? value.length : lineEnd;
  }
  const open = tagValue ? `[${tag}=${tagValue}]` : `[${tag}]`;
  const close = `[/${tag}]`;
  const wrapped = new RegExp(`^\\[${tag}(?:=[^\\]]*)?\\]([\\s\\S]*)\\[/${tag}\\]$`);
  const lines = value.slice(start, end).split('\n');
  const marked = lines.filter((line) => line.trim()).every((line) => wrapped.test(line.trim()));
  const result = lines
    .map((line) => {
      const text = line.trim();
      if (!text) return line;
      const inner = marked ? wrapped.exec(text)![1] : text;
      // b/i/u ya puestos: se quitan. Color/tamaño ya puestos: se reemplaza el valor.
      const next = marked && !tagValue ? inner : `${open}${inner}${close}`;
      return line.replace(text, () => next);
    })
    .join('\n');
  return { value: value.slice(0, start) + result + value.slice(end), start, end: start + result.length };
}

/** Quita las marcas de la selección, o de toda la letra si no hay nada seleccionado. */
export function clearFormat(value: string, start: number, end: number): Edit {
  if (start === end) {
    start = 0;
    end = value.length;
  }
  const result = stripRich(value.slice(start, end));
  return { value: value.slice(0, start) + result + value.slice(end), start, end: start + result.length };
}
