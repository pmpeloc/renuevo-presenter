/** Segundos antes del final en los que el loop vuelve a 0 (sin fundido, para que parezca infinito). */
export const LOOP_CUT_SECONDS = 1;
/** Videos de 2 s o menos se dejan con el loop nativo del navegador. */
const LOOP_MIN_DURATION = 2;

/** True cuando el video en loop llegó al punto de corte y tiene que volver a 0. */
export function loopRestartDue(currentTime: number, duration: number, loop: boolean): boolean {
  if (!loop || !Number.isFinite(currentTime) || !Number.isFinite(duration)) return false;
  return duration > LOOP_MIN_DURATION && duration - currentTime <= LOOP_CUT_SECONDS;
}

/**
 * Distancia entre dos posiciones del mismo video. En loop el video da la vuelta en
 * `duration - LOOP_CUT_SECONDS`, así que 0,2 s y 9,3 s (duración 10) están a 0,1 s, no a 9,1 s:
 * sin esto, cerca del empalme el seguimiento de OBS saltaría de ida y vuelta.
 */
export function videoDrift(a: number, b: number, duration: number, loop: boolean): number {
  const direct = Math.abs(a - b);
  if (!loop || !Number.isFinite(duration) || duration <= LOOP_MIN_DURATION) return direct;
  const cycle = duration - LOOP_CUT_SECONDS;
  return Math.min(direct, Math.abs(cycle - direct));
}

/** Velocidades de reproducción que ofrece el operador, en el orden en que cicla el botón. */
export const VIDEO_RATES = [1, 0.75, 0.5] as const;

export function nextVideoRate(current: number | null | undefined): number {
  const index = VIDEO_RATES.findIndex((rate) => rate === (current ?? 1));
  return VIDEO_RATES[(index + 1) % VIDEO_RATES.length]!;
}

/** «1×», «0,75×», «0,5×» (coma decimal). */
export function formatVideoRate(rate: number | null | undefined): string {
  return `${String(rate ?? 1).replace('.', ',')}×`;
}
