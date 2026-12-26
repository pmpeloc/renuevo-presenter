export type MediaOrder = 'newest' | 'oldest' | 'used' | 'name';

/** Órdenes del panel de medios. Se guarda la posición en esta lista: no reordenar, agregar al final. */
export const mediaOrders: ReadonlyArray<readonly [MediaOrder, string]> = [
  ['newest', 'Más nuevos primero'],
  ['oldest', 'Más viejos primero'],
  ['used', 'Más usados primero'],
  ['name', 'Por nombre (A-Z)'],
];

interface Sortable {
  originalName: string;
  createdAt: string;
  uses: number;
}

export function sortMedia<T extends Sortable>(items: readonly T[], order: MediaOrder): T[] {
  const newest = (a: T, b: T) => (a.createdAt < b.createdAt ? 1 : a.createdAt > b.createdAt ? -1 : 0);
  const by: Record<MediaOrder, (a: T, b: T) => number> = {
    newest,
    oldest: (a, b) => newest(b, a),
    used: (a, b) => b.uses - a.uses || newest(a, b),
    name: (a, b) => a.originalName.localeCompare(b.originalName, 'es', { numeric: true, sensitivity: 'base' }),
  };
  return [...items].sort(by[order]);
}

const same = (a: string, b: string) => a.toLocaleLowerCase('es') === b.toLocaleLowerCase('es');

/** El host las manda juntas, separadas por coma. */
export const splitTags = (tags: string) => (tags ? tags.split(',') : []);

export const hasTag = (tags: string[], tag: string) => tags.some((t) => same(t, tag));

export function allTags(items: ReadonlyArray<{ tags: string }>): string[] {
  const found: string[] = [];
  for (const tag of items.flatMap((m) => splitTags(m.tags))) if (!hasTag(found, tag)) found.push(tag);
  return found.sort((a, b) => a.localeCompare(b, 'es'));
}

export function toggleTag(tags: string[], tag: string, known: string[]): string[] {
  const wanted = tag.replaceAll(',', ' ').trim();
  if (!wanted) return tags;
  if (hasTag(tags, wanted)) return tags.filter((t) => !same(t, wanted));
  return [...tags, known.find((t) => same(t, wanted)) ?? wanted];
}
