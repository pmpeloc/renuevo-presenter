import { For, Show, createEffect, createResource, createSignal, onCleanup } from 'solid-js';
import { MediaMenu, MediaOptions, TagChip } from './MediaOptions';
import type { MediaScope } from './MediaOptions';
import { MediaSorter, SortMenu } from './MediaSorter';
import { mediaThumb, post, sendMedia as send } from './lib/api';
import { formatClock } from './lib/clock';
import { dragHandle } from './lib/drag';
import { allTags, hasTag, mediaOrders, sortMedia, splitTags } from './lib/mediaOrder';
import type { MediaOrder } from './lib/mediaOrder';
import {
  clockOpen,
  clockWidth,
  foldersOpen,
  foldersWidth,
  imageOrder,
  mediaPanelHeight,
  mediaThumbWidth,
  setClockOpen,
  setClockWidth,
  setFoldersOpen,
  setFoldersWidth,
  setImageOrder,
  setMediaPanelHeight,
  setMediaThumbWidth,
  setVideoOrder,
  videoOrder,
} from './lib/prefs';
import { searchByName } from './lib/search';
import { catalogMediaRev, currentSyncStatus, mediaProgressMap, presentationShown, projectionState } from './lib/state';
import { uiZoom } from './lib/zoom';

interface MediaRecord {
  id: string;
  hash: string;
  kind: string;
  originalName: string;
  file: string | null;
  status: string;
  error: string | null;
  localOnly: boolean;
  folderId: string | null;
  createdAt: string;
  uses: number; // en cuántos días se usó, sumando todas las compus
  tags: string; // separadas por coma
}

interface MediaFolder {
  id: string;
  name: string;
}

const iconButton = {
  background: 'none',
  border: 'none',
  color: '#A39B90',
  cursor: 'pointer',
  'font-size': '13px',
  'font-family': 'inherit',
  padding: '2px 4px',
  'flex-shrink': '0',
};

const iconButtonConfirm = { ...iconButton, color: '#FF6A1A', 'font-weight': '700' };

// columnas laterales: línea de 1 px con una zona de agarre más ancha encima (como las del operador)
const splitter = { position: 'relative', width: '1px', 'flex-shrink': '0', background: '#2B2724' } as const;
const grip = { position: 'absolute', top: '0', bottom: '0', left: '-4px', width: '9px', cursor: 'ew-resize', 'z-index': '2', 'touch-action': 'none' } as const;
const sideHeader = { display: 'flex', 'align-items': 'center', gap: '6px', 'min-height': '28px', 'flex-shrink': '0' } as const;
const sideLabel = { flex: '1', 'font-size': '11px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#A39B90', overflow: 'hidden', 'white-space': 'nowrap' } as const;
const sideLabelRight = { ...sideLabel, 'text-align': 'right' } as const;
const collapseButton = { ...iconButton, 'font-size': '14px', padding: '2px 6px' };
// contraída: queda una tira angosta con la flecha para volver a abrirla
const collapsedStrip = { width: '30px', 'flex-shrink': '0', display: 'flex', 'justify-content': 'center', 'padding-top': '4px' } as const;
const clamp = (value: number, min: number, max: number) => Math.round(Math.max(min, Math.min(max, value)));

// Footer de medios: pestañas Videos/Imágenes, carpetas a la izquierda (se
// sincronizan entre compus), lista vertical, agregar + arrastrar y soltar,
// progreso de la cola visible, clic = fondo al vuelo. El borde superior se
// arrastra para estirar o achicar el panel.
export function MediaPanel() {
  const state = projectionState;
  const [kind, setKind] = createSignal<'video' | 'image'>('video');
  // la hora vive acá, a la derecha (pedido del dueño, 2026-12-17; antes estaba en la barra de arriba)
  const [now, setNow] = createSignal(formatClock(new Date()));
  const clockTimer = setInterval(() => setNow(formatClock(new Date())), 1000);
  onCleanup(() => clearInterval(clockTimer));
  const foldersResize = dragHandle({ axis: 'x', get: foldersWidth, set: (v) => setFoldersWidth(clamp(v, 150, 520)) });
  const clockResize = dragHandle({ axis: 'x', sign: -1, get: clockWidth, set: (v) => setClockWidth(clamp(v, 150, 520)) });
  const [dragging, setDragging] = createSignal(false);
  let fileInput!: HTMLInputElement;

  const [items, { refetch }] = createResource(
    () => kind(),
    async (k) => (await (await fetch(`/api/media?kind=${k}`)).json()) as MediaRecord[],
  );
  const [folders, { refetch: refetchFolders }] = createResource(
    async () => (await (await fetch('/api/media/folders')).json()) as MediaFolder[],
  );
  createEffect(() => {
    void catalogMediaRev();
    void refetch();
    void refetchFolders();
  });

  // --- carpetas ---
  const [folderId, setFolderId] = createSignal<string | null>(null); // null = Todos
  const [renaming, setRenaming] = createSignal<string | null>(null);
  const [dragMedia, setDragMedia] = createSignal<string | null>(null);
  const [dropTarget, setDropTarget] = createSignal<string | null>(null); // id de carpeta o 'all'
  // la carpeta abierta pudo borrarse acá o en la otra compu: volver a Todos
  createEffect(() => {
    const list = folders();
    if (list && folderId() !== null && !list.some((f) => f.id === folderId())) setFolderId(null);
  });
  // buscar por nombre mira en todas las carpetas: quien busca no tiene por qué saber dónde está guardado
  const [query, setQuery] = createSignal('');
  const searching = () => query().trim() !== '';
  const shownFolder = () => (searching() ? null : folderId());
  const openFolder = (id: string | null) => {
    setQuery('');
    setFolderId(id);
  };

  // --- opciones (orden) y etiquetas ---
  const [optionsOpen, setOptionsOpen] = createSignal(false);
  const [menu, setMenu] = createSignal<{ media: MediaRecord; x: number; y: number } | null>(null);
  // «Videos» / «Imágenes»: clic derecho (o clic en la que ya está elegida) ofrece Ordenar
  const [sortMenu, setSortMenu] = createSignal<{ x: number; y: number } | null>(null);
  const [sorting, setSorting] = createSignal(false);
  const offerSort = (key: 'video' | 'image', tab: HTMLElement) => {
    setKind(key);
    const at = tab.getBoundingClientRect();
    setSortMenu({ x: at.left, y: at.top });
  };
  const order = (): MediaOrder => (mediaOrders[kind() === 'video' ? videoOrder() : imageOrder()] ?? mediaOrders[0])[0];
  const applyOptions = (chosen: MediaOrder, scope: MediaScope) => {
    const index = mediaOrders.findIndex(([key]) => key === chosen);
    if (scope !== 'image') setVideoOrder(index);
    if (scope !== 'video') setImageOrder(index);
    setOptionsOpen(false);
    void refetch(); // los usos nuevos no se avisan solos: la lista no se mueve mientras se elige un fondo
  };
  const tags = () => allTags(items() ?? []);
  const [pickedTag, setPickedTag] = createSignal<string | null>(null);
  // si ya nadie tiene la etiqueta elegida se ve todo, en vez de una lista vacía sin explicación
  const tag = () => (pickedTag() !== null && hasTag(tags(), pickedTag()!) ? pickedTag() : null);
  const acceptMenu = async (media: MediaRecord, chosen: string[]) => {
    setMenu(null);
    if (chosen.join(',') !== media.tags) await send('PUT', `${media.id}/tags`, { tags: chosen });
  };

  const visible = () => {
    const sorted = sortMedia(items() ?? [], order());
    if (searching()) return searchByName(sorted, query(), (m) => m.originalName);
    return sorted.filter(
      (m) => (folderId() === null || m.folderId === folderId()) && (tag() === null || hasTag(splitTags(m.tags), tag()!)),
    );
  };

  const addFolder = async () => {
    const response = await send('POST', 'folders', { name: 'Nueva carpeta' });
    if (!response.ok) return;
    const folder = (await response.json()) as MediaFolder;
    await refetchFolders();
    openFolder(folder.id);
    setRenaming(folder.id); // queda lista para escribirle el nombre
  };
  const commitRename = (folder: MediaFolder, value: string) => {
    if (renaming() !== folder.id) return; // Enter + blur: una sola vez
    setRenaming(null);
    const name = value.trim();
    if (name && name !== folder.name) void send('PUT', `folders/${folder.id}`, { name });
  };
  const moveFolder = (folder: MediaFolder, delta: number) => {
    const ids = (folders() ?? []).map((f) => f.id);
    const from = ids.indexOf(folder.id);
    const to = from + delta;
    if (to < 0 || to >= ids.length) return;
    [ids[from], ids[to]] = [ids[to], ids[from]];
    void send('POST', 'folders/reorder', { ids });
  };
  const dropMediaOn = (target: string | null) => {
    const id = dragMedia();
    setDropTarget(null);
    setDragMedia(null);
    if (id) void send('PUT', `${id}/folder`, { folderId: target });
  };

  // --- confirmación en dos clics (mismo gesto que "Vaciar" del servicio) ---
  const [confirming, setConfirming] = createSignal<string | null>(null);
  const confirmThen = (key: string, action: () => void) => {
    if (confirming() !== key) {
      setConfirming(key);
      setTimeout(() => confirming() === key && setConfirming(null), 3000);
      return;
    }
    setConfirming(null);
    action();
  };
  const removeMedia = async (media: MediaRecord) => {
    const response = await send('DELETE', media.id);
    if (response.status === 409) window.alert('No se puede eliminar: está en uso como fondo.');
  };

  const upload = async (files: FileList | File[]) => {
    setQuery(''); // lo que se agrega se tiene que ver
    const form = new FormData();
    for (const file of files) form.append('files', file);
    if (folderId()) form.append('folderId', folderId()!); // lo subido va a la carpeta abierta
    await fetch('/api/media/upload', { method: 'POST', body: form });
  };

  const inUse = (media: MediaRecord) =>
    media.file !== null && state()?.backgroundUrl === `/media/${media.file}`;

  // Aviso de espacio en la nube (plan gratuito de Supabase): naranja al 80 %, rojo al 95 %.
  const storageUse = () => {
    const status = currentSyncStatus();
    if (!status || status.storageLimitBytes <= 0) return null;
    const ratio = status.storageBytes / status.storageLimitBytes;
    if (ratio < 0.8) return null;
    const gb = (bytes: number) => (bytes / 1_000_000_000).toFixed(2).replace('.', ',');
    return {
      critical: ratio >= 0.95,
      text: `Nube: ${gb(status.storageBytes)} GB de ${gb(status.storageLimitBytes)} GB usados${
        ratio >= 0.95 ? ' — límite casi lleno, las subidas van a empezar a fallar' : ' — cerca del límite del plan gratuito'
      }`,
    };
  };

  const folderRow = (selected: boolean, target: boolean) => ({
    display: 'flex',
    'align-items': 'center',
    gap: '6px',
    'min-height': '34px',
    padding: '0 8px',
    'border-radius': '8px',
    cursor: 'pointer',
    'font-size': '14px',
    'font-weight': selected ? '700' : '500',
    color: selected ? '#FFB98C' : '#F4F1EC',
    background: target ? 'rgba(255,106,26,0.25)' : selected ? 'rgba(255,106,26,0.12)' : 'transparent',
    border: target ? '1px dashed #FF6A1A' : '1px solid transparent',
  });
  const folderDrop = (target: string | null) => ({
    onDragOver: (e: DragEvent) => {
      if (!dragMedia()) return;
      e.preventDefault();
      setDropTarget(target ?? 'all');
    },
    onDragLeave: () => setDropTarget(null),
    onDrop: (e: DragEvent) => {
      e.preventDefault();
      dropMediaOn(target);
    },
  });

  return (
    <div
      data-media-panel
      onDragOver={(e) => {
        e.preventDefault();
        // solo archivos de afuera: arrastrar una miniatura a una carpeta no es una subida
        if (!dragMedia() && e.dataTransfer?.types.includes('Files')) setDragging(true);
      }}
      onDragLeave={(e) => {
        if (!e.currentTarget.contains(e.relatedTarget as Node | null)) setDragging(false);
      }}
      onDrop={(e) => {
        e.preventDefault();
        setDragging(false);
        if (!dragMedia() && e.dataTransfer?.files.length) void upload(e.dataTransfer.files);
      }}
      style={{
        position: 'relative',
        'flex-shrink': '0',
        height: `${mediaPanelHeight()}px`,
        'min-height': '150px',
        'max-height': 'calc(100% - 220px)',
        'border-top': dragging() ? '2px dashed #FF6A1A' : '1px solid #2B2724',
        display: 'flex',
        'flex-direction': 'column',
        background: dragging() ? 'rgba(255,106,26,0.05)' : 'transparent',
      }}
    >
      {/* borde superior: arrastrar para estirar o achicar el panel */}
      <div
        data-media-resize
        title="Arrastrá para agrandar o achicar"
        onPointerDown={(e) => e.currentTarget.setPointerCapture(e.pointerId)}
        onPointerMove={(e) => {
          if (e.buttons !== 1) return;
          // el mouse viene en px de ventana y el alto se guarda en px de la interfaz: se divide por el zoom
          const available = window.innerHeight / uiZoom();
          setMediaPanelHeight(Math.round(Math.max(150, Math.min(available - 220, available - e.clientY / uiZoom()))));
        }}
        style={{ position: 'absolute', top: '-4px', left: '0', right: '0', height: '9px', cursor: 'ns-resize', 'z-index': '2', display: 'flex', 'justify-content': 'center', 'align-items': 'center', 'touch-action': 'none' }}
      >
        <div style={{ width: '44px', height: '4px', 'border-radius': '2px', background: '#4A443D' }}></div>
      </div>
      <Show when={storageUse()}>
        <div
          data-storage-warning
          style={{
            padding: '6px 16px',
            'font-size': '13px',
            'font-weight': '600',
            color: storageUse()!.critical ? '#FFFFFF' : '#FFB98C',
            background: storageUse()!.critical ? '#B3261E' : 'rgba(255,106,26,0.12)',
            'border-bottom': '1px solid #2B2724',
          }}
        >
          {storageUse()!.text}
        </div>
      </Show>
      <div style={{ display: 'flex', 'align-items': 'center', gap: '4px', height: '44px', padding: '0 16px', 'flex-shrink': '0' }}>
        <For each={[['video', 'Videos'], ['image', 'Imágenes']] as const}>
          {([key, label]) => (
            <button
              data-media-tab={key}
              title="Clic derecho: ordenar en carpetas"
              onClick={(e) => (kind() === key ? offerSort(key, e.currentTarget) : setKind(key))}
              onContextMenu={(e) => {
                e.preventDefault();
                offerSort(key, e.currentTarget);
              }}
              style={{
                background: 'none',
                border: 'none',
                'border-bottom': kind() === key ? '3px solid #FF6A1A' : '3px solid transparent',
                color: kind() === key ? '#FF6A1A' : '#A39B90',
                'font-size': '15px',
                'font-weight': kind() === key ? '700' : '600',
                height: '100%',
                padding: '0 16px',
                cursor: 'pointer',
                'font-family': 'inherit',
              }}
            >
              {label}
            </button>
          )}
        </For>
        <div style={{ display: 'flex', 'align-items': 'center', gap: '8px', 'margin-left': '28px' }} title="Tamaño de las miniaturas">
          <span style={{ 'font-size': '12px', color: '#6E675E' }}>Tamaño</span>
          <input
            data-media-size
            type="range"
            min="120"
            max="280"
            step="20"
            value={mediaThumbWidth()}
            onInput={(e) => setMediaThumbWidth(Number(e.currentTarget.value))}
            style={{ width: '100px', 'accent-color': '#FF6A1A' }}
          />
        </div>
        <div style={{ flex: '1' }}></div>
        <div style={{ position: 'relative', flex: '0 1 260px', 'min-width': '110px', 'margin-right': '8px' }}>
          <input
            data-media-search
            type="text"
            aria-label="Buscar por nombre"
            placeholder={kind() === 'video' ? 'Buscar video…' : 'Buscar imagen…'}
            value={query()}
            onInput={(e) => setQuery(e.currentTarget.value)}
            onKeyDown={(e) => {
              if (e.key !== 'Escape') return;
              e.stopPropagation(); // acá Escape solo limpia la búsqueda
              setQuery('');
              e.currentTarget.blur();
            }}
            style={{ width: '100%', 'box-sizing': 'border-box', height: '34px', padding: '0 32px 0 12px', 'border-radius': '8px', background: '#1B1917', border: `1px solid ${searching() ? '#FF6A1A' : '#38332E'}`, color: '#F4F1EC', 'font-size': '14px', 'font-family': 'inherit' }}
          />
          <Show when={query()}>
            <button data-media-search-clear title="Borrar la búsqueda" onClick={() => setQuery('')} style={{ ...iconButton, position: 'absolute', right: '4px', top: '0', height: '34px', padding: '0 8px' }}>✕</button>
          </Show>
        </div>
        <button
          data-media-add
          onClick={() => fileInput.click()}
          style={{ display: 'flex', 'align-items': 'center', gap: '8px', height: '34px', padding: '0 14px', 'border-radius': '8px', background: '#1E1B18', border: '1px solid #38332E', color: '#F4F1EC', 'font-size': '14px', 'font-weight': '600', cursor: 'pointer', 'font-family': 'inherit' }}
        >
          + Agregar
        </button>
        <button
          data-media-options-toggle
          aria-expanded={optionsOpen()}
          title="Elegir en qué orden se ven los videos y las imágenes"
          onClick={() => setOptionsOpen(!optionsOpen())}
          style={{ height: '34px', 'margin-left': '4px', padding: '0 14px', 'border-radius': '8px', background: '#1E1B18', border: `1px solid ${optionsOpen() ? '#FF6A1A' : '#38332E'}`, color: optionsOpen() ? '#FF6A1A' : '#F4F1EC', 'font-size': '14px', 'font-weight': '600', cursor: 'pointer', 'font-family': 'inherit' }}
        >
          Opciones
        </button>
        {/* lo que antes ocupaban Tamaño y el texto de arrastrar: Agregar no queda pegado al borde */}
        <div style={{ flex: '0 1 220px' }}></div>
        <input
          ref={fileInput}
          type="file"
          multiple
          accept="video/*,image/*"
          style={{ display: 'none' }}
          onChange={(e) => {
            if (e.currentTarget.files?.length) void upload(e.currentTarget.files);
            e.currentTarget.value = '';
          }}
        />
      </div>

      <div style={{ flex: '1', 'min-height': '0', display: 'flex' }}>
        {/* Carpetas: se estiran arrastrando su borde derecho y se contraen con la flecha */}
        <Show
          when={foldersOpen()}
          fallback={
            <div style={collapsedStrip}>
              <button data-folders-toggle title="Mostrar las carpetas" style={collapseButton} onClick={() => setFoldersOpen(1)}>▸</button>
            </div>
          }
        >
        <div data-folders style={{ 'box-sizing': 'border-box', width: `${foldersWidth()}px`, 'flex-shrink': '0', display: 'flex', 'flex-direction': 'column', gap: '2px', padding: '4px 8px 10px 12px', 'overflow-y': 'auto' }}>
          <div style={sideHeader}>
            <span style={sideLabel}>CARPETAS</span>
            <button data-folders-toggle title="Contraer las carpetas" style={collapseButton} onClick={() => setFoldersOpen(0)}>◂</button>
          </div>
          <div data-folder-all onClick={() => openFolder(null)} {...folderDrop(null)} style={folderRow(shownFolder() === null, dropTarget() === 'all')}>
            <span>{shownFolder() === null ? '📂' : '📁'}</span>
            <span style={{ flex: '1' }}>Todos</span>
          </div>
          <For each={folders() ?? []}>
            {(folder) => {
              const selected = () => shownFolder() === folder.id;
              return (
                <div data-folder={folder.id} onClick={() => openFolder(folder.id)} {...folderDrop(folder.id)} style={folderRow(selected(), dropTarget() === folder.id)}>
                  <span>{selected() ? '📂' : '📁'}</span>
                  <Show
                    when={renaming() === folder.id}
                    fallback={
                      <span
                        data-folder-name
                        title={folder.name}
                        onDblClick={() => setRenaming(folder.id)}
                        style={{ flex: '1', 'min-width': '0', overflow: 'hidden', 'text-overflow': 'ellipsis', 'white-space': 'nowrap' }}
                      >
                        {folder.name}
                      </span>
                    }
                  >
                    <input
                      data-folder-name-input
                      ref={(el) => setTimeout(() => { el.focus(); el.select(); })}
                      value={folder.name}
                      maxLength={60}
                      onClick={(e) => e.stopPropagation()}
                      onKeyDown={(e) => {
                        if (e.key === 'Enter') commitRename(folder, e.currentTarget.value);
                        if (e.key === 'Escape') setRenaming(null);
                      }}
                      onBlur={(e) => commitRename(folder, e.currentTarget.value)}
                      style={{ flex: '1', 'min-width': '0', height: '26px', background: '#1E1B18', border: '1px solid #FF6A1A', 'border-radius': '6px', color: '#F4F1EC', 'font-size': '14px', padding: '0 6px', 'font-family': 'inherit' }}
                    />
                  </Show>
                  <Show when={selected() && renaming() !== folder.id}>
                    <Show when={confirming() !== `folder:${folder.id}`}>
                      <button data-folder-rename title="Cambiar nombre" style={iconButton} onClick={(e) => { e.stopPropagation(); setRenaming(folder.id); }}>✎</button>
                      <button data-folder-up title="Subir" style={iconButton} onClick={(e) => { e.stopPropagation(); moveFolder(folder, -1); }}>▲</button>
                      <button data-folder-down title="Bajar" style={iconButton} onClick={(e) => { e.stopPropagation(); moveFolder(folder, 1); }}>▼</button>
                    </Show>
                    <button
                      data-folder-delete
                      title="Borrar la carpeta (los videos e imágenes no se borran)"
                      style={confirming() === `folder:${folder.id}` ? iconButtonConfirm : iconButton}
                      onClick={(e) => {
                        e.stopPropagation();
                        confirmThen(`folder:${folder.id}`, () => void send('DELETE', `folders/${folder.id}`));
                      }}
                    >
                      {confirming() === `folder:${folder.id}` ? '¿Borrar carpeta?' : '✕'}
                    </button>
                  </Show>
                </div>
              );
            }}
          </For>
          <button
            data-folder-add
            onClick={() => void addFolder()}
            style={{ 'margin-top': '6px', height: '32px', 'flex-shrink': '0', 'border-radius': '8px', background: 'transparent', border: '1px dashed #4A443D', color: '#A39B90', 'font-size': '13px', 'font-weight': '600', cursor: 'pointer', 'font-family': 'inherit' }}
          >
            + Carpeta
          </button>
        </div>
        </Show>
        <div style={splitter}>
          <Show when={foldersOpen()}>
            <div data-folders-resize title="Arrastrá para agrandar o achicar" {...foldersResize} style={grip}></div>
          </Show>
        </div>

        {/* Medios: de arriba hacia abajo */}
        <div style={{ flex: '1', 'min-width': '0', position: 'relative', display: 'flex' }}>
        <Show when={dragging()}>
          <div
            data-media-drop-hint
            style={{ position: 'absolute', inset: '4px 16px 14px 16px', display: 'flex', 'align-items': 'center', 'justify-content': 'center', border: '2px dashed #FF6A1A', 'border-radius': '12px', background: 'rgba(255,106,26,0.08)', color: '#FFB98C', 'font-size': '18px', 'font-weight': '700', 'pointer-events': 'none', 'z-index': '3' }}
          >
            Soltá los archivos acá
          </div>
        </Show>
        <div data-media-grid style={{ flex: '1', 'min-width': '0', display: 'flex', 'flex-wrap': 'wrap', 'align-content': 'flex-start', gap: '12px', padding: '4px 16px 14px 16px', 'overflow-y': 'auto', 'overflow-x': 'hidden', visibility: dragging() ? 'hidden' : 'visible' }}>
          <Show when={!searching() && tags().length > 0}>
            <div data-media-tags style={{ 'flex-basis': '100%', display: 'flex', 'flex-wrap': 'wrap', gap: '6px' }}>
              <For each={tags()}>{(name) => <TagChip tag={name} on={tag() === name} onClick={() => setPickedTag(tag() === name ? null : name)} />}</For>
            </div>
          </Show>
          <Show when={items() && visible().length === 0}>
            <span style={{ 'font-size': '13px', color: '#6E675E', padding: '10px 0' }}>
              {searching() ? `No hay ${kind() === 'video' ? 'videos' : 'imágenes'} con ese nombre.` : tag() !== null ? `No hay nada con la etiqueta «${tag()}» en esta carpeta.` : folderId() === null ? 'Todavía no hay nada acá. Arrastrá archivos acá o tocá + Agregar.' : 'Carpeta vacía: arrastrá acá un archivo, o una miniatura desde "Todos".'}
            </span>
          </Show>
          <For each={visible()}>
            {(media) => (
              <div
                data-media-thumb
                data-status={media.status}
                title={media.error ?? (media.uses > 0 ? `${media.originalName} · se usó ${media.uses === 1 ? '1 día' : `${media.uses} días`}` : media.originalName)}
                draggable={true}
                onDragStart={() => setDragMedia(media.id)}
                onContextMenu={(e) => {
                  e.preventDefault();
                  setMenu({ media, x: e.clientX, y: e.clientY });
                }}
                onDragEnd={() => { setDragMedia(null); setDropTarget(null); }}
                onClick={() => {
                  if (media.status === 'ready') {
                    // con una presentación encima, tocar el fondo en uso lo muestra en vez de quitarlo
                    void post('projection/background', { mediaId: inUse(media) && !presentationShown(state()) ? null : media.id });
                  }
                }}
                style={{
                  position: 'relative',
                  width: `${mediaThumbWidth()}px`,
                  height: `${Math.round((mediaThumbWidth() * 9) / 16)}px`,
                  'flex-shrink': '0',
                  'border-radius': '9px',
                  overflow: 'hidden',
                  border: inUse(media) ? '2px solid #FF6A1A' : media.status === 'error' ? '1px solid #B3261E' : '1px solid #2B2724',
                  background: '#1B1917',
                  cursor: media.status === 'ready' ? 'pointer' : 'default',
                  display: 'flex',
                  'align-items': 'center',
                  'justify-content': 'center',
                }}
              >
                <Show when={media.status === 'ready'}>
                  <img src={mediaThumb(media)} alt={media.originalName} draggable={false} style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': 'cover' }} />
                </Show>
                <Show when={media.status === 'pending'}>
                  <span style={{ 'font-size': '13px', color: '#A39B90' }}>En cola…</span>
                </Show>
                <Show when={media.status === 'processing'}>
                  <div style={{ display: 'flex', 'flex-direction': 'column', 'align-items': 'center', gap: '8px' }}>
                    <span style={{ 'font-size': '13px', color: '#A39B90' }}>
                      Optimizando… {Math.round((mediaProgressMap()[media.id] ?? 0) * 100)}%
                    </span>
                    <div style={{ width: '120px', height: '6px', 'border-radius': '3px', background: '#2B2724', overflow: 'hidden' }}>
                      <div style={{ width: `${Math.round((mediaProgressMap()[media.id] ?? 0) * 100)}%`, height: '100%', background: '#FF6A1A' }}></div>
                    </div>
                  </div>
                </Show>
                <Show when={media.status === 'error'}>
                  <span style={{ 'font-size': '12px', color: '#E28B86', padding: '0 8px', 'text-align': 'center' }}>Error al optimizar</span>
                </Show>
                <Show when={inUse(media)}>
                  <span data-in-use style={{ position: 'absolute', top: '6px', right: '7px', padding: '2px 8px', 'border-radius': '999px', background: '#FF6A1A', color: '#131110', 'font-size': '10px', 'font-weight': '800' }}>
                    EN USO
                  </span>
                </Show>
                {/* lo que está al aire no se elimina (lo que se está optimizando sí: la conversión se descarta) */}
                <Show when={!inUse(media)}>
                  <button
                    data-media-delete
                    title="Eliminar de esta computadora (no se borra de la nube ni de la otra compu)"
                    onClick={(e) => {
                      e.stopPropagation();
                      confirmThen(`media:${media.id}`, () => void removeMedia(media));
                    }}
                    style={{
                      position: 'absolute',
                      top: '5px',
                      right: '5px',
                      'min-width': '22px',
                      height: '22px',
                      padding: confirming() === `media:${media.id}` ? '0 8px' : '0',
                      'border-radius': '999px',
                      border: 'none',
                      background: confirming() === `media:${media.id}` ? '#B3261E' : 'rgba(0,0,0,0.7)',
                      color: '#FFFFFF',
                      'font-size': '11px',
                      'font-weight': '700',
                      cursor: 'pointer',
                      'font-family': 'inherit',
                    }}
                  >
                    {confirming() === `media:${media.id}` ? '¿Eliminar?' : '✕'}
                  </button>
                </Show>
                <Show when={media.localOnly}>
                  <span
                    data-local-only
                    title="Supera el límite de subida del plan gratuito de Supabase (50 MB por archivo): está disponible solo en esta computadora. Con un plan mayor se podrá subir."
                    style={{ position: 'absolute', top: '6px', left: '7px', padding: '2px 8px', 'border-radius': '999px', background: 'rgba(0,0,0,0.75)', border: '1px solid #5C554D', color: '#C9C2B8', 'font-size': '10px', 'font-weight': '700' }}
                  >
                    SOLO LOCAL
                  </span>
                </Show>
                <Show when={media.tags}>
                  <span data-thumb-tags style={{ position: 'absolute', bottom: '26px', left: '7px', 'max-width': 'calc(100% - 14px)', 'box-sizing': 'border-box', padding: '1px 8px', 'border-radius': '999px', background: 'rgba(0,0,0,0.75)', color: '#FFB98C', 'font-size': '11px', 'font-weight': '700', overflow: 'hidden', 'text-overflow': 'ellipsis', 'white-space': 'nowrap' }}>
                    {splitTags(media.tags).join(' · ')}
                  </span>
                </Show>
                <span style={{ position: 'absolute', bottom: '6px', left: '8px', right: '8px', 'font-size': '12px', 'font-weight': '600', color: '#FFFFFF', 'text-shadow': '0 1px 4px rgba(0,0,0,0.9)', overflow: 'hidden', 'text-overflow': 'ellipsis', 'white-space': 'nowrap' }}>
                  {media.originalName}
                </span>
              </div>
            )}
          </For>
          <Show when={visible().length > 0}>
            <span data-media-drag-tip style={{ 'flex-basis': '100%', 'font-size': '12px', color: '#6E675E', 'padding-top': '2px' }}>
              También podés arrastrar archivos acá.
            </span>
          </Show>
        </div>
        </div>

        {/* Derecha: la hora, en su columna (se estira y se contrae igual que las carpetas) */}
        <div style={splitter}>
          <Show when={clockOpen() && !optionsOpen()}>
            <div data-clock-resize title="Arrastrá para agrandar o achicar" {...clockResize} style={grip}></div>
          </Show>
        </div>
        <Show when={optionsOpen()}>
          <MediaOptions order={order()} onApply={applyOptions} onClose={() => setOptionsOpen(false)} />
        </Show>
        <Show when={!optionsOpen()}>
        <Show
          when={clockOpen()}
          fallback={
            <div style={collapsedStrip}>
              <button data-clock-toggle title="Mostrar la hora" style={collapseButton} onClick={() => setClockOpen(1)}>◂</button>
            </div>
          }
        >
          <div data-clock-panel style={{ 'box-sizing': 'border-box', width: `${clockWidth()}px`, 'flex-shrink': '0', display: 'flex', 'flex-direction': 'column', padding: '4px 12px 10px 8px', 'min-height': '0' }}>
            <div style={sideHeader}>
              <button data-clock-toggle title="Contraer la hora" style={collapseButton} onClick={() => setClockOpen(0)}>▸</button>
              <span style={sideLabelRight}>HORA</span>
            </div>
            <div style={{ flex: '1', display: 'flex', 'align-items': 'center', 'justify-content': 'center', 'min-height': '0' }}>
              {/* el tamaño sigue al ancho de la columna */}
              <span data-operator-clock style={{ 'font-size': `${Math.round(clockWidth() / 4)}px`, 'font-weight': '700', 'font-variant-numeric': 'tabular-nums', 'line-height': '1' }}>
                {now()}
              </span>
            </div>
          </div>
        </Show>
        </Show>
      </div>
      <Show when={sortMenu()} keyed>
        {(at) => (
          <SortMenu
            x={at.x}
            y={at.y}
            onSort={() => {
              setSortMenu(null);
              setSorting(true);
            }}
            onClose={() => setSortMenu(null)}
          />
        )}
      </Show>
      <Show when={sorting()}>
        <MediaSorter
          title={kind() === 'video' ? 'Ordenar videos' : 'Ordenar imágenes'}
          items={sortMedia(items() ?? [], order())}
          folders={folders() ?? []}
          onClose={() => setSorting(false)}
        />
      </Show>
      <Show when={menu()} keyed>
        {(open) => (
          <MediaMenu
            x={open.x}
            y={open.y}
            name={open.media.originalName}
            tags={splitTags(open.media.tags)}
            knownTags={tags()}
            onAccept={(chosen) => void acceptMenu(open.media, chosen)}
            onClose={() => setMenu(null)}
          />
        )}
      </Show>
    </div>
  );
}
