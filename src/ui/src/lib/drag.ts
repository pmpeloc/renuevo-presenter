import { uiZoom } from './zoom';

/** Mover algo arrastrándolo (la barra de título de una ventana flotante). Posiciones en px de interfaz. */
export function dragMove(options: { get: () => { x: number; y: number }; set: (x: number, y: number) => void }) {
  let start: { x: number; y: number; left: number; top: number } | null = null;
  return {
    onPointerDown: (event: PointerEvent & { currentTarget: HTMLElement }) => {
      if ((event.target as HTMLElement).closest('button')) return; // los botones de la barra siguen siendo botones
      event.currentTarget.setPointerCapture(event.pointerId);
      const at = options.get();
      start = { x: event.clientX, y: event.clientY, left: at.x, top: at.y };
    },
    onPointerMove: (event: PointerEvent) => {
      if (start) options.set(start.left + (event.clientX - start.x) / uiZoom(), start.top + (event.clientY - start.y) / uiZoom());
    },
    onPointerUp: () => {
      start = null;
    },
    onPointerCancel: () => {
      start = null;
    },
  };
}

/**
 * Manija para estirar o achicar algo arrastrando (mouse o dedo). Devuelve los handlers de
 * puntero para esparcir en el elemento, que además necesita `touch-action: none`.
 * `get`/`set` trabajan en px de interfaz: el movimiento del mouse se divide por el zoom.
 */
export function dragHandle(options: {
  axis: 'x' | 'y';
  /** -1 cuando arrastrar hacia la derecha/abajo achica (manija en el borde izquierdo/superior). */
  sign?: 1 | -1;
  get: () => number;
  set: (value: number) => void;
  /** Toque sin arrastrar. */
  onTap?: () => void;
}) {
  let start: { at: number; value: number; moved: boolean } | null = null;
  const at = (event: PointerEvent) => (options.axis === 'x' ? event.clientX : event.clientY);
  return {
    onPointerDown: (event: PointerEvent & { currentTarget: HTMLElement }) => {
      event.currentTarget.setPointerCapture(event.pointerId);
      start = { at: at(event), value: options.get(), moved: false };
    },
    onPointerMove: (event: PointerEvent) => {
      if (!start) return;
      const delta = at(event) - start.at;
      if (Math.abs(delta) > 3) start.moved = true; // menos que eso es un toque, no un arrastre
      if (start.moved) options.set(start.value + ((options.sign ?? 1) * delta) / uiZoom());
    },
    onPointerUp: () => {
      if (start && !start.moved) options.onTap?.();
      start = null;
    },
    onPointerCancel: () => {
      start = null;
    },
  };
}
