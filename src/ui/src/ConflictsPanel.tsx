import { For, createResource } from 'solid-js';
import { post } from './lib/api';
import { useEscape } from './lib/escape';

interface Conflict {
  id: string;
  localTitle: string;
  localLyrics: string;
  remoteTitle: string;
  remoteLyrics: string;
}

const column = {
  flex: '1',
  display: 'flex',
  'flex-direction': 'column',
  gap: '6px',
  'min-width': '0',
};
const lyricsBox = {
  background: '#131110',
  border: '1px solid #2B2724',
  'border-radius': '10px',
  padding: '10px 12px',
  'font-size': '13px',
  'line-height': '1.5',
  'white-space': 'pre-wrap' as const,
  'max-height': '180px',
  'overflow-y': 'auto' as const,
  color: '#C9C2B8',
};

// La misma canción fue editada en dos lugares: el operador decide, nunca se
// sobrescribe en silencio.
export function ConflictsPanel(props: { onClose: () => void }) {
  useEscape(() => props.onClose());
  const [conflicts, { refetch }] = createResource(
    async () => (await (await fetch('/api/sync/conflicts')).json()) as Conflict[],
  );

  const resolve = async (id: string, keepMine: boolean) => {
    await post('sync/resolve', { id, keepMine });
    const remaining = await refetch();
    if (!remaining || remaining.length === 0) props.onClose();
  };

  return (
    <div style={{ position: 'fixed', inset: '0', background: 'rgba(0,0,0,0.6)', 'z-index': '50', display: 'grid', 'place-items': 'center' }}>
      <div style={{ width: 'min(860px, 96%)', 'max-height': '90%', 'overflow-y': 'auto', background: '#1B1917', border: '1px solid #38332E', 'border-radius': '14px', padding: '22px', display: 'flex', 'flex-direction': 'column', gap: '18px', color: '#F4F1EC' }}>
        <span style={{ 'font-size': '18px', 'font-weight': '700' }}>Conflictos de sincronización</span>
        <span style={{ 'font-size': '14px', color: '#A39B90' }}>
          Estas canciones se editaron en dos lugares a la vez. Elegí qué versión conservar en cada una.
        </span>
        <For each={conflicts() ?? []}>
          {(conflict) => (
            <div data-conflict style={{ display: 'flex', 'flex-direction': 'column', gap: '10px', border: '1px solid #38332E', 'border-radius': '12px', padding: '14px' }}>
              <div style={{ display: 'flex', gap: '14px' }}>
                <div style={column}>
                  <span style={{ 'font-size': '12px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#FFB98C' }}>ESTA COMPUTADORA</span>
                  <span style={{ 'font-size': '15px', 'font-weight': '600' }}>{conflict.localTitle}</span>
                  <div style={lyricsBox}>{conflict.localLyrics}</div>
                  <button
                    data-keep-mine
                    onClick={() => void resolve(conflict.id, true)}
                    style={{ height: '42px', background: '#FF6A1A', border: 'none', 'border-radius': '10px', color: '#131110', 'font-size': '14px', 'font-weight': '700', cursor: 'pointer', 'font-family': 'inherit' }}
                  >
                    Quedarme con esta
                  </button>
                </div>
                <div style={column}>
                  <span style={{ 'font-size': '12px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#A39B90' }}>LA OTRA VERSIÓN</span>
                  <span style={{ 'font-size': '15px', 'font-weight': '600' }}>{conflict.remoteTitle}</span>
                  <div style={lyricsBox}>{conflict.remoteLyrics}</div>
                  <button
                    data-keep-theirs
                    onClick={() => void resolve(conflict.id, false)}
                    style={{ height: '42px', background: 'transparent', border: '1px solid #FF6A1A', 'border-radius': '10px', color: '#FFB98C', 'font-size': '14px', 'font-weight': '700', cursor: 'pointer', 'font-family': 'inherit' }}
                  >
                    Quedarme con esta
                  </button>
                </div>
              </div>
            </div>
          )}
        </For>
        <div style={{ display: 'flex', 'justify-content': 'flex-end' }}>
          <button data-conflicts-close onClick={() => props.onClose()} style={{ height: '42px', padding: '0 20px', background: 'transparent', border: '1px solid #38332E', 'border-radius': '10px', color: '#C9C2B8', 'font-size': '14px', 'font-weight': '600', cursor: 'pointer', 'font-family': 'inherit' }}>
            Cerrar
          </button>
        </div>
      </div>
    </div>
  );
}
