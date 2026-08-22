import { For, Show, createResource, createSignal } from 'solid-js';
import { SlideView } from './SlideView';
import { post } from './lib/api';
import { splitSlides } from './lib/slides';
import { projectionState, type DisplaySettings } from './lib/state';

const previewDisplay = (): DisplaySettings => ({
  position: 'middle',
  blackBox: false,
  fontFamily: 'Outfit',
  sizeVh: 16,
  uppercase: projectionState()?.display.uppercase ?? false,
});

async function fetchSong(id: string) {
  const response = await fetch(`/api/songs/${id}`);
  return response.ok ? ((await response.json()) as { id: string; title: string; lyrics: string }) : null;
}

// Editor bloc de notas: título + letra, línea en blanco = nuevo slide.
// Doble vista: texto | slides renderizados con el renderizador real.
export function SongEditor(props: { songId?: string; onClose: (saved: boolean) => void }) {
  const [song] = createResource(() => props.songId, fetchSong);
  const [title, setTitle] = createSignal<string | null>(null);
  const [lyrics, setLyrics] = createSignal<string | null>(null);
  const [confirmDelete, setConfirmDelete] = createSignal(false);
  const [saving, setSaving] = createSignal(false);

  const currentTitle = () => title() ?? song()?.title ?? '';
  const currentLyrics = () => lyrics() ?? song()?.lyrics ?? '';
  const slides = () => splitSlides(currentLyrics());
  const canSave = () => currentTitle().trim().length > 0 && !saving();

  const save = async () => {
    if (!canSave()) return;
    setSaving(true);
    const body = { title: currentTitle().trim(), lyrics: currentLyrics() };
    if (props.songId) {
      await fetch(`/api/songs/${props.songId}`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(body),
      });
    } else {
      await post('songs', body);
    }
    props.onClose(true);
  };

  const remove = async () => {
    if (!confirmDelete()) {
      setConfirmDelete(true);
      return;
    }
    await fetch(`/api/songs/${props.songId}`, { method: 'DELETE' });
    props.onClose(true);
  };

  return (
    <div style={{ position: 'fixed', inset: '0', background: 'rgba(0,0,0,0.6)', 'z-index': '50', display: 'grid', 'place-items': 'center' }}>
      <style>{`
        .editor-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; flex: 1; min-height: 0; }
        @media (max-width: 800px) { .editor-grid { grid-template-columns: 1fr; overflow-y: auto; } }
      `}</style>
      <div
        style={{
          width: 'min(1100px, 96vw)',
          height: 'min(760px, 94vh)',
          background: '#1B1917',
          border: '1px solid #38332E',
          'border-radius': '14px',
          padding: '20px',
          display: 'flex',
          'flex-direction': 'column',
          gap: '14px',
          color: '#F4F1EC',
        }}
      >
        <div style={{ display: 'flex', gap: '12px', 'align-items': 'center' }}>
          <input
            data-title-input
            placeholder="Título de la canción"
            value={currentTitle()}
            onInput={(e) => setTitle(e.currentTarget.value)}
            style={{
              flex: '1',
              height: '48px',
              background: '#131110',
              border: '1px solid #38332E',
              'border-radius': '10px',
              color: '#F4F1EC',
              'font-size': '18px',
              'font-weight': '600',
              padding: '0 14px',
              'font-family': 'inherit',
            }}
          />
          <Show when={props.songId}>
            <button
              data-delete-btn
              onClick={() => void remove()}
              style={{
                height: '44px',
                padding: '0 16px',
                background: confirmDelete() ? '#B3261E' : 'transparent',
                border: '1px solid #B3261E',
                'border-radius': '10px',
                color: confirmDelete() ? '#FFFFFF' : '#E28B86',
                'font-size': '14px',
                'font-weight': '600',
                cursor: 'pointer',
                'font-family': 'inherit',
              }}
            >
              {confirmDelete() ? '¿Confirmar eliminación?' : 'Eliminar'}
            </button>
          </Show>
        </div>

        <div class="editor-grid">
          <textarea
            data-lyrics-input
            placeholder={'Pegá o escribí la letra acá.\n\nUna línea en blanco separa cada slide.'}
            value={currentLyrics()}
            onInput={(e) => setLyrics(e.currentTarget.value)}
            style={{
              resize: 'none',
              background: '#131110',
              border: '1px solid #38332E',
              'border-radius': '10px',
              color: '#F4F1EC',
              'font-size': '16px',
              'line-height': '1.6',
              padding: '14px',
              'font-family': 'inherit',
              'min-height': '200px',
            }}
          />
          <div style={{ 'overflow-y': 'auto', display: 'grid', 'grid-template-columns': 'repeat(2, minmax(0, 1fr))', 'grid-auto-rows': 'max-content', gap: '10px', 'align-content': 'start', 'min-height': '0' }}>
            <For each={slides()}>
              {(slide, index) => {
                const lines = slide.split('\n').length;
                return (
                  <div
                    style={{
                      position: 'relative',
                      'aspect-ratio': '16/9',
                      background: '#0a1220',
                      border: lines > 3 ? '2px solid #E0A100' : '1px solid #2B2724',
                      'border-radius': '8px',
                      overflow: 'hidden',
                    }}
                  >
                    <SlideView text={slide} display={previewDisplay()} />
                    <span style={{ position: 'absolute', top: '4px', left: '8px', 'font-size': '11px', color: '#6E675E' }}>{index() + 1}</span>
                    <Show when={lines > 3}>
                      <span data-too-long style={{ position: 'absolute', top: '4px', right: '8px', 'font-size': '10px', 'font-weight': '700', color: '#E0A100' }}>
                        +3 líneas
                      </span>
                    </Show>
                  </div>
                );
              }}
            </For>
          </div>
        </div>

        <div style={{ display: 'flex', 'justify-content': 'flex-end', gap: '10px' }}>
          <button
            data-cancel-btn
            onClick={() => props.onClose(false)}
            style={{ height: '44px', padding: '0 20px', background: 'transparent', border: '1px solid #38332E', 'border-radius': '10px', color: '#C9C2B8', 'font-size': '15px', 'font-weight': '600', cursor: 'pointer', 'font-family': 'inherit' }}
          >
            Cancelar
          </button>
          <button
            data-save-btn
            onClick={() => void save()}
            disabled={!canSave()}
            style={{ height: '44px', padding: '0 24px', background: canSave() ? '#FF6A1A' : '#5C554D', border: 'none', 'border-radius': '10px', color: '#131110', 'font-size': '15px', 'font-weight': '700', cursor: canSave() ? 'pointer' : 'default', 'font-family': 'inherit' }}
          >
            Guardar
          </button>
        </div>
      </div>
    </div>
  );
}
