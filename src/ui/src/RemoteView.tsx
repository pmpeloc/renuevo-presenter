import { For, Index, Show, createEffect, createResource, createSignal, onCleanup } from 'solid-js';
import { DeckProgress, ModeratorView } from './ModeratorView';
import { post } from './lib/api';
import { preferredVersion } from './lib/bibles';
import { formatClock } from './lib/clock';
import { dragHandle } from './lib/drag';
import { remoteGridColumns, remoteGridSize, remoteListHeight, setRemoteGridSize, setRemoteListHeight } from './lib/prefs';
import { stripRich } from './lib/richText';
import { splitSlides } from './lib/slides';
import { SongEditor } from './SongEditor';
import { catalogMediaRev, catalogServiceRev, catalogSongsRev, projectionState, type ProjectionState } from './lib/state';

interface RemoteMedia {
  id: string;
  hash: string;
  kind: string;
  originalName: string;
  file: string | null;
  status: string;
}

interface ServiceItem {
  id: string;
  kind: string;
  refId: string | null;
  title: string;
}

interface Verse {
  book: number;
  chapter: number;
  verse: number;
  text: string;
}

// Control remoto desde el celular: lo justo para operar el servicio con el pulgar.
export function RemoteView() {
  const state = projectionState;
  const [now, setNow] = createSignal(formatClock(new Date()));
  const timer = setInterval(() => setNow(formatClock(new Date())), 1000);
  onCleanup(() => clearInterval(timer));

  const [service, { refetch: refetchService }] = createResource(
    async () => (await (await fetch('/api/service')).json()) as ServiceItem[],
  );
  createEffect(() => {
    void catalogServiceRev();
    void refetchService();
  });

  // Diapositivas (deck HTML o pptx): si la compu pasa a otra cosa, el celular las sigue
  // mostrando "fuera del aire" hasta que se toque una (vuelve a vivo) o se proyecte otra cosa desde acá.
  const slideRef = (s: ProjectionState | null) => {
    const match = /^(deck|pptx):(.+)$/.exec(s?.itemId ?? '');
    return match ? { kind: match[1], refId: match[2] } : null;
  };
  const [pinned, setPinned] = createSignal<ProjectionState | null>(null);
  createEffect(() => {
    const s = state();
    if (slideRef(s)) setPinned(s);
  });
  const offAir = () => !!pinned() && !slideRef(state());
  const view = () => (offAir() ? pinned() : state());
  const pick = (index: number) => {
    const ref = offAir() ? slideRef(pinned()) : null;
    if (!ref) void post('projection/goto', { index });
    else if (ref.kind === 'deck') void post('projection/deck', { id: ref.refId, index });
    else void post('projection/pptx', { hash: ref.refId, title: pinned()!.itemTitle, index });
  };
  // Las flechas siempre manejan la presentación del que predica: si la compu puso otra
  // cosa (un versículo, una letra), avanzan SU presentación y la devuelven al aire en vez
  // de mover lo que puso la compu.
  const step = (delta: 1 | -1) => {
    const mine = offAir() ? pinned() : null;
    if (mine) pick(Math.max(0, Math.min(mine.slideCount - 1, mine.slideIndex + delta)));
    else void post(delta > 0 ? 'projection/next' : 'projection/prev');
  };

  // Notebook (o tablet acostada): columna lateral, más miniaturas y el modo predicación ancho.
  const wideQuery = matchMedia('(min-width: 760px)');
  const [wide, setWide] = createSignal(wideQuery.matches);
  const onWide = () => setWide(wideQuery.matches);
  wideQuery.addEventListener('change', onWide);
  onCleanup(() => wideQuery.removeEventListener('change', onWide));

  // teclado o control de presentaciones (manda flechas / Re Pág / Av Pág): avanza y retrocede
  const onKey = (e: KeyboardEvent) => {
    const target = e.target as HTMLElement | null;
    if (e.altKey || e.ctrlKey || e.metaKey || newSong()) return;
    if (target?.closest('input, textarea, select, [contenteditable="true"]')) return;
    const delta = ['ArrowRight', 'ArrowDown', 'PageDown', ' '].includes(e.key) ? 1 : ['ArrowLeft', 'ArrowUp', 'PageUp'].includes(e.key) ? -1 : 0;
    if (!delta) return;
    e.preventDefault();
    step(delta);
  };
  window.addEventListener('keydown', onKey);
  onCleanup(() => window.removeEventListener('keydown', onKey));

  // con un deck HTML el celular pasa a vista moderador; el servicio queda tras un botón
  const moderator = () => view()?.itemKind === 'html' && !!view()?.itemUrl;
  const [showService, setShowService] = createSignal(false);

  // tabs: Servicio (principal) y Canciones (buscar en todo el catálogo)
  const [tab, setTab] = createSignal<'service' | 'songs' | 'media'>('service');
  const [songQuery, setSongQuery] = createSignal('');
  const [songResults, { refetch: refetchSongs }] = createResource(songQuery, async (q) =>
    (await (await fetch(`/api/songs?query=${encodeURIComponent(q)}`)).json()) as { id: string; title: string }[],
  );
  createEffect(() => {
    void catalogSongsRev(); // una letra nueva (de acá o de la compu) aparece sola
    void refetchSongs();
  });
  const [newSong, setNewSong] = createSignal(false);

  // fondos: los videos e imágenes que ya están listos en la compu; tocar uno lo pone (o lo saca)
  const [backgrounds, { refetch: refetchBackgrounds }] = createResource(async () => {
    const lists = await Promise.all(
      ['video', 'image'].map(async (kind) => (await (await fetch(`/api/media?kind=${kind}`)).json()) as RemoteMedia[]),
    );
    return lists.flat().filter((media) => media.status === 'ready' && media.file);
  });
  createEffect(() => {
    void catalogMediaRev(); // lo que se sube (de acá o de la compu) aparece solo cuando queda listo
    void refetchBackgrounds();
  });
  const backgroundInUse = (media: RemoteMedia) => state()?.backgroundUrl === `/media/${media.file}`;

  // La lista (canciones o fondos) se estira, se achica o se oculta con la línea naranja de
  // abajo: arrastrarla hasta arriba oculta la lista; hasta abajo, oculta las diapositivas.
  // Un toque la oculta o la vuelve a mostrar.
  let list: HTMLDivElement | undefined;
  let slidesGrid: HTMLDivElement | undefined;
  let listRoom = 0; // alto máximo: lo que mide la lista más lo que le queda a las diapositivas
  const listDrag = dragHandle({
    axis: 'y',
    get: () => {
      const shown = remoteListHeight() > 0 ? (list?.offsetHeight ?? 0) : 0;
      listRoom = shown + (slidesGrid?.isConnected ? slidesGrid.clientHeight : 0);
      return shown;
    },
    set: (value) => setRemoteListHeight(value < 40 ? 0 : Math.round(Math.min(listRoom, value))),
    onTap: () => setRemoteListHeight(remoteListHeight() > 0 ? 0 : 220),
  });

  // subir videos o imágenes del celular a los medios de la compu (XHR: fetch no informa el progreso)
  const [uploadStatus, setUploadStatus] = createSignal<string | null>(null);
  const uploadMedia = (files: FileList) => {
    const form = new FormData();
    for (const file of files) form.append('files', file);
    const request = new XMLHttpRequest();
    request.upload.onprogress = (e) => {
      if (e.lengthComputable) setUploadStatus(`Subiendo… ${Math.round((e.loaded / e.total) * 100)}%`);
    };
    request.onerror = () => setUploadStatus('Se cortó la conexión. Probá de nuevo.');
    request.onload = () => {
      if (request.status !== 200) return setUploadStatus('No se pudo subir. Probá de nuevo.');
      const result = JSON.parse(request.responseText) as { accepted: number; rejected: string[] };
      setUploadStatus(
        result.rejected.length
          ? `Subidos: ${result.accepted}. Formato no admitido: ${result.rejected.join(', ')}`
          : `Listo: ${result.accepted === 1 ? 'ya está' : `ya están los ${result.accepted}`} en la compu. Los videos tardan un poco en optimizarse.`,
      );
    };
    request.open('POST', '/api/media/upload');
    setUploadStatus('Subiendo… 0%');
    request.send(form);
  };
  const projectSong = (song: { id: string; title: string }) =>
    projectItem({ id: song.id, kind: 'song', refId: song.id, title: song.title });

  const projectItem = async (item: ServiceItem) => {
    if (item.kind !== 'html' && item.kind !== 'pptx') setPinned(null); // desde acá se eligió otra cosa
    if (item.kind === 'html' && item.refId) {
      await post('projection/deck', { id: item.refId, index: 0 });
      setShowService(false);
    } else if (item.kind === 'pptx' && item.refId) {
      await post('projection/pptx', { hash: item.refId, title: item.title, index: 0 });
    } else if (item.kind === 'song' && item.refId) {
      const response = await fetch(`/api/songs/${item.refId}`);
      if (!response.ok) return;
      const song = (await response.json()) as { id: string; title: string; lyrics: string };
      await post('projection/live', {
        id: song.id,
        title: song.title,
        kind: 'song',
        slides: splitSlides(song.lyrics).map((text) => ({ text })),
      });
    }
  };

  // búsqueda rápida de pasaje sobre la primera versión disponible
  const [versions] = createResource(async () => (await (await fetch('/api/bibles')).json()) as { code: string }[]);
  const [passage, setPassage] = createSignal('');
  const projectPassage = async (event: Event) => {
    event.preventDefault();
    const version = preferredVersion(versions() ?? [])?.code;
    if (!version || passage().trim().length < 3) return;
    const result = (await (await fetch(`/api/bibles/${version}/search?q=${encodeURIComponent(passage().trim())}`)).json()) as {
      target: { book: number; chapter: number; verse: number | null } | null;
      matches: Verse[];
    };
    const target = result.target ?? (result.matches[0] ? { book: result.matches[0].book, chapter: result.matches[0].chapter, verse: result.matches[0].verse } : null);
    if (!target) return;
    setPinned(null);
    const verses = (await (await fetch(`/api/bibles/${version}/books/${target.book}/chapters/${target.chapter}`)).json()) as Verse[];
    const index = target.verse ? Math.max(0, verses.findIndex((v) => v.verse === target.verse)) : 0;
    await post('projection/live', {
      id: `bible:${version}:${target.book}:${target.chapter}`,
      title: `Pasaje ${target.book}:${target.chapter}`,
      kind: 'bible',
      slides: verses.map((verse) => ({ text: verse.text, reference: `${verse.chapter}:${verse.verse} · ${version}` })),
      index,
    });
    setPassage('');
  };

  const listBox = () =>
    wide()
      ? { flex: '1 1 auto', 'min-height': '0', 'overflow-y': 'auto' as const, display: 'block' }
      : {
          flex: `0 1 ${remoteListHeight()}px`,
          'min-height': '0',
          'overflow-y': 'auto' as const,
          display: remoteListHeight() > 0 ? 'block' : 'none',
        };

  // los ajustes de cada botón pisan la base (con {...base, clave} Solid dejaba ganar a la base)
  const button = (extra: Record<string, string>) => Object.assign({}, bigButton, extra);
  const bigButton = {
    flex: '1',
    display: 'flex',
    'align-items': 'center',
    'justify-content': 'center',
    gap: '8px',
    'border-radius': '14px',
    background: '#1E1B18',
    border: '1px solid #38332E',
    color: '#F4F1EC',
    'font-weight': '700',
    cursor: 'pointer',
    'font-family': 'inherit',
  };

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
      <div style={{ display: 'flex', 'align-items': 'center', gap: '10px', height: '56px', padding: '0 16px', 'border-bottom': '1px solid #2B2724', 'flex-shrink': '0' }}>
        <span style={{ 'font-size': '16px', 'font-weight': '600' }}>Remoto</span>
        <Show when={state()?.itemTitle}>
          <div style={{ display: 'flex', 'align-items': 'center', gap: '6px', padding: '5px 10px', 'border-radius': '999px', background: 'rgba(255,106,26,0.12)', border: '1px solid rgba(255,106,26,0.35)' }}>
            <div style={{ width: '7px', height: '7px', 'border-radius': '50%', background: '#FF6A1A' }}></div>
            <span data-remote-pill style={{ 'font-size': '12px', 'font-weight': '600', color: '#FFB98C' }}>
              {state()!.slideIndex + 1}/{state()!.slideCount}
            </span>
          </div>
        </Show>
        <Show when={wide() && view()?.itemTitle}>
          <span data-remote-title style={{ 'font-size': '14px', color: '#A39B90', 'white-space': 'nowrap', overflow: 'hidden', 'text-overflow': 'ellipsis', 'min-width': '0' }}>{view()!.itemTitle}</span>
        </Show>
        <div style={{ flex: '1' }}></div>
        <Show when={moderator()}>
          <button
            data-remote-show-service
            onClick={() => setShowService(!showService())}
            style={{ height: '32px', padding: '0 12px', 'border-radius': '999px', background: showService() ? '#FF6A1A' : '#1E1B18', border: '1px solid #38332E', color: showService() ? '#131110' : '#C9C2B8', 'font-size': '12px', 'font-weight': '700', cursor: 'pointer', 'font-family': 'inherit' }}
          >
            Servicio
          </button>
        </Show>
        <input
          data-remote-size
          title="Tamaño de las miniaturas"
          type="range"
          min="1"
          max="3"
          step="1"
          value={remoteGridSize()}
          onInput={(e) => setRemoteGridSize(Number(e.currentTarget.value))}
          style={{ width: '70px', 'accent-color': '#FF6A1A' }}
        />
        <span style={{ 'font-size': '20px', 'font-weight': '700', 'font-variant-numeric': 'tabular-nums' }}>{now()}</span>
      </div>

      <Show when={offAir()}>
        <div data-remote-offair style={{ padding: '6px 16px', background: '#2B2724', color: '#C9C2B8', 'font-size': '12px', 'font-weight': '700', 'flex-shrink': '0' }}>
          Fuera del aire · tocá una diapositiva o las flechas para volver
        </div>
      </Show>

      <div style={{ display: 'flex', 'flex-direction': wide() ? 'row' : 'column', flex: '1', 'min-height': '0' }}>
      <Show when={!moderator() || showService()}>
      {/* en la notebook: columna lateral; en el celular no agrega nada (display: contents) */}
      <div data-remote-sidebar style={wide() ? { width: '320px', 'flex-shrink': '0', display: 'flex', 'flex-direction': 'column', gap: '12px', padding: '16px 16px 16px 20px', 'border-right': '1px solid #2B2724', 'min-height': '0' } : { display: 'contents' }}>
      {/* se achica si hace falta (teclado abierto, celular chico): la que cede es la lista */}
      <div style={{ display: 'flex', 'flex-direction': 'column', gap: '8px', padding: wide() ? '0' : '12px 16px 0 16px', flex: wide() ? '1 1 auto' : '0 1 auto', 'min-height': '0' }}>
        <div style={{ display: 'flex', gap: '16px', 'flex-shrink': '0' }}>
          <button
            data-remote-tab-service
            onClick={() => setTab('service')}
            style={{ background: 'none', border: 'none', padding: '0', cursor: 'pointer', 'font-family': 'inherit', 'font-size': '12px', 'font-weight': '700', 'letter-spacing': '1.5px', color: tab() === 'service' ? '#FF6A1A' : '#A39B90' }}
          >
            SERVICIO
          </button>
          <button
            data-remote-tab-songs
            onClick={() => setTab('songs')}
            style={{ background: 'none', border: 'none', padding: '0', cursor: 'pointer', 'font-family': 'inherit', 'font-size': '12px', 'font-weight': '700', 'letter-spacing': '1.5px', color: tab() === 'songs' ? '#FF6A1A' : '#A39B90' }}
          >
            CANCIONES
          </button>
          <button
            data-remote-tab-media
            onClick={() => setTab('media')}
            style={{ background: 'none', border: 'none', padding: '0', cursor: 'pointer', 'font-family': 'inherit', 'font-size': '12px', 'font-weight': '700', 'letter-spacing': '1.5px', color: tab() === 'media' ? '#FF6A1A' : '#A39B90' }}
          >
            FONDOS
          </button>
        </div>
        <Show when={tab() === 'media'}>
          <label
            style={{ display: 'flex', 'align-items': 'center', 'justify-content': 'center', height: '44px', 'flex-shrink': '0', 'border-radius': '10px', background: '#1E1B18', border: '1px dashed #4A443D', color: '#F4F1EC', 'font-size': '15px', 'font-weight': '700', cursor: 'pointer' }}
          >
            Subir video o imagen
            <input
              data-remote-upload-input
              type="file"
              multiple
              accept="video/*,image/*"
              style={{ display: 'none' }}
              onChange={(e) => {
                if (e.currentTarget.files?.length) uploadMedia(e.currentTarget.files);
                e.currentTarget.value = '';
              }}
            />
          </label>
          <span data-remote-upload-status style={{ 'font-size': '13px', color: '#A39B90', 'min-height': '18px', 'flex-shrink': '0' }}>
            {uploadStatus() ?? 'Tocá un video o imagen para ponerlo de fondo; tocalo de nuevo para sacarlo.'}
          </span>
          <div ref={list} data-remote-list style={listBox()}>
            <div style={{ display: 'grid', 'grid-template-columns': 'repeat(3, minmax(0, 1fr))', gap: '8px' }}>
              <For each={backgrounds() ?? []}>
                {(media) => (
                  <button
                    data-remote-background
                    title={media.originalName}
                    onClick={() => void post('projection/background', { mediaId: backgroundInUse(media) ? null : media.id })}
                    style={{
                      position: 'relative',
                      'aspect-ratio': '16/9',
                      padding: '0',
                      'border-radius': '9px',
                      overflow: 'hidden',
                      border: backgroundInUse(media) ? '2px solid #FF6A1A' : '1px solid #2B2724',
                      background: '#1B1917',
                      cursor: 'pointer',
                    }}
                  >
                    <img
                      src={media.kind === 'image' ? `/media/${media.file}` : `/media/${media.hash}.jpg`}
                      alt={media.originalName}
                      style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': 'cover' }}
                    />
                    <Show when={backgroundInUse(media)}>
                      <span data-remote-background-on style={{ position: 'absolute', top: '4px', right: '4px', padding: '2px 6px', 'border-radius': '999px', background: '#FF6A1A', color: '#131110', 'font-size': '9px', 'font-weight': '800' }}>
                        EN USO
                      </span>
                    </Show>
                    <span style={{ position: 'absolute', bottom: '3px', left: '5px', right: '5px', 'font-size': '10px', 'font-weight': '600', color: '#FFFFFF', 'text-shadow': '0 1px 4px rgba(0,0,0,0.9)', overflow: 'hidden', 'text-overflow': 'ellipsis', 'white-space': 'nowrap', 'text-align': 'left' }}>
                      {media.kind === 'video' ? '▶ ' : ''}{media.originalName}
                    </span>
                  </button>
                )}
              </For>
            </div>
          </div>
        </Show>
        <Show when={tab() === 'service'}>
        <div data-remote-service-list style={wide() ? { display: 'flex', 'flex-direction': 'column', gap: '6px', 'overflow-y': 'auto', flex: '1', 'min-height': '0' } : { display: 'flex', gap: '8px', 'overflow-x': 'auto', 'padding-bottom': '4px', 'flex-shrink': '0' }}>
          <For each={service() ?? []}>
            {(item) => {
              const live = () =>
                state()?.itemId === item.refId || state()?.itemId === `pptx:${item.refId}` || state()?.itemId === `deck:${item.refId}`;
              return (
                <button
                  data-remote-chip
                  onClick={() => void projectItem(item)}
                  style={{
                    display: 'flex',
                    'align-items': 'center',
                    gap: '7px',
                    height: '44px',
                    padding: '0 14px',
                    'border-radius': wide() ? '10px' : '999px',
                    background: live() ? 'rgba(255,106,26,0.15)' : '#1E1B18',
                    border: live() ? '1px solid rgba(255,106,26,0.45)' : '1px solid #38332E',
                    color: live() ? '#FFB98C' : '#C9C2B8',
                    'font-size': '14px',
                    'font-weight': live() ? '700' : '600',
                    'white-space': 'nowrap',
                    overflow: 'hidden',
                    'text-overflow': 'ellipsis',
                    'flex-shrink': '0',
                    'text-align': 'left',
                    cursor: 'pointer',
                    'font-family': 'inherit',
                  }}
                >
                  {item.title}
                </button>
              );
            }}
          </For>
        </div>
        </Show>
        <Show when={tab() === 'songs'}>
          <div style={{ display: 'flex', gap: '8px', 'flex-shrink': '0' }}>
            <input
              data-remote-song-search
              placeholder="Buscar canción…"
              value={songQuery()}
              onInput={(e) => setSongQuery(e.currentTarget.value)}
              style={{ flex: '1', 'min-width': '0', 'box-sizing': 'border-box', height: '44px', background: '#1E1B18', border: '1px solid #38332E', 'border-radius': '10px', color: '#F4F1EC', 'font-size': '14px', padding: '0 14px', 'font-family': 'inherit' }}
            />
            <button
              data-remote-new-song
              onClick={() => setNewSong(true)}
              style={{ height: '44px', padding: '0 14px', 'flex-shrink': '0', background: '#FF6A1A', border: 'none', 'border-radius': '10px', color: '#131110', 'font-size': '14px', 'font-weight': '700', cursor: 'pointer', 'font-family': 'inherit' }}
            >
              + Letra
            </button>
          </div>
          <div ref={list} data-remote-list style={listBox()}>
          <div style={{ display: 'flex', 'flex-direction': 'column', gap: '4px' }}>
            <For each={songResults() ?? []}>
              {(song) => {
                const live = () => state()?.itemId === song.id;
                return (
                  <button
                    data-remote-song
                    onClick={() => void projectSong(song)}
                    style={{
                      display: 'flex',
                      'align-items': 'center',
                      'min-height': '44px',
                      padding: '0 14px',
                      'border-radius': '10px',
                      background: live() ? 'rgba(255,106,26,0.15)' : '#1E1B18',
                      border: live() ? '1px solid rgba(255,106,26,0.45)' : '1px solid #38332E',
                      color: live() ? '#FFB98C' : '#F4F1EC',
                      'font-size': '15px',
                      'font-weight': live() ? '700' : '500',
                      'text-align': 'left',
                      cursor: 'pointer',
                      'font-family': 'inherit',
                    }}
                  >
                    {song.title}
                  </button>
                );
              }}
            </For>
          </div>
          </div>
        </Show>
        <Show when={tab() !== 'service' && !wide()}>
          <div
            data-remote-list-handle
            title="Arrastrá para agrandar, achicar u ocultar; un toque oculta o muestra"
            {...listDrag}
            style={{ position: 'relative', height: '26px', margin: '0 -16px', 'flex-shrink': '0', display: 'flex', 'align-items': 'center', 'justify-content': 'center', cursor: 'ns-resize', 'touch-action': 'none' }}
          >
            <div style={{ position: 'absolute', left: '0', right: '0', top: '11.5px', height: '3px', background: '#FF6A1A' }}></div>
            <div style={{ position: 'relative', width: '60px', height: '16px', 'border-radius': '8px', background: '#FF6A1A', color: '#131110', 'font-size': '10px', 'line-height': '16px', 'text-align': 'center', 'font-weight': '800' }}>
              {remoteListHeight() > 0 ? '▲' : '▼'}
            </div>
          </div>
        </Show>
      </div>

      <form onSubmit={(e) => void projectPassage(e)} style={{ padding: wide() ? '0' : '10px 16px 0 16px', 'flex-shrink': '0' }}>
        <input
          data-remote-passage
          placeholder="Buscar pasaje… (ej: Juan 3:16)"
          value={passage()}
          onInput={(e) => setPassage(e.currentTarget.value)}
          style={{ width: '100%', 'box-sizing': 'border-box', height: '44px', background: '#1E1B18', border: '1px solid #38332E', 'border-radius': '10px', color: '#F4F1EC', 'font-size': '14px', padding: '0 14px', 'font-family': 'inherit' }}
        />
      </form>
      </div>
      </Show>

      <Show when={!moderator()} fallback={<ModeratorView view={view()!} live={!offAir()} wide={wide()} onPick={pick} />}>
      <div ref={slidesGrid} data-remote-slides style={{ display: 'grid', 'grid-template-columns': `repeat(${remoteGridColumns() + (wide() ? 2 : 0)}, minmax(0, 1fr))`, 'grid-auto-rows': 'max-content', gap: wide() ? '12px' : '10px', padding: wide() ? '16px 20px' : '12px 16px', 'overflow-y': 'auto', flex: '1', 'min-height': '0', 'align-content': 'start' }}>
        <Index each={view()?.slides ?? []}>
          {(slide, index) => {
            // fuera del aire la actual se marca en gris: se ve dónde quedó, pero no está en vivo
            const live = () => !offAir() && view()?.slideIndex === index;
            return (
              <div
                data-remote-slide
                onClick={() => pick(index)}
                style={{
                  position: 'relative',
                  'aspect-ratio': '16/9',
                  background: live() ? '#26201A' : '#1E1B18',
                  border: live() ? '2px solid #FF6A1A' : offAir() && view()?.slideIndex === index ? '2px solid #A39B90' : '1px solid #2B2724',
                  'border-radius': '10px',
                  overflow: 'hidden',
                  cursor: 'pointer',
                  display: 'flex',
                  'align-items': 'center',
                  'justify-content': 'center',
                  padding: '8px',
                }}
              >
                <Show when={slide().image} fallback={<p style={{ margin: '0', 'font-size': '12px', 'line-height': '1.4', 'font-weight': '500', 'text-align': 'center', 'white-space': 'pre-line', overflow: 'hidden', 'text-transform': (view()?.display.uppercase ?? false) && view()?.itemKind === 'song' ? 'uppercase' : 'none' }}>{view()?.itemKind === 'song' ? stripRich(slide().text) : slide().text}</p>}>
                  <img src={slide().image!} alt="" style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': 'contain' }} />
                </Show>
                <span style={{ position: 'absolute', top: '4px', left: '8px', 'font-size': '11px', 'font-weight': '600', color: live() ? '#FF6A1A' : '#6E675E' }}>{index + 1}</span>
              </div>
            );
          }}
        </Index>
      </div>
      </Show>
      </div>

      {/* Una sola fila y compacta: deja más alto para el contenido. En la notebook, a la derecha
          (con lo que falta de la predicación a la izquierda) y con nombre en cada botón. */}
      <div style={{ display: 'flex', 'align-items': 'center', gap: wide() ? '16px' : '8px', padding: wide() ? '10px 20px 14px' : '8px 12px 14px 12px', 'border-top': '1px solid #2B2724', 'flex-shrink': '0' }}>
        <Show when={wide()}>
          <Show when={moderator()} fallback={<div style={{ flex: '1' }}></div>}>
            <DeckProgress view={view()!} live={!offAir()} onPick={pick} />
          </Show>
        </Show>
        <div style={{ display: 'flex', gap: '8px', flex: wide() ? '0 1 560px' : '1', 'min-width': '0' }}>
        <button data-remote-black title="Pantalla negra" aria-label="Pantalla negra" onClick={() => void post('projection/black', { on: !state()?.black })} style={button({ flex: '0.7', height: '52px', 'font-size': '20px', ...(state()?.black ? { background: '#FF6A1A', border: '1px solid #FF6A1A', color: '#131110' } : {}) })}>
          {/* Círculo con diagonal: "prohibido / apagado". */}
          <svg width="26" height="26" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round"><circle cx="12" cy="12" r="9.5" /><line x1="5.3" y1="5.3" x2="18.7" y2="18.7" /></svg>
          <Show when={wide()}><span style={{ 'font-size': '14px' }}>Negro</span></Show>
        </button>
        <button data-remote-clear title="Limpiar" aria-label="Limpiar" onClick={() => void post('projection/clear', { on: !state()?.clear })} style={button({ flex: '0.7', height: '52px', 'font-size': '20px', 'font-weight': '800', ...(state()?.clear ? { background: '#FF6A1A', border: '1px solid #FF6A1A', color: '#131110' } : {}) })}>
          {/* Escoba: mango diagonal + cerdas. */}
          <svg width="26" height="26" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><line x1="20" y1="3" x2="11.5" y2="11.5" /><path d="M9 10.5l4.5 4.5-2.5 6.5c-2.5-.5-5.5-2-7.5-4.5s-2-4-1.5-4.5z" /><line x1="6" y1="17.5" x2="8.5" y2="15" /><line x1="8.7" y1="19.6" x2="10.6" y2="17.3" /></svg>
          <Show when={wide()}><span style={{ 'font-size': '14px', 'font-weight': '700' }}>Limpiar</span></Show>
        </button>
        <button data-remote-prev title="Anterior" aria-label="Anterior" onClick={() => step(-1)} style={button({ height: '52px', 'font-size': '30px' })}>
          ‹<Show when={wide()}><span style={{ 'font-size': '15px' }}>Anterior</span></Show>
        </button>
        <button data-remote-next title="Siguiente" aria-label="Siguiente" onClick={() => step(1)} style={button({ flex: '1.4', height: '52px', 'font-size': '30px', background: '#FF6A1A', border: '1px solid #FF6A1A', color: '#131110', 'font-weight': '800' })}>
          <Show when={wide()}><span style={{ 'font-size': '15px' }}>Siguiente</span></Show>›
        </button>
        </div>
      </div>

      <Show when={newSong()}>
        <SongEditor onClose={() => setNewSong(false)} />
      </Show>
    </div>
  );
}
