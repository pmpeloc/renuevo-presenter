import { For, Show, createEffect, createResource, createSignal, onCleanup, untrack } from 'solid-js';
import { BibleTab } from './BibleTab';
import { ImportPanel } from './ImportPanel';
import { MediaPanel } from './MediaPanel';
import { DeckFrame } from './DeckFrame';
import { DeckTab } from './DeckTab';
import { DeliveryNotices } from './DeliveryNotices';
import { PptxTab } from './PptxTab';
import { uploadDeck } from './lib/deck';
import type { DeliveriesState } from './lib/deliveries';
import { ConflictsPanel } from './ConflictsPanel';
import { SettingsPanel } from './SettingsPanel';
import { shortcutsPanelOpen } from './ShortcutsPanel';
import { SlideView } from './SlideView';
import { SongEditor } from './SongEditor';
import { StageText, stagePlain } from './StageOutput';
import { post } from './lib/api';
import { formatClock } from './lib/clock';
import { mediaFit } from './lib/fit';
import { formatVideoRate, loopRestartDue, nextVideoRate, videoDrift } from './lib/loop';
import { dragHandle } from './lib/drag';
import {
  animatedPreview,
  bibleGridSize,
  gridColumns,
  gridSize,
  htmlGroupOpen,
  leftList,
  leftWidth,
  pptxGroupOpen,
  setHtmlGroupOpen,
  setPptxGroupOpen,
  rightWidth,
  serviceOpen,
  setBibleGridSize,
  setGridSize,
  setLeftList,
  setLeftWidth,
  setRightWidth,
  setServiceOpen,
  setStageCollapsed,
  stageCollapsed,
} from './lib/prefs';
import { ServiceDrawer, type ServiceItem } from './ServiceWindow';
import { BOX_COLORS, MEDIA_TRANSITIONS, TEXT_TRANSITIONS } from './lib/look';
import { actionFor, comboOf, shortcuts, type ShortcutAction } from './lib/shortcuts';
import { splitSlides } from './lib/slides';
import { autoFitZoom } from './lib/zoom';
import {
  catalogMediaRev,
  catalogServiceRev,
  catalogSongsRev,
  currentSyncStatus,
  fetchSyncStatus,
  lastChangedSongId,
  presentationShown,
  projectionState,
  videoPosition,
  type DisplaySettings,
} from './lib/state';

const formatTime = (seconds: number) =>
  `${Math.floor(seconds / 60)}:${String(Math.floor(seconds % 60)).padStart(2, '0')}`;

interface SongSummary {
  id: string;
  title: string;
}

// Una presentación guardada en esta compu: PowerPoint (pptx) o HTML (deck)
interface Presentation {
  kind: 'pptx' | 'html';
  id: string;
  title: string;
  count: number;
}

interface SongRecord {
  id: string;
  title: string;
  lyrics: string;
  updatedAt: string;
}

const button = {
  background: '#1E1B18',
  border: '1px solid #38332E',
  'border-radius': '10px',
  color: '#F4F1EC',
  'font-size': '15px',
  'font-weight': '600',
  height: '44px',
  padding: '0 18px',
  cursor: 'pointer',
  'font-family': 'inherit',
  'white-space': 'nowrap',
  'flex-shrink': '0',
};
// con {...button, clave} el compilador de Solid fija la clave en el template y el spread la pisa
const buttonWith = (extra: Record<string, string>) => ({ ...button, ...extra });
const activeButton ={ ...button, background: '#FF6A1A', border: '1px solid #FF6A1A', color: '#131110' };
const sectionLabel = { 'font-size': '13px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#A39B90' };

export function Operator() {
  const state = projectionState;
  const [now, setNow] = createSignal(formatClock(new Date()));
  const timer = setInterval(() => setNow(formatClock(new Date())), 1000);
  // igual que la salida: un fondo vertical se ve entero, no recortado
  const [previewFit, setPreviewFit] = createSignal<'contain' | 'cover'>('cover');
  // La vista previa muestra el fondo en movimiento con la copia chica del video (180p, la
  // arma el host): es liviana aun en una compu lenta, y se puede apagar en Ajustes. Si
  // todavía no existe (video viejo, recién elegido) se ve la miniatura fija hasta que esté.
  let previewVideo: HTMLVideoElement | undefined;
  const [previewMissing, setPreviewMissing] = createSignal<string | null>(null);
  const previewVideoUrl = () => {
    const s = state();
    return animatedPreview() && s?.backgroundKind === 'video' && s.backgroundUrl && previewMissing() !== s.backgroundUrl
      ? s.backgroundUrl.replace(/\.mp4$/, '.preview.mp4')
      : null;
  };
  createEffect(() => {
    void catalogMediaRev(); // el host avisa cuando termina de armar una copia: probar de nuevo
    setPreviewMissing(null);
  });
  // va a la par de la salida real, que informa por dónde va el video dos veces por segundo
  createEffect(() => {
    const position = videoPosition();
    if (position && previewVideo?.isConnected && videoDrift(previewVideo.currentTime, position.time, previewVideo.duration, display()?.videoLoop ?? true) > 0.6) {
      previewVideo.currentTime = position.time;
    }
  });
  // la vista previa sigue la pausa y la velocidad de la salida, y corta el loop 1 s antes igual que ella
  const previewPaused = () => display()?.videoPaused ?? false;
  const previewRate = () => display()?.videoRate ?? 1;
  const followPreview = (video: HTMLVideoElement) => {
    previewVideo = video;
    video.playbackRate = previewRate();
    const frame = () => {
      if (loopRestartDue(video.currentTime, video.duration, display()?.videoLoop ?? true)) video.currentTime = 0;
      video.requestVideoFrameCallback(frame);
    };
    video.requestVideoFrameCallback(frame);
  };
  createEffect(() => {
    const rate = previewRate();
    if (previewVideo?.isConnected) previewVideo.playbackRate = rate;
  });
  createEffect(() => {
    const paused = previewPaused();
    if (!previewVideo?.isConnected) return;
    if (paused) previewVideo.pause();
    else void previewVideo.play().catch(() => {});
  });
  // el escenario y su miniatura muestran la letra sin marcas de formato
  const stageText = (text: string | null | undefined) => stagePlain(state()?.itemKind, text);
  const stageUppercase = () => (state()?.display.uppercase ?? false) && state()?.itemKind === 'song';

  // --- datos ---
  const [query, setQuery] = createSignal('');
  const [results, { refetch: refetchResults }] = createResource(
    () => query(),
    async (q) => (await (await fetch(`/api/songs?query=${encodeURIComponent(q)}`)).json()) as SongSummary[],
  );
  const [service, { refetch: refetchService }] = createResource(
    async () => (await (await fetch('/api/service')).json()) as ServiceItem[],
  );
  const [selectedId, setSelectedId] = createSignal<string | null>(null);
  const [loadedSong, { refetch: refetchSelected }] = createResource(
    () => selectedId(),
    async (id) => (await fetchSongOrNull(id)) ?? undefined,
  );
  // sin canción elegida (se borró la que estaba abierta) el recurso conserva la última: no mostrarla
  const selectedSong = () => (selectedId() ? loadedSong() : undefined);
  createEffect(() => {
    void catalogServiceRev();
    void refetchService();
  });
  createEffect(() => {
    void catalogSongsRev();
    void refetchResults();
    if (selectedId()) void refetchSelected();
  });

  // --- proyección ---
  const isLiveSelected = () => selectedId() !== null && selectedId() === state()?.itemId;
  const gridSlides = () =>
    isLiveSelected() ? (state()?.slides.map((s) => s.text) ?? []) : splitSlides(selectedSong()?.lyrics ?? '');

  const projectSlide = (index: number) => {
    if (isLiveSelected()) {
      void post('projection/goto', { index });
      return;
    }
    const song = selectedSong();
    if (!song) return;
    void post('projection/live', {
      id: song.id,
      title: song.title,
      kind: 'song',
      slides: splitSlides(song.lyrics).map((text) => ({ text })),
      index,
    });
  };

  // Edición en vivo (pedido del dueño, 2026-11-17): al guardar cambios en la canción que se
  // está proyectando —desde acá, el celular o el editor LAN— la proyección toma la letra
  // nueva sola, en la misma diapositiva. Antes había que tocar "Actualizar" o reabrirla.
  const updateLive = async () => {
    const live = state();
    if (!live?.itemId) return;
    const song = await fetchSongOrNull(live.itemId);
    if (!song) return; // la borraron: lo proyectado queda como está
    await post('projection/live', {
      id: song.id,
      title: song.title,
      kind: 'song',
      slides: splitSlides(song.lyrics).map((text) => ({ text })),
      // No es una proyección nueva: "Limpiar" queda como estaba y la diapositiva la decide
      // el host con lo que hay en pantalla en ese instante (acá ya podría estar viejo).
      refresh: true,
    });
  };
  // solo un evento de canciones (no un cambio del vivo) dispara la actualización, una vez
  createEffect(() => {
    void catalogSongsRev();
    const changed = untrack(lastChangedSongId);
    if (changed && changed === untrack(() => state()?.itemId)) void updateLive();
  });

  // --- teclado ---
  // atajos modificables (ventana "Atajos"); las flechas y el espacio quedan fijos
  const runShortcut: Record<ShortcutAction, () => void> = {
    tabSongs: () => setTab('songs'),
    tabPptx: () => setTab('pptx'),
    tabBible: () => setTab('bible'),
    clear: () => void post('projection/clear', { on: !state()?.clear }),
    background: () => void post('projection/background/toggle'), // saca el fondo y lo vuelve a poner
    black: () => void post('projection/black', { on: !state()?.black }),
    outputs: () => void post('projection/outputs', { on: !(state()?.outputsOn ?? true) }),
    next: () => void post('projection/next'),
    prev: () => void post('projection/prev'),
  };
  const onKey = (event: KeyboardEvent) => {
    if (shortcutsPanelOpen()) return; // la ventana de atajos (dentro de Ajustes) está eligiendo teclas
    // Con el editor abierto el teclado es para escribir: si el cursor no estaba en la letra, el
    // espacio y las flechas pasaban de diapositiva (y los números cambiaban de pestaña) por detrás.
    if (editor()) return;
    const target = event.target as HTMLElement;
    // Solo los cuadros donde se escribe se quedan con las teclas. Un control deslizante, una
    // casilla o un selector de color conservan el foco después de usarlos con el mouse, y eso
    // dejaba el teclado "muerto" (ni flechas ni atajos) hasta hacer clic en otro lado.
    const typing =
      target.tagName === 'TEXTAREA' ||
      (target.tagName === 'INPUT' && !['range', 'checkbox', 'color', 'file'].includes((target as HTMLInputElement).type));
    if (typing) return;
    if (event.key === 'ArrowRight' || event.key === 'ArrowDown' || event.key === ' ') {
      event.preventDefault();
      void post('projection/next');
    }
    if (event.key === 'ArrowLeft' || event.key === 'ArrowUp') {
      event.preventDefault();
      void post('projection/prev');
    }
    // mantener apretada una tecla no repite el atajo (prendería y apagaría sin parar)
    if (event.repeat || target.tagName === 'SELECT') return;
    const action = actionFor(shortcuts(), comboOf(event));
    if (action) {
      event.preventDefault(); // F5 no recarga, F3 no abre "buscar", etc.
      runShortcut[action]();
    }
  };
  window.addEventListener('keydown', onKey);
  // la pantalla se achica sola en compus chicas (netbook 1366x768) para que entre todo
  const stopZoom = autoFitZoom();
  onCleanup(() => {
    clearInterval(timer);
    window.removeEventListener('keydown', onKey);
    stopZoom();
  });

  // --- servicio (ventana flotante): elegir un ítem lo abre en su pestaña ---
  const pickServiceItem = (item: ServiceItem) => {
    if (item.kind === 'song' && item.refId) {
      setSelectedId(item.refId);
      setTab('songs');
    } else if ((item.kind === 'pptx' || item.kind === 'html') && item.refId) {
      setSelectedPptx({ hash: item.refId, title: item.title, kind: item.kind });
      setTab('pptx');
    }
  };

  // --- editor e importación ---
  const [editor, setEditor] = createSignal<{ songId?: string } | null>(null);
  const [importOpen, setImportOpen] = createSignal(false);
  const [settingsOpen, setSettingsOpen] = createSignal(false);
  const [conflictsOpen, setConflictsOpen] = createSignal(false);
  void fetchSyncStatus();
  const syncLabel = () => {
    const status = currentSyncStatus();
    if (!status) return null;
    void now(); // re-evaluar "hace X min" con el reloj
    if (status.serverMissing)
      return `Supabase está pausado: entrá a supabase.com y tocá Restore project. Mientras tanto todo queda en esta compu (${status.pending} pendientes).`;
    if (status.offline) return `Sin conexión · ${status.pending} pendientes`;
    if (!status.lastSync) return 'Sincronizando…';
    const minutes = Math.max(0, Math.round((Date.now() - Date.parse(status.lastSync)) / 60000));
    const ago = minutes === 0 ? 'recién' : `hace ${minutes} min`;
    return status.pending > 0 ? `Sincronizando · ${status.pending} pendientes` : `Sincronizado · ${ago}`;
  };

  // versión corta para la barra de arriba; el detalle completo queda en el tooltip
  const syncShort = () => {
    const status = currentSyncStatus();
    if (!status) return '';
    const pending = status.pending > 0 ? ` · ${status.pending}` : '';
    if (status.serverMissing) return `Supabase pausado${pending}`;
    if (status.offline) return `Sin conexión${pending}`;
    return status.pending > 0 || !status.lastSync ? `Sincronizando${pending}` : 'Sincronizado';
  };

  // --- pptx ---
  const [selectedPptx, setSelectedPptx] = createSignal<{ hash: string; title: string; kind: string } | null>(null);
  let pptxInput!: HTMLInputElement;
  let deckInput!: HTMLInputElement;
  // Diapositivas: todo lo guardado en esta compu, esté o no en el servicio de hoy
  const [presentations, { refetch: refetchPresentations }] = createResource(async () => {
    const load = async (url: string, kind: Presentation['kind']): Promise<Presentation[]> => {
      try {
        const response = await fetch(url);
        if (!response.ok) return [];
        const list = (await response.json()) as { id?: string; hash?: string; title: string; count: number }[];
        return list.map((p) => ({ kind, id: (p.hash ?? p.id)!, title: p.title, count: p.count }));
      } catch {
        return []; // sin PowerPoint instalado esa lista no existe
      }
    };
    return [...(await load('/api/pptx', 'pptx')), ...(await load('/api/decks', 'html'))];
  });
  createEffect(() => {
    void catalogServiceRev(); // lo que se sube (acá o desde otra ventana) entra al servicio: refrescar
    void refetchPresentations();
  });
  // Llegó una versión corregida de la presentación que está abierta y la vieja ya se borró: se abre la nueva.
  // Mientras la vieja siga guardada (está al aire) no se cambia nada.
  const [replaced, setReplaced] = createSignal<DeliveriesState['replaced']>({});
  createEffect(() => {
    const open = selectedPptx();
    const next = open && replaced()[open.hash];
    if (!next || !presentations() || presentations()!.some((p) => p.id === open.hash)) return;
    setSelectedPptx({ hash: next.refId, title: next.title, kind: next.kind });
  });
  const uploadPptx = async (file: File) => {
    const form = new FormData();
    form.append('files', file);
    const response = await fetch('/api/pptx/upload', { method: 'POST', body: form });
    if (!response.ok) return void window.alert('No se pudo abrir ese PowerPoint.');
    const { hash } = (await response.json()) as { hash: string };
    void refetchPresentations();
    setSelectedPptx({ hash, title: file.name, kind: 'pptx' });
    setTab('pptx');
  };

  const [tab, setTab] = createSignal<'songs' | 'bible' | 'pptx'>('songs');
  const display = () => state()?.display;
  const setDisplay = (patch: Partial<DisplaySettings>) => void post('projection/display', { ...display()!, ...patch });

  // --- bordeado y transiciones: un solo botón sobre la vista previa abre todas sus opciones
  // (pedido del dueño, 2026-12-17; antes eran tres botones) ---
  const [look, setLook] = createSignal(false);
  const boxColor = () => (display()?.boxColor ?? '#000000').toUpperCase();
  const lookInUse = () => !!display() && (display()!.blackBox || !!display()!.textTransition || !!display()!.mediaTransition);
  const lookButton = () => ({
    ...button,
    height: '34px',
    padding: '0 12px',
    'font-size': '13px',
    color: lookInUse() ? '#FF6A1A' : '#F4F1EC',
    border: look() ? '1px solid #FF6A1A' : '1px solid #38332E',
  });
  const lookGroupLabel = { 'flex-basis': '100%', 'font-size': '11px', 'font-weight': '700', 'letter-spacing': '1.2px', color: '#A39B90', 'margin-top': '2px' } as const;
  const lookPanel = { display: 'flex', 'flex-wrap': 'wrap', 'align-items': 'center', gap: '6px', padding: '8px', margin: '0 0 4px 0', 'border-radius': '10px', background: '#1B1917', border: '1px solid #2B2724' } as const;
  const optionButton = (active: boolean) => ({
    height: '30px',
    padding: '0 10px',
    'border-radius': '8px',
    border: active ? '1px solid #FF6A1A' : '1px solid #38332E',
    background: active ? '#FF6A1A' : '#131110',
    color: active ? '#131110' : '#C9C2B8',
    'font-size': '12px',
    'font-weight': '700',
    cursor: 'pointer',
    'font-family': 'inherit',
  });

  // --- columnas que se estiran arrastrando sus bordes (como el panel de medios) ---
  const clamp = (value: number, min: number, max: number) => Math.round(Math.max(min, Math.min(max, value)));
  const leftResize = dragHandle({ axis: 'x', get: leftWidth, set: (v) => setLeftWidth(clamp(v, 240, 620)) });
  const rightResize = dragHandle({ axis: 'x', sign: -1, get: rightWidth, set: (v) => setRightWidth(clamp(v, 280, 760)) });
  // estilos armados acá y no en el JSX: Solid aplica los spread de `style` después de las propiedades fijas
  const listToggle = (active: boolean) => ({
    flex: '1',
    height: '38px',
    border: 'none',
    background: active ? 'rgba(255,106,26,0.2)' : 'transparent',
    color: active ? '#FF6A1A' : '#A39B90',
    'font-size': '14px',
    'font-weight': '700',
    cursor: 'pointer',
    'font-family': 'inherit',
  });
  const smallButton = { ...button, height: '40px', padding: '0 10px', 'font-size': '13px', 'flex-shrink': '0' };
  const smallButtonMuted = { ...smallButton, color: '#A39B90' };
  const addButton = { ...button, flex: '1', height: '38px', padding: '0 8px', border: '1px solid #FF6A1A', background: '#FF6A1A', color: '#131110', 'font-size': '13px' };
  // grupos POWERPOINT / HTML contraíbles, como las secciones de Ajustes (se recuerda por compu)
  const groupOpen = (kind: 'pptx' | 'html') => (kind === 'pptx' ? pptxGroupOpen() : htmlGroupOpen()) === 1;
  const toggleGroup = (kind: 'pptx' | 'html') =>
    kind === 'pptx' ? setPptxGroupOpen(pptxGroupOpen() ? 0 : 1) : setHtmlGroupOpen(htmlGroupOpen() ? 0 : 1);
  const serviceBase = { ...button, height: '38px', margin: '12px 10px 0 10px', 'font-size': '14px', 'font-weight': '700' };
  const serviceActive = { ...serviceBase, background: '#FF6A1A', border: '1px solid #FF6A1A', color: '#131110' };
  const serviceButton = () => (serviceOpen() ? serviceActive : serviceBase);

  // borrar una canción o una presentación guardada: dos clics (el primero pregunta), como en los medios
  const [confirmDelete, setConfirmDelete] = createSignal<string | null>(null);
  const confirmed = (id: string) => {
    if (confirmDelete() === id) {
      setConfirmDelete(null);
      return true;
    }
    setConfirmDelete(id);
    setTimeout(() => confirmDelete() === id && setConfirmDelete(null), 3000);
    return false;
  };
  // Igual que "Eliminar" del editor: si está en vivo, lo proyectado queda como está.
  const deleteSong = async (id: string) => {
    if (!confirmed(id)) return;
    await fetch(`/api/songs/${id}`, { method: 'DELETE' });
    if (selectedId() === id) setSelectedId(null);
  };
  const deletePresentation = async (item: Presentation) => {
    if (!confirmed(item.id)) return;
    const response = await fetch(item.kind === 'pptx' ? `/api/pptx/${item.id}` : `/api/decks/${item.id}`, { method: 'DELETE' });
    if (response.status === 409) return void window.alert('No se puede borrar: se está proyectando o PowerPoint todavía la tiene abierta.');
    if (selectedPptx()?.hash === item.id) setSelectedPptx(null);
    void refetchPresentations();
  };
  const rowButton = { background: 'none', border: 'none', color: '#A39B90', cursor: 'pointer', 'font-size': '18px', 'font-family': 'inherit', 'flex-shrink': '0' };
  const deleteButton = (asking: boolean) =>
    asking ? { ...rowButton, color: '#FF6A1A', 'font-size': '12px', 'font-weight': '700' } : { ...rowButton, 'font-size': '13px', color: '#6E675E' };
  // línea de 1 px con una zona de agarre más ancha encima
  const columnSplitter = { position: 'relative', width: '1px', 'flex-shrink': '0', background: '#2B2724' } as const;
  const columnGrip = { position: 'absolute', top: '0', bottom: '0', left: '-4px', width: '9px', cursor: 'ew-resize', 'z-index': '2', 'touch-action': 'none' } as const;

  return (
    <div
      style={{
        position: 'fixed',
        inset: '0',
        background: '#131110',
        color: '#F4F1EC',
        'font-family': "'Outfit', 'Segoe UI', system-ui, sans-serif",
        display: 'flex',
        'flex-direction': 'column',
      }}
    >
      {/* Barra superior: Ajustes a la izquierda, el nombre al medio (pedido del dueño, 2026-12-17).
          Atajos se abre desde Ajustes y la hora pasó al costado derecho del panel de medios. */}
      <div style={{ display: 'grid', 'grid-template-columns': 'minmax(0, 1fr) auto minmax(0, 1fr)', 'align-items': 'center', gap: '16px', height: '64px', padding: '0 20px', 'border-bottom': '1px solid #2B2724', 'flex-shrink': '0' }}>
        <div style={{ display: 'flex', 'align-items': 'center', gap: '12px', 'min-width': '0' }}>
        <button data-settings-btn style={buttonWith({ color: '#A39B90' })} onClick={() => setSettingsOpen(true)}>
          Ajustes
        </button>
        <Show when={state()?.itemTitle}>
          <div style={{ display: 'flex', 'align-items': 'center', gap: '8px', padding: '8px 14px', 'border-radius': '999px', background: 'rgba(255,106,26,0.12)', border: '1px solid rgba(255,106,26,0.35)', 'min-width': '0' }}>
            <div style={{ width: '9px', height: '9px', 'border-radius': '50%', background: '#FF6A1A', 'flex-shrink': '0' }}></div>
            <span data-live-pill style={{ 'font-size': '14px', 'font-weight': '600', color: '#FFB98C', overflow: 'hidden', 'text-overflow': 'ellipsis', 'white-space': 'nowrap' }}>
              EN VIVO · {state()!.itemTitle} · {state()!.slideIndex + 1}/{state()!.slideCount}
            </span>
          </div>
        </Show>
        </div>
        <span data-app-name style={{ 'font-size': '17px', 'font-weight': '600', 'white-space': 'nowrap' }}>Renuevo Presenter</span>
        <div style={{ display: 'flex', 'align-items': 'center', 'justify-content': 'flex-end', gap: '16px', 'min-width': '0' }}>
        <Show when={syncLabel()}>
          <div data-sync title={syncLabel()!} style={{ display: 'flex', 'align-items': 'center', gap: '7px', 'flex-shrink': '0' }}>
            <div style={{ width: '8px', height: '8px', 'border-radius': '50%', 'flex-shrink': '0', background: currentSyncStatus()!.serverMissing ? '#E5484D' : currentSyncStatus()!.offline ? '#8A8279' : '#6FBF73' }}></div>
            <span data-sync-label style={{ 'font-size': '12px', color: currentSyncStatus()!.serverMissing ? '#E5484D' : '#A39B90', 'white-space': 'nowrap' }}>{syncShort()}</span>
            <Show when={(currentSyncStatus()?.conflicts ?? 0) > 0}>
              <button data-conflicts-btn onClick={() => setConflictsOpen(true)} style={{ background: 'rgba(255,106,26,0.15)', border: '1px solid rgba(255,106,26,0.45)', 'border-radius': '999px', color: '#FFB98C', 'font-size': '12px', 'font-weight': '700', padding: '4px 10px', cursor: 'pointer', 'font-family': 'inherit', 'white-space': 'nowrap' }}>
                {currentSyncStatus()!.conflicts} conflicto{currentSyncStatus()!.conflicts > 1 ? 's' : ''}
              </button>
            </Show>
          </div>
        </Show>
        <button data-black-btn style={state()?.black ? activeButton : button} onClick={() => void post('projection/black', { on: !state()?.black })}>
          Pantalla negra
        </button>
        <button data-clear-btn style={state()?.clear ? activeButton : button} onClick={() => void post('projection/clear', { on: !state()?.clear })}>
          Limpiar
        </button>
        <button
          data-outputs-btn
          title="Corta o restablece las salidas de proyección (pública y escenario)"
          style={(state()?.outputsOn ?? true) ? activeButton : { ...button, color: '#8A8279', border: '1px solid #4A443D' }}
          onClick={() => void post('projection/outputs', { on: !(state()?.outputsOn ?? true) })}
        >
          EN VIVO
        </button>
        </div>
      </div>

      {/* Tres columnas */}
      <div style={{ flex: '1', display: 'flex', 'min-height': '0' }}>
        {/* Izquierda: un botón cambia entre la lista de canciones y la de diapositivas (pptx y html) */}
        <div data-left-column style={{ width: `${leftWidth()}px`, 'flex-shrink': '0', display: 'flex', 'flex-direction': 'column', 'overflow-y': 'auto' }}>
          <button
            data-service-toggle
            title="Muestra o esconde el servicio"
            style={serviceButton()}
            onClick={() => setServiceOpen(serviceOpen() ? 0 : 1)}
          >
            Servicio{(service()?.length ?? 0) > 0 ? ` · ${service()!.length}` : ''}
          </button>
          <div style={{ display: 'flex', margin: '8px 10px 8px 10px', border: '1px solid #38332E', 'border-radius': '10px', overflow: 'hidden', 'flex-shrink': '0' }}>
            <button data-left-list="songs" style={listToggle(leftList() === 0)} onClick={() => setLeftList(0)}>
              Canciones
            </button>
            <button data-left-list="slides" style={listToggle(leftList() === 1)} onClick={() => setLeftList(1)}>
              Diapositivas
            </button>
          </div>

          {/* siempre montados: se abren desde los botones de la lista de diapositivas */}
          <input
            ref={pptxInput}
            data-pptx-input
            type="file"
            accept=".pptx"
            style={{ display: 'none' }}
            onChange={(e) => {
              const file = e.currentTarget.files?.[0];
              e.currentTarget.value = '';
              if (file) void uploadPptx(file);
            }}
          />
          <input
            ref={deckInput}
            data-deck-input
            type="file"
            {...{ webkitdirectory: true }}
            style={{ display: 'none' }}
            onChange={async (e) => {
              const input = e.currentTarget;
              const result = await uploadDeck(Array.from(input.files ?? []));
              input.value = '';
              if ('error' in result) {
                window.alert(result.error);
                return;
              }
              void refetchPresentations();
              // queda abierta en Presentaciones; sale en vivo recién cuando el operador hace clic
              setSelectedPptx({ hash: result.id, title: result.title, kind: 'html' });
              setTab('pptx');
            }}
          />

          <Show when={leftList() === 0}>
            <div style={{ display: 'flex', 'flex-wrap': 'wrap', gap: '6px', padding: '0 10px 8px 10px', 'flex-shrink': '0' }}>
              <input
                data-search
                placeholder="Buscar canción…"
                value={query()}
                onInput={(e) => setQuery(e.currentTarget.value)}
                style={{ flex: '1 1 150px', 'min-width': '0', 'box-sizing': 'border-box', height: '40px', background: '#1E1B18', border: '1px solid #38332E', 'border-radius': '10px', color: '#F4F1EC', 'font-size': '15px', padding: '0 12px', 'font-family': 'inherit' }}
              />
              <button data-open-import title="Importar canciones" style={smallButtonMuted} onClick={() => setImportOpen(true)}>
                Importar
              </button>
              <button data-new-song title="Canción nueva" style={smallButton} onClick={() => setEditor({})}>
                + Nueva
              </button>
            </div>
            <div data-song-list style={{ display: 'flex', 'flex-direction': 'column', gap: '2px', padding: '0 10px 8px 10px', 'overflow-y': 'auto', flex: '1', 'min-height': '132px' }}>
              <For each={results() ?? []}>
                {(song) => (
                  <div
                    data-result
                    onClick={() => setSelectedId(song.id)}
                    style={{
                      display: 'flex',
                      'align-items': 'center',
                      gap: '10px',
                      'min-height': '44px',
                      padding: '0 10px',
                      'border-radius': '9px',
                      background: selectedId() === song.id ? '#211E1B' : 'transparent',
                      cursor: 'pointer',
                      'flex-shrink': '0',
                    }}
                  >
                    <span style={{ flex: '1', 'font-size': '15px', 'font-weight': '500', overflow: 'hidden', 'text-overflow': 'ellipsis', 'white-space': 'nowrap' }}>{song.title}</span>
                    <button
                      data-add-to-service
                      title="Agregar al servicio"
                      onClick={(e) => {
                        e.stopPropagation();
                        void post('service', { kind: 'song', refId: song.id, title: song.title });
                      }}
                      style={rowButton}
                    >
                      +
                    </button>
                    <button
                      data-delete-song
                      title="Eliminar la canción"
                      onClick={(e) => {
                        e.stopPropagation();
                        void deleteSong(song.id);
                      }}
                      style={deleteButton(confirmDelete() === song.id)}
                    >
                      {confirmDelete() === song.id ? '¿Borrar?' : '✕'}
                    </button>
                  </div>
                )}
              </For>
            </div>
          </Show>

          <Show when={leftList() === 1}>
            <div style={{ display: 'flex', 'flex-wrap': 'wrap', gap: '6px', padding: '0 10px 8px 10px', 'flex-shrink': '0' }}>
              <button data-add-pptx style={addButton} onClick={() => pptxInput.click()}>
                + PowerPoint
              </button>
              <button data-add-deck title="Elegí la carpeta de la presentación HTML" style={addButton} onClick={() => deckInput.click()}>
                + HTML (carpeta)
              </button>
            </div>
            <div data-presentations style={{ display: 'flex', 'flex-direction': 'column', gap: '2px', padding: '0 10px 8px 10px', 'overflow-y': 'auto', flex: '1', 'min-height': '132px' }}>
              <Show when={presentations() && presentations()!.length === 0}>
                <span style={{ 'font-size': '13px', color: '#6E675E', padding: '8px 6px', 'line-height': '1.5' }}>
                  Todavía no hay diapositivas. Agregá un PowerPoint o una presentación HTML con los botones de arriba.
                </span>
              </Show>
              {/* cada tipo en su grupo, la más nueva primero */}
              <For each={[['pptx', 'POWERPOINT'], ['html', 'HTML']] as const}>
                {([kind, label]) => (
                  <Show when={(presentations() ?? []).some((p) => p.kind === kind)}>
                    <button
                      data-presentation-toggle={kind}
                      aria-expanded={groupOpen(kind)}
                      title={groupOpen(kind) ? 'Contraer la lista' : 'Expandir la lista'}
                      onClick={() => toggleGroup(kind)}
                      style={{ display: 'flex', 'align-items': 'center', gap: '6px', background: 'none', border: 'none', cursor: 'pointer', 'font-family': 'inherit', padding: '8px 6px 4px 6px', 'flex-shrink': '0', 'text-align': 'left' }}
                    >
                      <span style={{ width: '12px', color: '#A39B90', 'font-size': '11px' }}>{groupOpen(kind) ? '▾' : '▸'}</span>
                      <span data-presentation-group={kind} style={{ 'font-size': '11px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#A39B90' }}>{label}</span>
                      <span style={{ 'font-size': '11px', color: '#6E675E' }}>{(presentations() ?? []).filter((p) => p.kind === kind).length}</span>
                    </button>
                    <For each={groupOpen(kind) ? (presentations() ?? []).filter((p) => p.kind === kind) : []}>
                      {(item) => (
                        <div
                          data-presentation={item.kind}
                          title={item.title}
                          onClick={() => {
                            setSelectedPptx({ hash: item.id, title: item.title, kind: item.kind });
                            setTab('pptx');
                          }}
                          style={{
                            display: 'flex',
                            'align-items': 'center',
                            gap: '10px',
                            'min-height': '44px',
                            padding: '0 10px',
                            'border-radius': '9px',
                            background: selectedPptx()?.hash === item.id ? '#211E1B' : 'transparent',
                            cursor: 'pointer',
                            'flex-shrink': '0',
                          }}
                        >
                          {/* la primera diapositiva: se reconoce aunque el nombre no diga nada */}
                          <Show when={item.kind === 'pptx'}>
                            <img src={`/pptx/${item.id}/1.png`} alt="" loading="lazy" style={{ width: '50px', height: '28px', 'object-fit': 'cover', 'border-radius': '4px', 'flex-shrink': '0', background: '#131110' }} />
                          </Show>
                          <span style={{ flex: '1', 'font-size': '15px', 'font-weight': '500', overflow: 'hidden', 'text-overflow': 'ellipsis', 'white-space': 'nowrap' }}>{item.title}</span>
                          <span title="Cantidad de diapositivas" style={{ 'font-size': '12px', color: '#6E675E', 'flex-shrink': '0' }}>{item.count}</span>
                          <button
                            data-add-to-service
                            title="Agregar al servicio"
                            onClick={(e) => {
                              e.stopPropagation();
                              void post('service', { kind: item.kind, refId: item.id, title: item.title });
                            }}
                            style={rowButton}
                          >
                            +
                          </button>
                          <button
                            data-delete-presentation
                            title="Borrar de esta computadora"
                            onClick={(e) => {
                              e.stopPropagation();
                              void deletePresentation(item);
                            }}
                            style={deleteButton(confirmDelete() === item.id)}
                          >
                            {confirmDelete() === item.id ? '¿Borrar?' : '✕'}
                          </button>
                        </div>
                      )}
                    </For>
                  </Show>
                )}
              </For>
            </div>
          </Show>

        </div>

        <div style={columnSplitter}>
          <div data-left-resize title="Arrastrá para agrandar o achicar" {...leftResize} style={columnGrip}></div>
        </div>

        {/* Centro: pestañas + grilla */}
        <div data-center-column style={{ flex: '1', 'min-width': '0', display: 'flex', 'flex-direction': 'column', position: 'relative', overflow: 'hidden' }}>
          <ServiceDrawer open={serviceOpen() === 1} items={service() ?? []} onPick={pickServiceItem} onClose={() => setServiceOpen(0)} />
          <div style={{ display: 'flex', 'align-items': 'stretch', height: '52px', 'border-bottom': '1px solid #2B2724', padding: '0 16px', gap: '4px', 'flex-shrink': '0' }}>
            <For each={[['songs', 'Canciones'], ['bible', 'Biblias'], ['pptx', 'Presentaciones']] as const}>
              {([key, label]) => (
                <button
                  data-tab={key}
                  onClick={() => setTab(key)}
                  style={{
                    background: 'none',
                    border: 'none',
                    'border-bottom': tab() === key ? '3px solid #FF6A1A' : '3px solid transparent',
                    color: tab() === key ? '#FF6A1A' : '#A39B90',
                    'font-size': '16px',
                    'font-weight': tab() === key ? '700' : '600',
                    padding: '0 18px',
                    cursor: 'pointer',
                    'font-family': 'inherit',
                  }}
                >
                  {label}
                </button>
              )}
            </For>
            <div style={{ flex: '1' }}></div>
            <div style={{ display: 'flex', 'align-items': 'center', gap: '8px', 'margin-right': '12px' }} title="Tamaño de las miniaturas">
              <span style={{ 'font-size': '12px', color: '#6E675E' }}>Tamaño</span>
              <input
                data-grid-size
                type="range"
                min="2"
                max="6"
                step="1"
                value={tab() === 'bible' ? bibleGridSize() : gridSize()}
                onInput={(e) => (tab() === 'bible' ? setBibleGridSize : setGridSize)(Number(e.currentTarget.value))}
                style={{ width: '100px', 'accent-color': '#FF6A1A' }}
              />
            </div>
            <Show when={tab() === 'songs' && selectedSong()}>
              <div style={{ display: 'flex', 'align-items': 'center', gap: '10px' }}>
                <span style={{ 'font-size': '17px', 'font-weight': '600' }}>{selectedSong()!.title}</span>
                <button data-edit-song style={buttonWith({ height: '32px', padding: '0 12px', 'font-size': '13px' })} onClick={() => setEditor({ songId: selectedSong()!.id })}>
                  Editar
                </button>
              </div>
            </Show>
          </div>

          <Show when={tab() === 'bible'}>
            <BibleTab />
          </Show>
          <Show when={tab() === 'pptx'}>
            <Show when={selectedPptx()?.kind === 'html'} fallback={<PptxTab hash={selectedPptx()?.hash ?? null} title={selectedPptx()?.title ?? ''} />}>
              <DeckTab id={selectedPptx()!.hash} title={selectedPptx()!.title} />
            </Show>
          </Show>
          <Show when={tab() === 'songs'}>
            <div style={{ display: 'grid', 'grid-template-columns': `repeat(${gridColumns()}, minmax(0, 1fr))`, 'grid-auto-rows': 'max-content', gap: '12px', padding: '14px 16px', 'overflow-y': 'auto', 'align-content': 'start', flex: '1', 'min-height': '0' }}>
              <For each={gridSlides()}>
                {(slide, index) => {
                  const isLive = () => isLiveSelected() && state()?.slideIndex === index();
                  return (
                    <div
                      data-slide-card
                      onClick={() => projectSlide(index())}
                      style={{
                        position: 'relative',
                        'aspect-ratio': '16/9',
                        background: isLive() ? '#26201A' : '#1E1B18',
                        border: isLive() ? '2px solid #FF6A1A' : '1px solid #2B2724',
                        'border-radius': '10px',
                        overflow: 'hidden',
                        cursor: 'pointer',
                      }}
                    >
                      <SlideView text={slide} rich display={{ position: 'middle', blackBox: false, fontFamily: 'Outfit', sizeVh: 14, uppercase: display()?.uppercase ?? false }} />
                      <span style={{ position: 'absolute', top: '6px', left: '10px', 'font-size': '12px', 'font-weight': '600', color: isLive() ? '#FF6A1A' : '#6E675E' }}>{index() + 1}</span>
                      <Show when={isLive()}>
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
        </div>

        <div style={columnSplitter}>
          <div data-right-resize title="Arrastrá para agrandar o achicar" {...rightResize} style={columnGrip}></div>
        </div>

        {/* Derecha: previews y controles */}
        <div data-right-column style={{ width: `${rightWidth()}px`, 'flex-shrink': '0', display: 'flex', 'flex-direction': 'column', gap: '6px', padding: '14px 16px', 'overflow-y': 'auto' }}>
          <span style={sectionLabel}>SALIDA PÚBLICA</span>
          <Show when={display()}>
            {/* Un botón abre debajo el bordeado y las dos transiciones. Resaltado si algo está en uso. */}
            <div style={{ display: 'flex', margin: '2px 0 4px 0' }}>
              <button data-look title="Caja de color detrás de la letra y transiciones de letras y medios" style={lookButton()} onClick={() => setLook(!look())}>
                Bordeado y transiciones {look() ? '▴' : '▾'}
              </button>
            </div>
            <Show when={look()}>
              <div data-look-panel style={lookPanel}>
                <span style={lookGroupLabel}>BORDEADO</span>
                <button data-box-toggle style={optionButton(display()!.blackBox)} onClick={() => setDisplay({ blackBox: !display()!.blackBox })}>
                  {display()!.blackBox ? 'Activado' : 'Desactivado'}
                </button>
                <For each={BOX_COLORS}>
                  {(color) => (
                    <button
                      data-box-color={color}
                      title={`Bordeado ${color}`}
                      onClick={() => setDisplay({ blackBox: true, boxColor: color })}
                      style={{ width: '26px', height: '26px', 'border-radius': '50%', border: boxColor() === color ? '2px solid #FF6A1A' : '2px solid #5C554D', background: color, cursor: 'pointer', padding: '0', 'flex-shrink': '0' }}
                    ></button>
                  )}
                </For>
                <input
                  data-box-color-custom
                  type="color"
                  title="Otro color"
                  value={boxColor()}
                  onChange={(e) => setDisplay({ blackBox: true, boxColor: e.currentTarget.value.toUpperCase() })}
                  style={{ width: '32px', height: '30px', padding: '0', border: '1px solid #38332E', 'border-radius': '6px', background: '#131110', cursor: 'pointer' }}
                />
                <span style={lookGroupLabel}>TRANSICIÓN LETRAS (canciones y versículos)</span>
                <For each={TEXT_TRANSITIONS}>
                  {([effect, label]) => (
                    <button data-text-transition={effect ?? 'none'} style={optionButton((display()!.textTransition ?? null) === effect)} onClick={() => setDisplay({ textTransition: effect })}>
                      {label}
                    </button>
                  )}
                </For>
                <span style={lookGroupLabel}>TRANSICIÓN MEDIOS (fondos y PowerPoint)</span>
                <For each={MEDIA_TRANSITIONS}>
                  {([effect, label]) => (
                    <button data-media-transition={effect ?? 'none'} style={optionButton((display()!.mediaTransition ?? null) === effect)} onClick={() => setDisplay({ mediaTransition: effect })}>
                      {label}
                    </button>
                  )}
                </For>
                <span style={{ 'flex-basis': '100%', 'font-size': '11px', color: '#6E675E' }}>
                  En un PowerPoint, la transición elegida reemplaza las que traiga el archivo.
                </span>
              </div>
            </Show>
            <div style={{ position: 'relative', 'aspect-ratio': '16/9', background: '#0a1220', 'border-radius': '10px', overflow: 'hidden', border: '1px solid #38332E' }}>
              {/* fondo vertical: detrás, el mismo fondo agrandado y borroso llena los costados (igual que la salida) */}
              <Show when={state()!.backgroundUrl && previewFit() === 'contain' && !presentationShown(state())}>
                <img
                  data-preview-fill
                  src={state()!.backgroundKind === 'video' ? state()!.backgroundUrl!.replace(/\.mp4$/, '.jpg') : state()!.backgroundUrl!}
                  alt=""
                  style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': 'cover', filter: 'blur(5px)', opacity: '0.5', transform: 'scale(1.08)' }}
                />
              </Show>
              <Show when={state()!.backgroundUrl && !presentationShown(state())}>
                <Show
                  when={previewVideoUrl()}
                  fallback={
                    <img
                      data-preview-background
                      src={state()!.backgroundKind === 'video' ? state()!.backgroundUrl!.replace(/\.mp4$/, '.jpg') : state()!.backgroundUrl!}
                      alt=""
                      onLoad={(e) => setPreviewFit(mediaFit(e.currentTarget.naturalWidth, e.currentTarget.naturalHeight))}
                      style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': previewFit() }}
                    />
                  }
                >
                  <video
                    ref={followPreview}
                    data-preview-background
                    data-preview-video
                    src={previewVideoUrl()!}
                    muted
                    loop={display()!.videoLoop ?? true}
                    autoplay={!previewPaused()}
                    playsinline
                    onLoadedMetadata={(e) => setPreviewFit(mediaFit(e.currentTarget.videoWidth, e.currentTarget.videoHeight))}
                    onError={() => setPreviewMissing(state()?.backgroundUrl ?? null)}
                    style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': previewFit() }}
                  ></video>
                </Show>
              </Show>
              <Show when={state()!.slides[state()!.slideIndex]?.image && !state()!.clear}>
                <img data-preview-still src={state()!.slides[state()!.slideIndex]!.image!} alt="" style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': 'contain' }} />
              </Show>
              <Show when={state()!.itemKind === 'html' && state()!.itemUrl && !state()!.clear}>
                <DeckFrame url={state()!.itemUrl!} index={state()!.slideIndex} />
              </Show>
              <SlideView
                text={state()!.itemKind === 'html' ? null : state()!.currentText}
                reference={state()!.reference}
                rich={state()!.itemKind === 'song'}
                display={{ ...display()!, uppercase: (display()!.uppercase ?? false) && state()!.itemKind === 'song' }}
                hidden={state()!.clear}
              />
              <Show when={state()!.black}>
                <div style={{ position: 'absolute', inset: '0', background: '#000000' }}></div>
              </Show>
            </div>
            <Show when={state()!.backgroundKind === 'video' && videoPosition()}>
              <div style={{ display: 'flex', 'align-items': 'center', gap: '8px', 'margin-top': '2px' }}>
                <span style={{ 'font-size': '12px', color: '#A39B90', 'font-variant-numeric': 'tabular-nums' }}>
                  {formatTime(videoPosition()!.time)}
                </span>
                <input
                  data-video-seek
                  type="range"
                  min="0"
                  max={videoPosition()!.duration}
                  step="0.1"
                  value={videoPosition()!.time}
                  onInput={(e) => void post('projection/video-seek', { time: Number(e.currentTarget.value) })}
                  style={{ flex: '1', 'accent-color': '#FF6A1A' }}
                />
                <span style={{ 'font-size': '12px', color: '#A39B90', 'font-variant-numeric': 'tabular-nums' }}>
                  {formatTime(videoPosition()!.duration)}
                </span>
              </div>
            </Show>
          </Show>

          <div style={{ height: '10px' }}></div>
          <Show when={state()?.backgroundUrl}>
            <span style={sectionLabel}>FONDO ACTUAL</span>
            <div style={{ display: 'flex', 'align-items': 'center', gap: '10px', padding: '8px 10px', 'border-radius': '10px', background: '#1B1917', border: '1px solid #2B2724' }}>
              <span data-current-bg style={{ flex: '1', 'font-size': '13px', color: '#C9C2B8', overflow: 'hidden', 'text-overflow': 'ellipsis', 'white-space': 'nowrap' }}>
                {state()!.backgroundKind === 'video' ? 'Video' : 'Imagen'}
              </span>
              <Show when={state()!.backgroundKind === 'video' && display()}>
                <button
                  data-video-loop
                  title="Prendido: el video vuelve a empezar al terminar. Apagado: se queda en el final."
                  style={optionButton(display()!.videoLoop ?? true)}
                  onClick={() => setDisplay({ videoLoop: !(display()!.videoLoop ?? true) })}
                >
                  Loop
                </button>
                <button
                  data-video-pause
                  title="Pausa el video en la salida pública y en OBS."
                  style={optionButton(display()!.videoPaused ?? false)}
                  onClick={() => setDisplay({ videoPaused: !(display()!.videoPaused ?? false) })}
                >
                  {display()!.videoPaused ? 'Reproducir' : 'Pausa'}
                </button>
                <button
                  data-video-rate
                  title="Velocidad del video: 1×, 0,75× o 0,5×."
                  style={optionButton((display()!.videoRate ?? 1) !== 1)}
                  onClick={() => setDisplay({ videoRate: nextVideoRate(display()!.videoRate) })}
                >
                  {formatVideoRate(display()!.videoRate)}
                </button>
                <button
                  data-video-mute
                  title="Prendido: el video va sin sonido. Apagado: suena su audio."
                  style={optionButton(display()!.videoMuted ?? false)}
                  onClick={() => setDisplay({ videoMuted: !(display()!.videoMuted ?? false) })}
                >
                  Silenciar
                </button>
              </Show>
              <button data-clear-bg onClick={() => void post('projection/background', { mediaId: null })} style={{ background: 'none', border: 'none', color: '#8A8279', cursor: 'pointer', 'font-size': '13px', 'font-weight': '600', 'font-family': 'inherit' }}>
                Quitar
              </button>
            </div>
            <div style={{ height: '10px' }}></div>
          </Show>
          <div style={{ display: 'flex', 'align-items': 'center', 'justify-content': 'space-between' }}>
            <span style={sectionLabel}>ESCENARIO</span>
            <button
              data-stage-toggle
              title="Minimiza o vuelve a mostrar la vista previa del escenario (la salida al escenario no cambia)"
              onClick={() => setStageCollapsed(stageCollapsed() ? 0 : 1)}
              style={{ background: 'none', border: 'none', color: '#A39B90', cursor: 'pointer', 'font-size': '12px', 'font-weight': '700', 'font-family': 'inherit', padding: '2px 0' }}
            >
              {stageCollapsed() ? 'Mostrar ▾' : 'Minimizar ▴'}
            </button>
          </div>
          <Show when={!stageCollapsed()}>
          <div data-stage-preview style={{ position: 'relative', 'aspect-ratio': '16/9', background: '#000000', 'border-radius': '10px', border: '1px solid #38332E', display: 'flex', 'flex-direction': 'column', gap: '6px', padding: '28px 12px 10px', overflow: 'hidden' }}>
            <span style={{ position: 'absolute', top: '8px', right: '12px', 'font-size': '13px', 'font-weight': '700', color: '#FF6A1A', 'font-variant-numeric': 'tabular-nums', 'z-index': '1' }}>{now()}</span>
            <Show when={state()?.slides[state()!.slideIndex]?.image}>
              <img src={state()!.slides[state()!.slideIndex]!.image!} alt="" style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': 'contain' }} />
            </Show>
            {/* mismo reparto que la salida de escenario: Actual 65% / Siguiente 35%, letra ajustada al espacio */}
            <Show when={!state()?.slides[state()!.slideIndex]?.image} fallback={<div style={{ flex: '65' }}></div>}>
              <div data-stage-mini-current style={{ flex: '65', display: 'flex', 'flex-direction': 'column', 'min-height': '0' }}>
                <StageText text={stageText(state()?.currentText)} uppercase={stageUppercase()} reflow={state()?.nextText} minPx={5} />
              </div>
            </Show>
            <Show when={state()?.nextText}>
              <div style={{ flex: '35', 'min-height': '0', display: 'flex', 'flex-direction': 'column', 'border-top': '1px solid #2B2724', 'padding-top': '4px' }}>
                <div style={{ 'font-size': '9px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#6E675E' }}>SIGUIENTE</div>
                <div data-stage-mini-next style={{ flex: '1', 'min-height': '0', display: 'flex', 'flex-direction': 'column', color: '#8A8279' }}>
                  <StageText text={stageText(state()!.nextText)} uppercase={stageUppercase()} dim reflow={state()?.currentText} minPx={5} />
                </div>
              </div>
            </Show>
          </div>
          </Show>
        </div>
      </div>

      <MediaPanel />

      <DeliveryNotices
        onState={(state) => {
          setReplaced(state.replaced);
          void refetchPresentations();
        }}
      />

      <Show when={editor()}>
        <SongEditor
          songId={editor()!.songId}
          onClose={() => setEditor(null)}
        />
      </Show>
      <Show when={importOpen()}>
        <ImportPanel onClose={() => setImportOpen(false)} />
      </Show>
      <Show when={settingsOpen()}>
        <SettingsPanel onClose={() => setSettingsOpen(false)} />
      </Show>
      <Show when={conflictsOpen()}>
        <ConflictsPanel onClose={() => setConflictsOpen(false)} />
      </Show>
    </div>
  );
}

async function fetchSongOrNull(id: string): Promise<SongRecord | null> {
  const response = await fetch(`/api/songs/${id}`);
  return response.ok ? ((await response.json()) as SongRecord) : null;
}
