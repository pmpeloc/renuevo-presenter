import { createSignal } from 'solid-js';

// Atajos de teclado del operador, modificables y locales a cada compu
// (cada teclado es distinto). Las flechas y la barra espaciadora siempre
// pasan de diapositiva y no se pueden reasignar.
export const SHORTCUT_ACTIONS = [
  ['tabSongs', 'Ir a Canciones (letras)'],
  ['tabPptx', 'Ir a Presentaciones (diapositivas)'],
  ['tabBible', 'Ir a Biblias'],
  ['clear', 'Quitar / mostrar la letra'],
  ['background', 'Quitar / volver a poner el video o imagen de fondo'],
  ['black', 'Poner / quitar la pantalla negra'],
  ['outputs', 'Cortar / restablecer la salida (EN VIVO)'],
  ['next', 'Siguiente (además de las flechas)'],
  ['prev', 'Anterior (además de las flechas)'],
] as const;

export type ShortcutAction = (typeof SHORTCUT_ACTIONS)[number][0];
export type ShortcutMap = Partial<Record<ShortcutAction, string>>;

export const DEFAULT_SHORTCUTS: ShortcutMap = { tabSongs: '1', tabPptx: '2', tabBible: '3' };

const RESERVED = new Set(['ArrowRight', 'ArrowLeft', 'ArrowUp', 'ArrowDown', ' ', 'Tab', 'Enter', 'Escape', 'Control', 'Shift', 'Alt', 'Meta', 'AltGraph', 'Dead', 'Unidentified']);

/** Nombre de la tecla o combinación ("F2", "L", "Ctrl+B"); null si no se puede usar como atajo. */
export function comboOf(event: { key: string; ctrlKey: boolean; altKey: boolean; shiftKey: boolean }): string | null {
  if (RESERVED.has(event.key)) return null;
  const single = event.key.length === 1;
  // en letras y números Shift no cuenta: "l" y "L" son la misma tecla
  return `${event.ctrlKey ? 'Ctrl+' : ''}${event.altKey ? 'Alt+' : ''}${event.shiftKey && !single ? 'Shift+' : ''}${single ? event.key.toUpperCase() : event.key}`;
}

export function actionFor(map: ShortcutMap, combo: string | null): ShortcutAction | null {
  if (!combo) return null;
  return SHORTCUT_ACTIONS.find(([action]) => map[action] === combo)?.[0] ?? null;
}

/** Asigna (o quita, con null) el atajo de una acción; una tecla nunca queda en dos acciones. */
export function assignShortcut(map: ShortcutMap, action: ShortcutAction, combo: string | null): ShortcutMap {
  const next: ShortcutMap = {};
  for (const [other] of SHORTCUT_ACTIONS) {
    if (other !== action && map[other] && map[other] !== combo) next[other] = map[other];
  }
  if (combo) next[action] = combo;
  return next;
}

export function parseShortcuts(stored: string | null): ShortcutMap {
  try {
    const raw = JSON.parse(stored ?? 'null') as Record<string, unknown> | null;
    if (!raw || typeof raw !== 'object' || Array.isArray(raw)) return DEFAULT_SHORTCUTS;
    const map: ShortcutMap = {};
    for (const [action] of SHORTCUT_ACTIONS) {
      const combo = raw[action];
      if (typeof combo === 'string' && combo) map[action] = combo;
    }
    return map;
  } catch {
    return DEFAULT_SHORTCUTS;
  }
}

const KEY = 'renuevo-shortcuts';
function load(): ShortcutMap {
  try {
    return parseShortcuts(localStorage.getItem(KEY));
  } catch {
    return DEFAULT_SHORTCUTS; // sin almacenamiento disponible
  }
}

const [map, setMap] = createSignal(load());
export const shortcuts = map;
export function saveShortcuts(next: ShortcutMap) {
  setMap(next);
  try {
    localStorage.setItem(KEY, JSON.stringify(next));
  } catch {
    // ignorar
  }
}
