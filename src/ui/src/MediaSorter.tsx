import { For, Show, createSignal, onCleanup } from 'solid-js';
import { mediaThumb, sendMedia } from './lib/api';
import { useEscape } from './lib/escape';
import { uiZoom } from './lib/zoom';

interface SortItem {
  id: string;
  hash: string;
  kind: string;
  originalName: string;
  file: string | null;
  status: string;
  folderId: string | null;
}
interface Folder {
  id: string;
  name: string;
}

const NONE = 'none'; // "Sin carpeta"
const button = { height: '36px', padding: '0 14px', 'border-radius': '8px', background: '#1E1B18', border: '1px solid #38332E', color: '#F4F1EC', 'font-size': '14px', 'font-weight': '600', cursor: 'pointer', 'font-family': 'inherit' } as const;

/** Clic en «Videos» o «Imágenes»: un menú con una sola opción (pedido del dueño, 2026-12-26). */
export function SortMenu(props: { x: number; y: number; onSort: () => void; onClose: () => void }) {
  useEscape(() => props.onClose());
  // tocar afuera lo cierra, y ese toque igual hace lo suyo (elegir un fondo no espera un segundo clic)
  let root!: HTMLButtonElement;
  const outside = (e: PointerEvent) => {
    if (!root.contains(e.target as Node)) props.onClose();
  };
  document.addEventListener('pointerdown', outside, true);
  onCleanup(() => document.removeEventListener('pointerdown', outside, true));
  return (
    <button
      ref={root}
      data-sort-open
      onClick={() => props.onSort()}
      onContextMenu={(e) => e.preventDefault()}
      style={{ ...button, position: 'fixed', 'z-index': '45', left: `${props.x / uiZoom()}px`, bottom: `${(window.innerHeight - props.y) / uiZoom() + 4}px`, height: '40px', 'min-width': '150px', 'text-align': 'left', background: '#1B1917', border: '1px solid #4A443D', 'box-shadow': '0 12px 32px rgba(0,0,0,0.6)' }}
    >
      Ordenar
    </button>
  );
}

/**
 * Ventana para ordenar en carpetas: carpetas a la izquierda, archivos a la derecha. Se eligen varios
 * recuadrándolos con el clic derecho apretado (o desde un hueco, con cualquiera) y se arrastran juntos.
 */
export function MediaSorter(props: { title: string; items: SortItem[]; folders: Folder[]; onClose: () => void }) {
  const [open, setOpen] = createSignal<string | null>(null); // null = todos
  const [picked, setPicked] = createSignal<ReadonlySet<string>>(new Set());
  const [box, setBox] = createSignal<{ left: number; top: number; width: number; height: number } | null>(null);
  const [ghost, setGhost] = createSignal<{ x: number; y: number } | null>(null);
  const [target, setTarget] = createSignal<string | null>(null);
  const [renaming, setRenaming] = createSignal<string | null>(null);
  const [notice, setNotice] = createSignal('');
  let grid!: HTMLDivElement;
  useEscape(() => props.onClose());

  const inFolder = (item: SortItem, id: string | null) => id === null || (item.folderId ?? NONE) === id;
  const visible = () => props.items.filter((item) => inFolder(item, open()));
  const count = (id: string | null) => props.items.filter((item) => inFolder(item, id)).length;
  const folderName = (id: string | null) => props.folders.find((f) => f.id === id)?.name;
  const chosen = () => props.items.filter((item) => picked().has(item.id));
  const openFolder = (id: string | null) => {
    setOpen(id);
    setPicked(new Set<string>()); // nunca se mueve algo que no está a la vista
  };

  const move = async (folder: string) => {
    const items = chosen().filter((item) => !inFolder(item, folder));
    const folderId = folder === NONE ? null : folder;
    if (items.length === 0) return; // ya estaban ahí
    const { ok } = await sendMedia('POST', 'move', { ids: items.map((item) => item.id), folderId });
    const name = folderName(folderId) ?? 'Sin carpeta';
    setNotice(!ok ? 'No se pudieron mover. Probá de nuevo.' : `${items.length === 1 ? 'Se movió 1' : `Se movieron ${items.length}`} a «${name}».`);
    setPicked(new Set<string>());
  };

  // --- elegir y arrastrar ---
  let press: { x: number; y: number; id: string | undefined; scroll: number; moved: boolean; drag: boolean; add: boolean; base: ReadonlySet<string> } | null = null;

  const down = (e: PointerEvent) => {
    if (e.button !== 0 && e.button !== 2) return;
    // la barra para desplazar sigue siendo la barra
    if (e.target === grid && e.clientX > grid.getBoundingClientRect().left + grid.clientWidth * uiZoom()) return;
    const id = (e.target as HTMLElement).closest<HTMLElement>('[data-sort-item]')?.dataset.sortItem;
    const add = e.ctrlKey || e.shiftKey;
    grid.setPointerCapture(e.pointerId);
    press = { x: e.clientX, y: e.clientY, id, scroll: grid.scrollTop, moved: false, add, base: add ? picked() : new Set(), drag: id !== undefined && (e.button === 0 || picked().has(id)) };
  };
  const drag = (e: PointerEvent) => {
    if (!press) return;
    if (!press.moved && Math.hypot(e.clientX - press.x, e.clientY - press.y) < 5) return;
    if (!press.moved && press.drag && !picked().has(press.id!)) setPicked(new Set([press.id!]));
    press.moved = true;
    if (press.drag) {
      setGhost({ x: e.clientX / uiZoom(), y: e.clientY / uiZoom() });
      const over = document.elementFromPoint(e.clientX, e.clientY)?.closest<HTMLElement>('[data-sort-folder]');
      setTarget(over?.dataset.sortFolder ?? null);
      return;
    }
    // el recuadro queda pegado a donde empezó, aunque se desplace la lista con la rueda
    const fromY = press.y - (grid.scrollTop - press.scroll) * uiZoom();
    const left = Math.min(press.x, e.clientX), right = Math.max(press.x, e.clientX);
    const top = Math.min(fromY, e.clientY), bottom = Math.max(fromY, e.clientY);
    const inside = [...grid.querySelectorAll<HTMLElement>('[data-sort-item]')].filter((el) => {
      const r = el.getBoundingClientRect();
      return r.left < right && r.right > left && r.top < bottom && r.bottom > top;
    });
    setPicked(new Set([...press.base, ...inside.map((el) => el.dataset.sortItem!)]));
    const area = grid.getBoundingClientRect();
    const shownTop = Math.max(top, area.top), shownBottom = Math.min(bottom, area.bottom);
    const shownLeft = Math.max(left, area.left), shownRight = Math.min(right, area.right);
    setBox({ left: shownLeft / uiZoom(), top: shownTop / uiZoom(), width: Math.max(0, shownRight - shownLeft) / uiZoom(), height: Math.max(0, shownBottom - shownTop) / uiZoom() });
  };
  const cancel = () => {
    press = null;
    setBox(null);
    setGhost(null);
    setTarget(null);
  };
  const up = () => {
    if (!press) return;
    const { moved, id, drag: dragged, add } = press;
    const folder = target();
    cancel();
    if (moved) {
      if (dragged && folder) void move(folder);
      return;
    }
    // clic suelto: marca o desmarca ese; en un hueco, desmarca todo
    if (id === undefined) {
      if (!add) setPicked(new Set<string>());
      return;
    }
    const next = new Set(picked());
    if (!next.delete(id)) next.add(id);
    setPicked(next);
  };

  // --- carpetas ---
  const addFolder = async () => {
    const response = await sendMedia('POST', 'folders', { name: 'Nueva carpeta' });
    if (response.ok) setRenaming(((await response.json()) as Folder).id);
  };
  const rename = (folder: Folder, value: string) => {
    if (renaming() !== folder.id) return; // Enter + blur: una sola vez
    setRenaming(null);
    const name = value.trim();
    if (name && name !== folder.name) void sendMedia('PUT', `folders/${folder.id}`, { name });
  };
  const row = (id: string | null) => ({
    display: 'flex', 'align-items': 'center', gap: '8px', 'min-height': '42px', padding: '0 10px', 'border-radius': '8px', cursor: 'pointer', 'font-size': '15px', 'flex-shrink': '0',
    'font-weight': open() === id ? '700' : '500',
    color: open() === id ? '#FFB98C' : '#F4F1EC',
    background: id !== null && target() === id ? 'rgba(255,106,26,0.3)' : open() === id ? 'rgba(255,106,26,0.12)' : 'transparent',
    border: id !== null && target() === id ? '1px dashed #FF6A1A' : '1px solid transparent',
  }) as const;
  const amount = { 'font-size': '13px', color: '#A39B90', 'font-variant-numeric': 'tabular-nums' } as const;
  const ellipsis = { flex: '1', 'min-width': '0', overflow: 'hidden', 'text-overflow': 'ellipsis', 'white-space': 'nowrap' } as const;

  return (
    <div
      onContextMenu={(e) => e.preventDefault()}
      style={{ position: 'fixed', inset: '0', 'z-index': '46', background: 'rgba(0,0,0,0.6)', display: 'flex', 'align-items': 'center', 'justify-content': 'center' }}
    >
      <div
        data-sorter
        role="dialog"
        aria-label={props.title}
        style={{ 'box-sizing': 'border-box', width: 'min(1240px, 96%)', height: 'min(820px, 94%)', display: 'flex', 'flex-direction': 'column', gap: '12px', padding: '18px 20px', background: '#1B1917', border: '1px solid #38332E', 'border-radius': '14px', color: '#F4F1EC' }}
      >
        <div style={{ display: 'flex', 'align-items': 'center', gap: '16px' }}>
          <span style={{ 'font-size': '20px', 'font-weight': '700' }}>{props.title}</span>
          <span style={{ ...ellipsis, 'font-size': '14px', color: '#A39B90' }}>
            Mantené apretado el clic derecho y recuadrá varios. Después arrastralos a una carpeta.
          </span>
          <button data-sorter-close onClick={() => props.onClose()} style={button}>Cerrar</button>
        </div>
        <div style={{ flex: '1', 'min-height': '0', display: 'flex', gap: '14px' }}>
          <div data-sorter-folders style={{ 'box-sizing': 'border-box', width: '270px', 'flex-shrink': '0', display: 'flex', 'flex-direction': 'column', gap: '2px', padding: '8px', 'overflow-y': 'auto', background: '#131110', 'border-radius': '10px' }}>
            <div data-sort-all onClick={() => openFolder(null)} style={row(null)}>
              <span style={ellipsis}>Todos</span>
              <span style={amount}>{count(null)}</span>
            </div>
            <div data-sort-folder={NONE} onClick={() => openFolder(NONE)} style={row(NONE)}>
              <span style={ellipsis}>Sin carpeta</span>
              <span style={amount}>{count(NONE)}</span>
            </div>
            <For each={props.folders}>
              {(folder) => (
                <div data-sort-folder={folder.id} onClick={() => openFolder(folder.id)} style={row(folder.id)}>
                  <span>{open() === folder.id || target() === folder.id ? '📂' : '📁'}</span>
                  <Show
                    when={renaming() === folder.id}
                    fallback={<span title={`${folder.name} (doble clic para cambiar el nombre)`} onDblClick={() => setRenaming(folder.id)} style={ellipsis}>{folder.name}</span>}
                  >
                    <input
                      data-sort-folder-input
                      ref={(el) => setTimeout(() => { el.focus(); el.select(); })}
                      value={folder.name}
                      maxLength={60}
                      onClick={(e) => e.stopPropagation()}
                      onKeyDown={(e) => {
                        if (e.key === 'Enter') rename(folder, e.currentTarget.value);
                        if (e.key === 'Escape') {
                          e.stopPropagation();
                          setRenaming(null);
                        }
                      }}
                      onBlur={(e) => rename(folder, e.currentTarget.value)}
                      style={{ flex: '1', 'min-width': '0', height: '28px', background: '#1E1B18', border: '1px solid #FF6A1A', 'border-radius': '6px', color: '#F4F1EC', 'font-size': '15px', padding: '0 6px', 'font-family': 'inherit' }}
                    />
                  </Show>
                  <span style={amount}>{count(folder.id)}</span>
                </div>
              )}
            </For>
            <button data-sort-folder-add onClick={() => void addFolder()} style={{ ...button, 'margin-top': '6px', 'flex-shrink': '0', background: 'transparent', border: '1px dashed #4A443D', color: '#A39B90' }}>+ Carpeta</button>
          </div>
          <div
            ref={grid}
            data-sorter-grid
            onPointerDown={down}
            onPointerMove={drag}
            onPointerUp={up}
            onPointerCancel={cancel}
            style={{ flex: '1', 'min-width': '0', display: 'flex', 'flex-wrap': 'wrap', 'align-content': 'flex-start', gap: '12px', padding: '4px', 'overflow-y': 'auto', 'user-select': 'none', cursor: ghost() ? 'grabbing' : 'default' }}
          >
            <Show when={visible().length === 0}>
              <span style={{ 'font-size': '14px', color: '#A39B90', padding: '12px' }}>Acá no hay nada. Elegí en «Todos» y arrastrá a esta carpeta.</span>
            </Show>
            <For each={visible()}>
              {(item) => {
                const on = () => picked().has(item.id);
                return (
                  <div
                    data-sort-item={item.id}
                    aria-selected={on()}
                    title={item.originalName}
                    style={{ position: 'relative', 'box-sizing': 'border-box', width: '168px', height: '95px', 'flex-shrink': '0', overflow: 'hidden', 'border-radius': '9px', background: '#131110', border: on() ? '3px solid #FF6A1A' : '1px solid #2B2724', opacity: ghost() && on() ? '0.45' : '1' }}
                  >
                    <Show when={item.status === 'ready'}>
                      <img src={mediaThumb(item)} alt="" loading="lazy" draggable={false} style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': 'cover' }} />
                    </Show>
                    <Show when={open() === null && folderName(item.folderId)}>
                      <span data-sort-item-folder style={{ position: 'absolute', top: '5px', left: '5px', 'max-width': 'calc(100% - 26px)', padding: '1px 8px', 'border-radius': '999px', background: 'rgba(0,0,0,0.78)', color: '#FFB98C', 'font-size': '11px', 'font-weight': '700', overflow: 'hidden', 'text-overflow': 'ellipsis', 'white-space': 'nowrap' }}>{folderName(item.folderId)}</span>
                    </Show>
                    <span style={{ position: 'absolute', bottom: '5px', left: '7px', right: '7px', 'font-size': '12px', 'font-weight': '600', 'text-shadow': '0 1px 4px rgba(0,0,0,0.9)', overflow: 'hidden', 'text-overflow': 'ellipsis', 'white-space': 'nowrap' }}>{item.originalName}</span>
                  </div>
                );
              }}
            </For>
          </div>
        </div>
        <div style={{ display: 'flex', 'align-items': 'center', 'min-height': '24px' }}>
          <span data-sorter-status role="status" style={{ 'font-size': '14px', 'font-weight': '600', color: picked().size > 0 ? '#FFB98C' : '#A39B90', 'white-space': 'nowrap' }}>
            {picked().size > 0 ? `${picked().size} ${picked().size === 1 ? 'elegido' : 'elegidos'}` : notice() || 'Nada elegido'}
          </span>
        </div>
      </div>
      <Show when={box()}>
        <div data-sorter-box style={{ position: 'fixed', left: `${box()!.left}px`, top: `${box()!.top}px`, width: `${box()!.width}px`, height: `${box()!.height}px`, 'box-sizing': 'border-box', border: '1px solid #FF6A1A', background: 'rgba(255,106,26,0.15)', 'pointer-events': 'none' }}></div>
      </Show>
      <Show when={ghost()}>
        <div data-sorter-ghost style={{ position: 'fixed', left: `${ghost()!.x + 14}px`, top: `${ghost()!.y + 10}px`, padding: '6px 12px', 'border-radius': '999px', background: '#FF6A1A', color: '#131110', 'font-size': '14px', 'font-weight': '700', 'pointer-events': 'none' }}>
          {picked().size === 1 ? 'Mover 1' : `Mover ${picked().size}`}
        </div>
      </Show>
    </div>
  );
}
