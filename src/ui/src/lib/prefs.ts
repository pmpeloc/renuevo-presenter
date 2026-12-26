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
// Lista de la columna izquierda: 0 = canciones, 1 = diapositivas (pptx y html)
export const [leftList, setLeftList] = persisted('renuevo-left-list', 0);

// Ventana flotante del SERVICIO: abierta (1) o cerrada (0), posición (-1 = todavía sin mover) y tamaño
export const [serviceOpen, setServiceOpen] = persisted('renuevo-service-open', 0);
export const [serviceX, setServiceX] = persisted('renuevo-service-x', -1);
export const [serviceY, setServiceY] = persisted('renuevo-service-y', -1);
export const [serviceWidth, setServiceWidth] = persisted('renuevo-service-width', 340);
export const [serviceHeight, setServiceHeight] = persisted('renuevo-service-height', 320);

// Vista previa de la salida con el video de fondo en movimiento (1) o con su miniatura fija (0)
export const [animatedPreview, setAnimatedPreview] = persisted('renuevo-animated-preview', 1);

// Vista previa del ESCENARIO minimizada (1): queda solo la salida pública
export const [stageCollapsed, setStageCollapsed] = persisted('renuevo-stage-collapsed', 0);

// Remoto: alto en px de la lista de canciones / fondos (0 = oculta)
export const [remoteListHeight, setRemoteListHeight] = persisted('renuevo-remote-list', 220);

// Tamaño de miniaturas del remoto (1 = chicas/3 columnas, 3 = grandes/1 columna)
export const [remoteGridSize, setRemoteGridSize] = persisted('renuevo-remote-size', 2);
export const remoteGridColumns = () => 4 - remoteGridSize();

// Secciones de Ajustes contraíbles (1 = abierta)
export const [settingsCodeOpen, setSettingsCodeOpen] = persisted('renuevo-settings-code-open', 0);
export const [settingsSyncOpen, setSettingsSyncOpen] = persisted('renuevo-settings-sync-open', 0);
export const [settingsScreensOpen, setSettingsScreensOpen] = persisted('renuevo-settings-screens-open', 1);

// Panel de medios: columna de carpetas (izquierda) y de la hora (derecha). Se estiran
// arrastrando su borde y se contraen con su flecha (1 = abierta).
export const [foldersWidth, setFoldersWidth] = persisted('renuevo-folders-width', 250);
export const [foldersOpen, setFoldersOpen] = persisted('renuevo-folders-open', 1);
export const [clockWidth, setClockWidth] = persisted('renuevo-clock-width', 220);
export const [clockOpen, setClockOpen] = persisted('renuevo-clock-open', 1);

// Orden del panel de medios, por separado: posición en `mediaOrders` (0 = más nuevos)
export const [videoOrder, setVideoOrder] = persisted('renuevo-video-order', 0);
export const [imageOrder, setImageOrder] = persisted('renuevo-image-order', 0);

// Editor de canciones: ancho en px del cuadro de la letra (se cambia con "Ancho de la letra")
// Pedido del dueño (2026-12-26): 1 cm (38 px) más angosto que antes, también para quien ya lo había ajustado.
const lyricsWidthBefore = persisted('renuevo-editor-lyrics-width', 460)[0]();
export const [editorLyricsWidth, setEditorLyricsWidth] = persisted('renuevo-editor-lyrics-width-2', Math.max(260, lyricsWidthBefore - 38));
// Editor de canciones: alto en px de la tira de fondos (3 cm al empezar)
export const [editorBackgroundsHeight, setEditorBackgroundsHeight] = persisted('renuevo-editor-backgrounds-height', 113);

// Lista de diapositivas: grupos POWERPOINT y HTML contraíbles (1 = abierto)
export const [pptxGroupOpen, setPptxGroupOpen] = persisted('renuevo-pptx-group-open', 1);
export const [htmlGroupOpen, setHtmlGroupOpen] = persisted('renuevo-html-group-open', 1);

// Ajustes: sección Transmisión (OBS), contraída al empezar (1 = abierta)
export const [settingsObsOpen, setSettingsObsOpen] = persisted('renuevo-settings-obs-open', 0);
