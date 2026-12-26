import { For, Show, createMemo, createResource, createSignal, onCleanup, onMount } from 'solid-js';
import { SlideView } from './SlideView';
import { SongBackgroundPicker } from './SongBackgroundPicker';
import { post } from './lib/api';
import { dragHandle } from './lib/drag';
import { useEscape } from './lib/escape';
import { editorLyricsWidth, setEditorLyricsWidth } from './lib/prefs';
import { TEXT_COLORS, applyTag, clearFormat, type Edit } from './lib/richText';
import { splitSlides } from './lib/slides';
import { projectionState, type DisplaySettings } from './lib/state';

const previewDisplay = (): DisplaySettings => ({
  position: 'middle',
  blackBox: false,
  fontFamily: 'Outfit',
  sizeVh: 16,
  uppercase: projectionState()?.display.uppercase ?? false,
  // el estilo general de Ajustes también se ve en la vista previa
  color: projectionState()?.display.color,
  bold: projectionState()?.display.bold,
  italic: projectionState()?.display.italic,
  underline: projectionState()?.display.underline,
});

// Fondo que está en uso: cada cuadro de la vista previa lo muestra detrás de la letra, para ver
// cómo va a quedar. De un video se usa su miniatura fija: una sola imagen, que el navegador
// decodifica una vez para todos los cuadros (un video por cuadro sí gastaría mucho).
const previewBackground = (): string | null => {
  const state = projectionState();
  if (!state?.backgroundUrl) return null;
  return state.backgroundKind === 'video' ? state.backgroundUrl.replace(/\.mp4$/, '.jpg') : state.backgroundUrl;
};

const formatButton = { width: '34px', height: '32px', 'border-radius': '8px', background: '#131110', border: '1px solid #38332E', color: '#F4F1EC', 'font-size': '15px', cursor: 'pointer', 'font-family': 'inherit' };
const formatButtonWide = { ...formatButton, width: 'auto', padding: '0 12px', 'font-size': '13px', color: '#C9C2B8' };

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
  // Formato: un botón arriba a la derecha que despliega los controles hacia abajo
  const [formatOpen, setFormatOpen] = createSignal(false);
  // Ancho del cuadro de la letra: se ajusta arrastrando solo con el botón de abajo prendido
  const [resizing, setResizing] = createSignal(false);
  const lyricsResize = dragHandle({ axis: 'x', get: editorLyricsWidth, set: (v) => setEditorLyricsWidth(Math.round(Math.min(800, Math.max(260, v)))) });
  // Fondo propio de la canción: se pone solo cuando sale en vivo. undefined = no se tocó.
  const [savedBackground] = createResource(
    () => props.songId,
    async (id) => {
      const response = await fetch(`/api/songs/${id}/background`);
      return response.ok ? ((await response.json()) as { hash: string | null }).hash : null;
    },
  );
  const [pickedBackground, setPickedBackground] = createSignal<string | null | undefined>();
  const [backgroundsOpen, setBackgroundsOpen] = createSignal(false);
  const songBackground = () => (pickedBackground() !== undefined ? pickedBackground()! : (savedBackground() ?? null));
  const backgroundChanged = () => pickedBackground() !== undefined && pickedBackground() !== (savedBackground() ?? null);
  // el propio de la canción o, si no tiene, el que está en uso
  const shownBackground = () => (songBackground() ? `/media/${songBackground()}.jpg` : previewBackground());
  let formatMenu: HTMLDivElement | undefined;
  const closeFormatOnOutside = (event: PointerEvent) => {
    if (formatOpen() && formatMenu && !formatMenu.contains(event.target as Node)) setFormatOpen(false);
  };
  const closeFormatOnEscape = (event: KeyboardEvent) => {
    if (event.key === 'Escape' && formatOpen()) {
      event.stopPropagation();
      setFormatOpen(false);
    }
  };
  document.addEventListener('pointerdown', closeFormatOnOutside, true);
  document.addEventListener('keydown', closeFormatOnEscape, true);
  onCleanup(() => {
    document.removeEventListener('pointerdown', closeFormatOnOutside, true);
    document.removeEventListener('keydown', closeFormatOnEscape, true);
  });

  const currentTitle = () => title() ?? song()?.title ?? '';
  const currentLyrics = () => lyrics() ?? song()?.lyrics ?? '';
  // La vista previa se pone al día cuando se deja de escribir un momento, no con cada tecla:
  // rearmarla y volver a medir la letra por cada tecla dejaba el teclado atrás en una compu
  // lenta que además está proyectando (lo que se escribe y lo que se guarda no esperan).
  const [previewLyrics, setPreviewLyrics] = createSignal<string | null>(null);
  let previewTimer: ReturnType<typeof setTimeout> | undefined;
  const typeLyrics = (value: string) => {
    setLyrics(value);
    clearTimeout(previewTimer);
    previewTimer = setTimeout(() => setPreviewLyrics(value), 250);
  };
  onCleanup(() => clearTimeout(previewTimer));
  const slides = createMemo(() => splitSlides(previewLyrics() ?? song()?.lyrics ?? ''));
  // botones de formato: actúan sobre lo seleccionado en el cuadro de la letra y lo dejan seleccionado
  let textarea!: HTMLTextAreaElement;
  let titleInput!: HTMLInputElement;
  // Se abre listo para escribir (en la letra, o en el título si la canción es nueva), sin tener
  // que hacer clic antes. En pantallas táctiles no: abriría el teclado encima de la letra.
  onMount(() => {
    if (matchMedia('(pointer: fine)').matches) (props.songId ? textarea : titleInput).focus();
  });
  const format =(edit: (value: string, start: number, end: number) => Edit) => {
    const result = edit(currentLyrics(), textarea.selectionStart, textarea.selectionEnd);
    clearTimeout(previewTimer);
    setLyrics(result.value);
    setPreviewLyrics(result.value); // un botón de formato se ve enseguida
    textarea.value = result.value;
    textarea.focus();
    textarea.setSelectionRange(result.start, result.end);
  };
  const canSave = () => currentTitle().trim().length > 0 && !saving();
  // Esc cierra igual que Cancelar (que descarta sin preguntar), así que con cambios sin guardar no
  // cierra: no hay pedido de confirmación y tirar lo escrito en silencio con una tecla suelta es peor
  // que un clic. Sin cambios, cierra.
  const dirty = () =>
    backgroundChanged() || (title() !== null && title() !== (song()?.title ?? '')) || (lyrics() !== null && lyrics() !== (song()?.lyrics ?? ''));
  useEscape(() => {
    if (!dirty()) props.onClose(false);
  });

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
    }
    const id = props.songId ?? ((await (await post('songs', body)).json()) as { id: string }).id;
    if (backgroundChanged()) {
      await fetch(`/api/songs/${id}/background`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ hash: pickedBackground() }),
      });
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
    // flex y no grid: con grid, el alto en % de la ventana se medía contra una fila que crece con
    // el contenido, y una canción larga empujaba la ventana fuera de la pantalla (sin Guardar a la vista)
    <div style={{ position: 'fixed', inset: '0', background: 'rgba(0,0,0,0.6)', 'z-index': '50', display: 'flex', 'align-items': 'center', 'justify-content': 'center' }}>
      <style>{`
        .editor-grid { display: grid; grid-template-columns: min(var(--lyrics-width), 60%) 16px minmax(0, 1fr); flex: 1; min-height: 0; }
        @media (max-width: 800px) { .editor-grid { grid-template-columns: 1fr; gap: 16px; overflow-y: auto; } .editor-grip { display: none !important; } }
      `}</style>
      <div
        data-song-editor
        style={{
          'box-sizing': 'border-box',
          width: 'min(1140px, 96%)',
          height: 'min(800px, 96%)',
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
            ref={titleInput}
            data-title-input
            placeholder="Título de la canción"
            value={currentTitle()}
            onInput={(e) => setTitle(e.currentTarget.value)}
            style={{
              // la mitad del ancho y un poco más baja: el resto de la fila es para el formato
              flex: '0 1 50%',
              'min-width': '0',
              height: '42px',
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
          <div style={{ flex: '1' }}></div>
          <button
            data-song-background-btn
            aria-expanded={backgroundsOpen()}
            title="Elegir el video que se pone solo cuando esta canción sale en vivo"
            onClick={() => setBackgroundsOpen(!backgroundsOpen())}
            style={{ height: '42px', padding: '0 14px', 'flex-shrink': '0', background: backgroundsOpen() ? '#FF6A1A' : '#131110', border: `1px solid ${backgroundsOpen() ? '#FF6A1A' : '#38332E'}`, 'border-radius': '10px', color: backgroundsOpen() ? '#131110' : '#F4F1EC', 'font-size': '14px', 'font-weight': '600', cursor: 'pointer', 'font-family': 'inherit' }}
          >
            Predeterminar fondo {backgroundsOpen() ? '▴' : '▾'}
          </button>
          {/* los controles de formato se despliegan hacia abajo desde este botón */}
          <div ref={formatMenu} style={{ position: 'relative', 'flex-shrink': '0' }}>
            <button
              data-format-menu-btn
              aria-expanded={formatOpen()}
              title="Negrita, cursiva, subrayado, color y tamaño de lo seleccionado"
              onMouseDown={(e) => e.preventDefault()}
              onClick={() => setFormatOpen(!formatOpen())}
              style={{ height: '42px', padding: '0 14px', background: formatOpen() ? '#FF6A1A' : '#131110', border: formatOpen() ? '1px solid #FF6A1A' : '1px solid #38332E', 'border-radius': '10px', color: formatOpen() ? '#131110' : '#F4F1EC', 'font-size': '14px', 'font-weight': '600', cursor: 'pointer', 'font-family': 'inherit', display: 'flex', 'align-items': 'center', gap: '8px' }}
            >
              <span><b>N</b> <i>K</i> <u>S</u></span> Formato {formatOpen() ? '▴' : '▾'}
            </button>
        {/* Formato por partes, como en Word: seleccionar texto y tocar un botón (sin selección: la línea del cursor).
            mousedown cancelado: el clic en un botón no le saca la selección al cuadro de la letra */}
        <Show when={formatOpen()}>
        <div
          data-format-bar
          style={{ position: 'absolute', top: 'calc(100% + 6px)', right: '0', 'z-index': '5', width: 'max-content', 'max-width': 'min(560px, 80vw)', display: 'flex', 'align-items': 'center', gap: '6px', 'flex-wrap': 'wrap', padding: '10px', background: '#1B1917', border: '1px solid #38332E', 'border-radius': '10px', 'box-shadow': '0 10px 30px rgba(0,0,0,0.5)' }}
          onMouseDown={(e) => {
            if ((e.target as HTMLElement).closest('button')) e.preventDefault();
          }}
        >
          <button data-format="b" title="Negrita" style={formatButton} onClick={() => format((v, s, e) => applyTag(v, s, e, 'b'))}>
            <b>N</b>
          </button>
          <button data-format="i" title="Cursiva" style={formatButton} onClick={() => format((v, s, e) => applyTag(v, s, e, 'i'))}>
            <i>K</i>
          </button>
          <button data-format="u" title="Subrayado" style={formatButton} onClick={() => format((v, s, e) => applyTag(v, s, e, 'u'))}>
            <u>S</u>
          </button>
          <span style={{ width: '1px', height: '22px', background: '#38332E', margin: '0 4px' }}></span>
          <For each={TEXT_COLORS}>
            {(color) => (
              <button
                data-format-color={color}
                title={`Color ${color}`}
                onClick={() => format((v, s, e) => applyTag(v, s, e, 'color', color))}
                style={{ width: '26px', height: '26px', 'border-radius': '50%', border: '2px solid #38332E', background: color, cursor: 'pointer', padding: '0' }}
              ></button>
            )}
          </For>
          <input
            data-format-color-custom
            type="color"
            title="Otro color"
            value="#FFD400"
            onChange={(e) => {
              const color = e.currentTarget.value.toUpperCase();
              format((v, s, end) => applyTag(v, s, end, 'color', color));
            }}
            style={{ width: '32px', height: '30px', padding: '0', border: '1px solid #38332E', 'border-radius': '6px', background: '#131110', cursor: 'pointer' }}
          />
          <span style={{ width: '1px', height: '22px', background: '#38332E', margin: '0 4px' }}></span>
          <select
            data-format-size
            title="Tamaño de lo seleccionado"
            onChange={(e) => {
              const size = e.currentTarget.value;
              e.currentTarget.value = '';
              if (size) format((v, s, end) => applyTag(v, s, end, 'size', size));
            }}
            style={{ height: '32px', background: '#131110', border: '1px solid #38332E', 'border-radius': '8px', color: '#F4F1EC', 'font-size': '13px', padding: '0 6px', 'font-family': 'inherit' }}
          >
            <option value="">Tamaño…</option>
            <For each={[50, 75, 125, 150, 200]}>{(size) => <option value={size}>{size} %</option>}</For>
          </select>
          <button data-format="clear" title="Quitar el formato de lo seleccionado (o de toda la letra)" style={formatButtonWide} onClick={() => format(clearFormat)}>
            Quitar formato
          </button>
        </div>
        </Show>
          </div>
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

        <div class="editor-grid" style={{ '--lyrics-width': `${editorLyricsWidth()}px` }}>
          <textarea
            ref={textarea}
            data-lyrics-input
            placeholder={'Pegá o escribí la letra acá.\n\nUna línea en blanco separa cada slide.'}
            value={currentLyrics()}
            onInput={(e) => typeLyrics(e.currentTarget.value)}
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
              'min-width': '0',
            }}
          />
          {/* manija entre la letra y la vista previa: solo se arrastra con "Ancho de la letra" prendido */}
          <div class="editor-grip" style={{ position: 'relative' }}>
            <Show when={resizing()}>
              <div
                data-lyrics-resize
                title="Arrastrá para hacer más ancho o más angosto el cuadro de la letra"
                {...lyricsResize}
                style={{ position: 'absolute', top: '0', bottom: '0', left: '2px', right: '2px', cursor: 'ew-resize', 'touch-action': 'none', 'border-radius': '6px', background: 'rgba(255,106,26,0.18)', display: 'flex', 'align-items': 'center', 'justify-content': 'center' }}
              >
                <div style={{ width: '3px', height: '48px', 'border-radius': '2px', background: '#FF6A1A' }}></div>
              </div>
            </Show>
          </div>
          <div style={{ display: 'flex', 'flex-direction': 'column', 'min-height': '0', 'min-width': '0' }}>
          <Show when={backgroundsOpen()}>
            <SongBackgroundPicker selected={songBackground()} onPick={setPickedBackground} />
          </Show>
          <div style={{ flex: '1', 'overflow-y': 'auto', display: 'grid', 'grid-template-columns': 'repeat(2, minmax(0, 1fr))', 'grid-auto-rows': 'max-content', gap: '10px', 'align-content': 'start', 'min-height': '0' }}>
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
                    <Show when={shownBackground()}>
                      <img data-editor-preview-bg src={shownBackground()!} alt="" draggable={false} style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': 'cover' }} />
                    </Show>
                    <SlideView text={slide} rich display={previewDisplay()} />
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
        </div>

        <div style={{ display: 'flex', 'justify-content': 'flex-end', gap: '10px' }}>
          <button
            data-lyrics-width-btn
            aria-pressed={resizing()}
            title="Prendelo y arrastrá la manija naranja para cambiar el ancho del cuadro de la letra"
            onClick={() => setResizing(!resizing())}
            style={{ height: '44px', padding: '0 16px', 'margin-right': 'auto', background: resizing() ? '#FF6A1A' : 'transparent', border: resizing() ? '1px solid #FF6A1A' : '1px solid #38332E', 'border-radius': '10px', color: resizing() ? '#131110' : '#C9C2B8', 'font-size': '14px', 'font-weight': '600', cursor: 'pointer', 'font-family': 'inherit' }}
          >
            {resizing() ? 'Listo' : '↔ Ancho de la letra'}
          </button>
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
