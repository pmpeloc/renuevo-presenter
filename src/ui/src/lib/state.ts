import { createSignal } from 'solid-js';

export interface DisplaySettings {
  position: 'top' | 'middle' | 'bottom';
  blackBox: boolean;
  fontFamily: string;
  sizeVh: number;
}

export interface SlideData {
  text: string;
  reference: string | null;
}

export interface ProjectionState {
  itemId: string | null;
  itemTitle: string | null;
  itemKind: string | null;
  slides: SlideData[];
  slideIndex: number;
  slideCount: number;
  currentText: string | null;
  nextText: string | null;
  reference: string | null;
  backgroundUrl: string | null;
  black: boolean;
  clear: boolean;
  display: DisplaySettings;
}

const [state, setState] = createSignal<ProjectionState | null>(null);
const [songsRev, setSongsRev] = createSignal(0);
const [changedSongId, setChangedSongId] = createSignal<string | null>(null);
const [serviceRev, setServiceRev] = createSignal(0);

export const projectionState = state;
export const catalogSongsRev = songsRev;
export const lastChangedSongId = changedSongId;
export const catalogServiceRev = serviceRev;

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
      }
    };
    ws.onclose = () => setTimeout(open, 1000);
  };
  open();
}
