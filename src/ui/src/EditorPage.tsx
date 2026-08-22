import { For, Show, createEffect, createResource, createSignal } from 'solid-js';
import { SongEditor } from './SongEditor';
import { catalogSongsRev } from './lib/state';

interface SongSummary {
  id: string;
  title: string;
}

// Editor LAN: solo crear, editar y borrar canciones. Nada de medios, servicio ni proyección.
export function EditorPage() {
  const [query, setQuery] = createSignal('');
  const [results, { refetch }] = createResource(
    () => query(),
    async (q) => (await (await fetch(`/api/songs?query=${encodeURIComponent(q)}`)).json()) as SongSummary[],
  );
  createEffect(() => {
    void catalogSongsRev();
    void refetch();
  });
  const [editor, setEditor] = createSignal<{ songId?: string } | null>(null);

  return (
    <div
      style={{
        position: 'fixed',
        inset: '0',
        background: '#131110',
        color: '#F4F1EC',
        display: 'flex',
        'flex-direction': 'column',
        'font-family': "'Outfit', 'Segoe UI', system-ui, sans-serif",
      }}
    >
      <div style={{ display: 'flex', 'align-items': 'center', gap: '12px', height: '56px', padding: '0 16px', 'border-bottom': '1px solid #2B2724', 'flex-shrink': '0' }}>
        <span style={{ 'font-size': '16px', 'font-weight': '600' }}>Canciones</span>
        <div style={{ flex: '1' }}></div>
        <button
          data-editor-new
          onClick={() => setEditor({})}
          style={{ height: '40px', padding: '0 16px', background: '#FF6A1A', border: 'none', 'border-radius': '10px', color: '#131110', 'font-size': '14px', 'font-weight': '700', cursor: 'pointer', 'font-family': 'inherit' }}
        >
          + Nueva
        </button>
      </div>
      <div style={{ padding: '12px 16px 0 16px', 'flex-shrink': '0' }}>
        <input
          data-editor-search
          placeholder="Buscar canción…"
          value={query()}
          onInput={(e) => setQuery(e.currentTarget.value)}
          style={{ width: '100%', 'box-sizing': 'border-box', height: '46px', background: '#1E1B18', border: '1px solid #38332E', 'border-radius': '10px', color: '#F4F1EC', 'font-size': '15px', padding: '0 14px', 'font-family': 'inherit' }}
        />
      </div>
      <div style={{ display: 'flex', 'flex-direction': 'column', gap: '2px', padding: '10px 12px', 'overflow-y': 'auto', flex: '1' }}>
        <For each={results() ?? []}>
          {(song) => (
            <button
              data-editor-song
              onClick={() => setEditor({ songId: song.id })}
              style={{ display: 'flex', 'align-items': 'center', 'min-height': '48px', padding: '0 12px', 'border-radius': '9px', background: 'transparent', border: 'none', color: '#F4F1EC', 'font-size': '16px', 'font-weight': '500', 'text-align': 'left', cursor: 'pointer', 'font-family': 'inherit' }}
            >
              {song.title}
            </button>
          )}
        </For>
      </div>
      <Show when={editor()}>
        <SongEditor songId={editor()!.songId} onClose={() => setEditor(null)} />
      </Show>
    </div>
  );
}
