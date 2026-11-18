// Opciones de los botones "Bordeado", "Transición letras" y "Transición medios" del operador.
// Los valores viajan en DisplaySettings; el host solo acepta estos (DisplaySettings.Sanitized).

/** Paleta rápida del bordeado (la caja detrás de la letra). */
export const BOX_COLORS = ['#000000', '#FFFFFF', '#0B2A5B', '#7A1420', '#0F5132', '#4B1D7A', '#B35300'];

/** Cómo entra la letra de canciones y versículos. */
export const TEXT_TRANSITIONS = [
  [null, 'Ninguna'],
  ['fade', 'Fundido'],
  ['slide', 'Deslizar'],
  ['zoom', 'Zoom'],
  ['blur', 'Desenfoque'],
] as const;

/** Cómo cambian los fondos (video, imagen) y las diapositivas de PowerPoint. */
export const MEDIA_TRANSITIONS = [
  [null, 'Ninguna'],
  ['fade', 'Fundido'],
  ['slide', 'Deslizar'],
  ['zoom', 'Zoom'],
] as const;

export const TEXT_TRANSITION_MS = 450;
export const MEDIA_TRANSITION_MS = 700;
