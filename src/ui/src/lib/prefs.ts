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

// Alto en px del panel de medios (se estira arrastrando su borde superior)
export const [mediaPanelHeight, setMediaPanelHeight] = persisted('renuevo-media-height', 260);

// Selector de libro de la Biblia: 0 = cascada (listas desplegables), 1 = tabla de libros y
// capítulos, 2 = menú de navegación (libros siempre a la vista a la izquierda)
export const [bibleTable, setBibleTable] = persisted('renuevo-bible-table', 0);

// Tamaño de los cuadros de versículos: uno por cada forma de elegir el libro (cascada, tabla,
// menú), independientes entre sí y del de las canciones. Arrancan en el tamaño que ya había.
const bibleSizes = [0, 1, 2].map((mode) => persisted(`renuevo-bible-size-${mode}`, gridSize()));
const bibleSize = () => bibleSizes[bibleTable()] ?? bibleSizes[0];
export const bibleGridSize = () => bibleSize()[0]();
export const setBibleGridSize = (value: number) => bibleSize()[1](value);
export const bibleGridColumns = () => 8 - bibleGridSize();

// Columnas del operador: se estiran o achican arrastrando sus bordes
export const [leftWidth, setLeftWidth] = persisted('renuevo-left-width', 350);
export const [rightWidth, setRightWidth] = persisted('renuevo-right-width', 360);
// Alto de SERVICIO dentro de la columna izquierda, en % (el resto es CANCIONES)
export const [servicePercent, setServicePercent] = persisted('renuevo-service-percent', 50);

// Remoto: alto en px de la lista de canciones / fondos (0 = oculta)
export const [remoteListHeight, setRemoteListHeight] = persisted('renuevo-remote-list', 220);

// Tamaño de miniaturas del remoto (1 = chicas/3 columnas, 3 = grandes/1 columna)
export const [remoteGridSize, setRemoteGridSize] = persisted('renuevo-remote-size', 2);
export const remoteGridColumns = () => 4 - remoteGridSize();
