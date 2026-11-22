// Búsqueda binaria del mayor tamaño de fuente (px enteros) con el que el texto
// entra en su contenedor. `fits` la provee el llamador midiendo el DOM real.
export function fitFontSize(maxPx: number, fits: (px: number) => boolean, minPx = 12): number {
  if (fits(maxPx)) return maxPx;
  let lo = minPx;
  let hi = maxPx;
  while (lo < hi) {
    const mid = Math.ceil((lo + hi) / 2);
    if (fits(mid)) {
      lo = mid;
    } else {
      hi = mid - 1;
    }
  }
  return lo;
}

// Fondos: uno horizontal llena la pantalla recortando lo que sobra; uno vertical (video
// tipo TikTok) recortado así pierde casi todo el contenido, entonces se muestra entero.
export function mediaFit(width: number, height: number): 'contain' | 'cover' {
  return height > width ? 'contain' : 'cover';
}

// Modo predicación: cuántas miniaturas 16:9 de las próximas diapositivas entran en filas
// enteras en el espacio libre (nunca más de las que quedan).
export function upcomingCount(box: { width: number; height: number; columns: number; gap: number; left: number }): number {
  if (box.width <= 0 || box.height <= 0) return 0;
  const rowHeight = ((box.width - box.gap * (box.columns - 1)) / box.columns) * (9 / 16);
  const rows = Math.floor((box.height + box.gap) / (rowHeight + box.gap));
  return Math.max(0, Math.min(box.left, rows * box.columns));
}
