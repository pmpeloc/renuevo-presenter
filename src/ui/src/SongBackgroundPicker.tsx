import { For, Show, createResource } from 'solid-js';
import { mediaThumb } from './lib/api';
import { dragHandle } from './lib/drag';
import { mediaOrders, sortMedia } from './lib/mediaOrder';
import { editorBackgroundsHeight, setEditorBackgroundsHeight, videoOrder } from './lib/prefs';

interface Video {
  id: string;
  hash: string;
  kind: string;
  originalName: string;
  file: string | null;
  status: string;
  createdAt: string;
  uses: number;
}

const MIN_HEIGHT = 75; // 2 cm
const ROOM_FOR_SLIDES = 140; // siempre queda a la vista algo de la letra

/**
 * Tira de videos arriba de los cuadros de la letra. Arranca de 3 cm y se estira hacia abajo: los
 * videos miden lo que mide la tira, así que crecen a la misma velocidad que la mano.
 */
export function SongBackgroundPicker(props: { selected: string | null; onPick: (hash: string | null) => void }) {
  const [videos] = createResource(async () => {
    const all = (await (await fetch('/api/media?kind=video')).json()) as Video[];
    return sortMedia(all.filter((v) => v.status === 'ready'), (mediaOrders[videoOrder()] ?? mediaOrders[0])[0]);
  });
  let root!: HTMLDivElement;
  const resize = dragHandle({
    axis: 'y',
    get: editorBackgroundsHeight,
    set: (value) => {
      const most = (root.parentElement?.clientHeight ?? 600) - ROOM_FOR_SLIDES;
      setEditorBackgroundsHeight(Math.round(Math.max(MIN_HEIGHT, Math.min(most, value))));
    },
  });
  const tile = (on: boolean) => ({
    position: 'relative', 'box-sizing': 'border-box', height: `${editorBackgroundsHeight() - 14}px`, 'aspect-ratio': '16/9', 'max-width': '100%', 'flex-shrink': '0', padding: '0', overflow: 'hidden', 'border-radius': '8px', background: '#131110', border: on ? '3px solid #FF6A1A' : '1px solid #38332E', color: on ? '#FFB98C' : '#C9C2B8', 'font-size': '13px', 'font-weight': '600', 'font-family': 'inherit', cursor: 'pointer',
  }) as const;

  return (
    <div ref={root} style={{ position: 'relative', 'flex-shrink': '0' }}>
      <div
        data-song-backgrounds
        role="group"
        aria-label="Fondo de esta canción"
        style={{ 'box-sizing': 'border-box', height: `${editorBackgroundsHeight()}px`, display: 'flex', 'flex-wrap': 'wrap', 'align-content': 'flex-start', gap: '8px', padding: '6px', 'overflow-y': 'auto', background: '#131110', border: '1px solid #38332E', 'border-radius': '10px' }}
      >
        <For each={videos() ?? []}>
          {(video) => (
            <button data-song-background={video.hash} aria-pressed={props.selected === video.hash} title={video.originalName} onClick={() => props.onPick(video.hash)} style={tile(props.selected === video.hash)}>
              <img src={mediaThumb(video)} alt={video.originalName} loading="lazy" draggable={false} style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': 'cover' }} />
            </button>
          )}
        </For>
        <Show when={videos()?.length === 0}>
          <span style={{ 'font-size': '13px', color: '#A39B90', 'align-self': 'center' }}>Todavía no hay videos agregados.</span>
        </Show>
      </div>
      <div
        data-song-backgrounds-resize
        title="Arrastrá hacia abajo para ver los videos más grandes"
        {...resize}
        style={{ height: '26px', display: 'flex', 'align-items': 'center', 'justify-content': 'center', cursor: 'ns-resize', 'touch-action': 'none' }}
      >
        <div style={{ width: '48px', height: '4px', 'border-radius': '2px', background: '#FF6A1A' }}></div>
      </div>
      <Show when={props.selected !== null}>
        <button data-song-background-clear onClick={() => props.onPick(null)} style={{ position: 'absolute', right: '0', bottom: '2px', height: '22px', padding: '0 10px', background: '#131110', border: '1px solid #38332E', 'border-radius': '999px', color: '#F4F1EC', 'font-size': '12px', 'font-weight': '600', cursor: 'pointer', 'font-family': 'inherit' }}>
          Quitar fondo
        </button>
      </Show>
    </div>
  );
}
