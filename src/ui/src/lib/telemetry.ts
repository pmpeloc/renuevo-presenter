import { post } from './api';

// Lo que solo se puede medir desde adentro de la página; el host lo junta con el uso de la compu
// (ver src/host/Telemetry). Casi no cuesta: un reloj cada medio segundo y un aviso solo si algo se trabó.
const BEAT = 500;
const STALL = 400;

/** Cuánto estuvo trabada la página según lo que tardó un latido. 0 = nada que contar. */
export function stallOf(elapsed: number, hidden: boolean): number {
  const late = elapsed - BEAT;
  return hidden || late < STALL || late > 60_000 ? 0 : Math.round(late);
}

export function watchStalls(kind: 'operador' | 'salida'): void {
  let last = performance.now();
  let hidden = document.hidden;
  document.addEventListener('visibilitychange', () => (hidden = true)); // el latido del cambio no vale
  setInterval(() => {
    const now = performance.now();
    const ms = stallOf(now - last, hidden || document.hidden);
    last = now;
    hidden = document.hidden;
    if (ms) void post('telemetry', { kind, ms }).catch(() => {});
  }, BEAT);
}

interface Frames {
  dropped: number;
  total: number;
}

export function frameDelta(before: Frames, now: Frames): { dropped: number; frames: number } {
  const from = now.total < before.total ? { dropped: 0, total: 0 } : before; // otro video: contador nuevo
  return { dropped: Math.max(0, now.dropped - from.dropped), frames: now.total - from.total };
}

/** Cada 30 s, cuántos cuadros del video de fondo se mostraron y cuántos se perdieron (los tirones). */
export function watchFrames(video: () => HTMLVideoElement | undefined): () => void {
  let before: Frames = { dropped: 0, total: 0 };
  const timer = setInterval(() => {
    const element = video();
    if (!element?.isConnected || document.hidden) return;
    const quality = element.getVideoPlaybackQuality();
    const now = { dropped: quality.droppedVideoFrames, total: quality.totalVideoFrames };
    const delta = frameDelta(before, now);
    before = now;
    if (delta.frames > 0) void post('telemetry', { kind: 'cuadros', ...delta }).catch(() => {});
  }, 30_000);
  return () => clearInterval(timer);
}

/** Cuánto tardó en verse un fondo de video desde que se pidió. */
export function backgroundTimer(): { start: () => void; shown: () => void } {
  let started = 0;
  return {
    start: () => (started = performance.now()),
    shown: () => {
      const ms = Math.round(performance.now() - started);
      if (started && ms >= STALL) void post('telemetry', { kind: 'fondo', ms }).catch(() => {});
      started = 0;
    },
  };
}
