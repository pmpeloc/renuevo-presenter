import { createSignal } from 'solid-js';

// Preferencias visuales por operador (locales a este equipo, no sincronizan).
function persisted(key: string, initial: number): [() => number, (value: number) => void] {
  let start = initial;
  try {
    const stored = localStorage.getItem(key);
    if (stored !== null && !Number.isNaN(Number(stored))) start = Number(stored);
  } catch {
    // sin almacenamiento disponible: se usa el valor por defecto
  }
  const [get, set] = createSignal(start);
  return [
    get,
    (value: number) => {
      set(value);
      try {
        localStorage.setItem(key, String(value));
      } catch {
        // ignorar
      }
    },
  ];
}

// Tamaño de miniaturas de la grilla central (2 = chicas/6 columnas, 6 = grandes/2 columnas)
export const [gridSize, setGridSize] = persisted('renuevo-grid-size', 5);
export const gridColumns = () => 8 - gridSize();

// Ancho en px de las miniaturas del panel de medios
export const [mediaThumbWidth, setMediaThumbWidth] = persisted('renuevo-media-thumb', 168);
