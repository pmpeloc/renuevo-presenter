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
