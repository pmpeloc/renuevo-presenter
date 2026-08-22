// Regla única de canciones: línea en blanco = nuevo slide. Sin secciones tipadas.
export function splitSlides(lyrics: string): string[] {
  return lyrics
    .replace(/\r\n/g, '\n')
    .split(/\n\s*\n/)
    .map((block) =>
      block
        .split('\n')
        .map((line) => line.trim())
        .filter((line) => line.length > 0)
        .join('\n'),
    )
    .filter((block) => block.length > 0);
}

// Al actualizar un ítem en vivo: mantener el slide actual si sobrevive,
// si no, caer al anterior que sobreviva; si nada sobrevive, al principio.
export function matchIndex(oldSlides: string[], currentIndex: number, newSlides: string[]): number {
  for (let i = currentIndex; i >= 0; i--) {
    const found = newSlides.indexOf(oldSlides[i]);
    if (found !== -1) return found;
  }
  return 0;
}
