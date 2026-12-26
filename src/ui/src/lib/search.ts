// minúsculas, sin tildes, y los signos (_ - . · /) como separadores: "Fuego_azul.mp4" → "fuego azul mp4"
const plain = (text: string) =>
  text.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().replace(/[^\p{L}\p{N}]+/gu, ' ').trim();

/** Los que tienen todas las palabras buscadas. Primero el nombre exacto, después los que empiezan así. */
export function searchByName<T>(items: readonly T[], query: string, nameOf: (item: T) => string): T[] {
  if (!query.trim()) return [...items];
  const wanted = plain(query);
  if (!wanted) return [];
  const words = wanted.split(' ');
  const rank = (item: T) => {
    const name = nameOf(item);
    if (plain(name) === wanted || plain(name.replace(/\.[a-z0-9]{2,4}$/i, '')) === wanted) return 0;
    return plain(name).startsWith(wanted) ? 1 : 2;
  };
  return items
    .filter((item) => {
      const name = plain(nameOf(item));
      return words.every((word) => name.includes(word));
    })
    .sort((a, b) => rank(a) - rank(b));
}
