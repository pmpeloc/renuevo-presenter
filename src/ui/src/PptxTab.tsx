import { For, Show, createResource } from 'solid-js';
import { post } from './lib/api';
import { gridColumns } from './lib/prefs';
import { projectionState } from './lib/state';

interface PptxInfo {
  hash: string;
  stills: string[];
}

// Grilla de diapositivas exportadas del pptx seleccionado; clic = en vivo
// (el host lanza el slideshow real de PowerPoint sobre el monitor público).
export function PptxTab(props: { hash: string | null; title: string }) {
  const state = projectionState;
  const [info] = createResource(
    () => props.hash,
    async (hash) => {
      const response = await fetch(`/api/pptx/${hash}`);
      return response.ok ? ((await response.json()) as PptxInfo) : null;
    },
  );

  const isLive = () => state()?.itemId === `pptx:${props.hash}`;

  return (
    <Show
      when={props.hash}
      fallback={<div style={{ display: 'grid', 'place-items': 'center', flex: '1', color: '#6E675E', 'font-size': '15px' }}>Elegí una presentación en "Diapositivas" (a la izquierda) o agregá una ahí</div>}
    >
      <div style={{ display: 'grid', 'grid-template-columns': `repeat(${gridColumns()}, minmax(0, 1fr))`, 'grid-auto-rows': 'max-content', gap: '12px', padding: '14px 16px', 'overflow-y': 'auto', 'align-content': 'start', flex: '1', 'min-height': '0' }}>
        <For each={info()?.stills ?? []}>
          {(still, index) => {
            const live = () => isLive() && state()?.slideIndex === index();
            return (
              <div
                data-pptx-card
                onClick={() => void post('projection/pptx', { hash: props.hash, title: props.title, index: index() })}
                style={{
                  position: 'relative',
                  'aspect-ratio': '16/9',
                  background: '#000000',
                  border: live() ? '2px solid #FF6A1A' : '1px solid #2B2724',
                  'border-radius': '10px',
                  overflow: 'hidden',
                  cursor: 'pointer',
                }}
              >
                <img src={still} alt={`Diapositiva ${index() + 1}`} style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': 'contain' }} />
                <span style={{ position: 'absolute', top: '6px', left: '10px', 'font-size': '12px', 'font-weight': '600', color: live() ? '#FF6A1A' : '#A39B90', 'text-shadow': '0 1px 3px rgba(0,0,0,0.9)' }}>{index() + 1}</span>
                <Show when={live()}>
                  <span data-live-chip style={{ position: 'absolute', top: '6px', right: '8px', padding: '3px 9px', 'border-radius': '999px', background: '#FF6A1A', color: '#131110', 'font-size': '11px', 'font-weight': '800' }}>
                    EN VIVO
                  </span>
                </Show>
              </div>
            );
          }}
        </For>
      </div>
    </Show>
  );
}
