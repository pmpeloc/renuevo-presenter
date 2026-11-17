import { createSignal } from 'solid-js';

// El operador está diseñado para tener al menos este espacio (px de página).
// Menos que eso (netbook 1366x768, o Windows con escala alta) y las columnas se pisan.
const MIN_WIDTH = 1536;
const MIN_HEIGHT = 800;

/** Factor de zoom para que la pantalla del operador entre completa en la ventana. Nunca agranda. */
export function fitZoom(width: number, height: number): number {
  return Math.max(0.4, Math.min(1, width / MIN_WIDTH, height / MIN_HEIGHT));
}

const [zoom, setZoom] = createSignal(1);
/** Zoom vigente: lo necesita quien convierte coordenadas del mouse (px de ventana) a px de la interfaz. */
export const uiZoom = zoom;

/** Ajusta el zoom a la ventana y lo mantiene al cambiarla de tamaño. Devuelve cómo deshacerlo. */
export function autoFitZoom(): () => void {
  const apply = () => {
    setZoom(fitZoom(window.innerWidth, window.innerHeight));
    document.documentElement.style.setProperty('zoom', String(zoom()));
  };
  apply();
  window.addEventListener('resize', apply);
  return () => {
    window.removeEventListener('resize', apply);
    document.documentElement.style.removeProperty('zoom');
    setZoom(1);
  };
}
