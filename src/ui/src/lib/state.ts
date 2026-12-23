import { createSignal } from 'solid-js';

export interface DisplaySettings {
  position: 'top' | 'middle' | 'bottom';
  blackBox: boolean;
  fontFamily: string;
  sizeVh: number;
  uppercase?: boolean;
  verseSizeVh?: number | null;
  referenceSizeVh?: number | null;
  // estilo general de las canciones (null/ausente = blanco, negrita, sin cursiva ni subrayado)
  color?: string | null;
  bold?: boolean | null;
  italic?: boolean | null;
  underline?: boolean | null;
  // ídem para los versículos
  verseColor?: string | null;
  verseBold?: boolean | null;
  verseItalic?: boolean | null;
  verseUnderline?: boolean | null;
  // bordeado: blackBox lo prende y boxColor es su color (null/ausente = negro)
  boxColor?: string | null;
  // transiciones opcionales (null/ausente = ninguna): ver lib/look.ts
  textTransition?: string | null;
  mediaTransition?: string | null;
  // video de fondo: en loop salvo que se apague, con sonido salvo que se silencie
  videoLoop?: boolean | null;
  videoMuted?: boolean | null;
  // pausa y velocidad (null/ausente = reproduciendo a 1×; el host solo admite 0.5, 0.75 y 1)
  videoPaused?: boolean | null;
  videoRate?: number | null;
}

export interface SlideData {
  text: string;
  reference: string | null;
  image: string | null;
}

export interface ProjectionState {
  itemId: string | null;
  itemTitle: string | null;
  itemKind: string | null;
  itemUrl?: string | null;
  slides: SlideData[];
  slideIndex: number;
  slideCount: number;
  currentText: string | null;
  nextText: string | null;
  reference: string | null;
  backgroundUrl: string | null;
  backgroundKind: string | null;
  black: boolean;
  clear: boolean;
  outputsOn: boolean;
  display: DisplaySettings;
}

/** Una presentación (PowerPoint o HTML) ocupa toda la pantalla y tapa el fondo. Con "Limpiar"
 *  se oculta y vuelve a verse el fondo que estaba (que nunca se quitó, solo quedó tapado). */
export const presentationShown = (s: ProjectionState | null | undefined): boolean =>
  !!s && (s.itemKind === 'pptx' || s.itemKind === 'html') && !s.clear;

const [state, setState] = createSignal<ProjectionState | null>(null);
const [songsRev, setSongsRev] = createSignal(0);
const [changedSongId, setChangedSongId] = createSignal<string | null>(null);
const [serviceRev, setServiceRev] = createSignal(0);
const [mediaRev, setMediaRev] = createSignal(0);
const [deliveriesRev, setDeliveriesRev] = createSignal(0);
const [mediaProgress, setMediaProgress] = createSignal<Record<string, number>>({});

export interface SyncStatus {
  offline: boolean;
  lastSync: string | null;
  pending: number;
  conflicts: number;
  storageBytes: number;
  storageLimitBytes: number;
  serverMissing?: boolean;
}

const [syncStatus, setSyncStatus] = createSignal<SyncStatus | null>(null);
export const currentSyncStatus = syncStatus;

const [videoPos, setVideoPos] = createSignal<{ time: number; duration: number } | null>(null);
export const videoPosition = videoPos;
const [videoSeek, setVideoSeek] = createSignal<{ time: number; nonce: string } | null>(null);
export const videoSeekRequest = videoSeek;

export async function fetchSyncStatus(): Promise<void> {
  const response = await fetch('/api/sync/status');
  if (response.ok) setSyncStatus(await response.json());
}

export const projectionState = state;
export const catalogSongsRev = songsRev;
export const lastChangedSongId = changedSongId;
export const catalogServiceRev = serviceRev;
export const catalogMediaRev = mediaRev;
export const catalogDeliveriesRev = deliveriesRev;
export const mediaProgressMap = mediaProgress;

export function connectProjection(): void {
  const url = `ws://${window.location.host}/ws`;
  const open = () => {
    const ws = new WebSocket(url);
    ws.onmessage = (event) => {
      const envelope = JSON.parse(event.data);
      if (envelope.type === 'projection') {
        setState(envelope.state);
      } else if (envelope.type === 'songs') {
        setChangedSongId(envelope.id ?? null);
        setSongsRev((r) => r + 1);
      } else if (envelope.type === 'service') {
        setServiceRev((r) => r + 1);
      } else if (envelope.type === 'deliveries') {
        setDeliveriesRev((r) => r + 1);
      } else if (envelope.type === 'media') {
        setMediaRev((r) => r + 1);
      } else if (envelope.type === 'mediaProgress') {
        setMediaProgress((map) => ({ ...map, [envelope.id]: envelope.progress }));
      } else if (envelope.type === 'sync') {
        setSyncStatus(envelope.status);
      } else if (envelope.type === 'videoPos') {
        setVideoPos({ time: envelope.time, duration: envelope.duration });
      } else if (envelope.type === 'videoSeek') {
        setVideoSeek({ time: envelope.time, nonce: envelope.nonce });
      }
    };
    ws.onclose = () => setTimeout(open, 1000);
  };
  open();
}
