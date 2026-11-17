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
