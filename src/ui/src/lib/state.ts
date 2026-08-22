import { createSignal } from 'solid-js';

export interface DisplaySettings {
  position: 'top' | 'middle' | 'bottom';
  blackBox: boolean;
  fontFamily: string;
  sizeVh: number;
}

export interface ProjectionState {
  itemTitle: string | null;
  itemKind: string | null;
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
export const projectionState = state;

export function connectProjection(): void {
  const url = `ws://${window.location.host}/ws`;
  const open = () => {
    const ws = new WebSocket(url);
    ws.onmessage = (event) => setState(JSON.parse(event.data));
    ws.onclose = () => setTimeout(open, 1000);
  };
  open();
}
