import { For, Show, createSignal } from 'solid-js';
import type { JSX } from 'solid-js';
import { useEscape } from './lib/escape';
import { hasTag, mediaOrders, toggleTag } from './lib/mediaOrder';
import type { MediaOrder } from './lib/mediaOrder';
import { uiZoom } from './lib/zoom';

export type MediaScope = 'both' | 'video' | 'image';

const scopes: ReadonlyArray<readonly [MediaScope, string]> = [
  ['both', 'Videos e imágenes'],
  ['video', 'Solo videos'],
  ['image', 'Solo imágenes'],
];

const heading = { 'font-size': '11px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#A39B90', 'margin-bottom': '4px' } as const;
const option = { display: 'flex', 'align-items': 'center', gap: '8px', 'min-height': '28px', 'font-size': '14px', color: '#F4F1EC', cursor: 'pointer' } as const;
const button = { height: '36px', padding: '0 14px', 'border-radius': '8px', 'font-size': '14px', 'font-weight': '700', cursor: 'pointer', 'font-family': 'inherit' } as const;
const primary = { ...button, background: '#FF6A1A', border: 'none', color: '#131110' };
const secondary = { ...button, background: '#1E1B18', border: '1px solid #38332E', color: '#F4F1EC' };

function Radios<T extends string | null>(props: {
  name: string;
  label: string;
  options: ReadonlyArray<readonly [T, string]>;
  value: T;
  onChange: (value: T) => void;
}) {
  return (
    <div role="radiogroup" aria-label={props.label} style={{ flex: '1', 'min-width': '0' }}>
      <div style={heading}>{props.label}</div>
      <For each={props.options}>
        {([key, text]) => (
          <label style={option}>
            <input
              type="radio"
              name={props.name}
              value={key ?? ''}
              checked={props.value === key}
              onChange={() => props.onChange(key)}
              style={{ 'accent-color': '#FF6A1A', margin: '0', 'flex-shrink': '0' }}
            />
            <span style={{ overflow: 'hidden', 'text-overflow': 'ellipsis', 'white-space': 'nowrap' }} title={text}>{text}</span>
          </label>
        )}
      </For>
    </div>
  );
}

/** Ocupa el lugar de la hora. Nada cambia hasta "Aplicar cambios" (pedido del dueño, 2026-12-20). */
export function MediaOptions(props: { order: MediaOrder; onApply: (order: MediaOrder, scope: MediaScope) => void; onClose: () => void }) {
  const [order, setOrder] = createSignal(props.order);
  const [scope, setScope] = createSignal<MediaScope>('both');
  useEscape(() => props.onClose());
  return (
    <div data-media-options style={{ 'box-sizing': 'border-box', width: '370px', 'flex-shrink': '0', display: 'flex', 'flex-direction': 'column', gap: '8px', padding: '8px 12px 10px 12px', 'min-height': '0' }}>
      <div style={{ flex: '1', 'min-height': '0', 'overflow-y': 'auto', display: 'flex', gap: '12px' }}>
        <Radios name="media-order" label="ORDENAR" options={mediaOrders} value={order()} onChange={setOrder} />
        <Radios name="media-scope" label="APLICAR A" options={scopes} value={scope()} onChange={setScope} />
      </div>
      <button data-media-options-apply onClick={() => props.onApply(order(), scope())} style={{ ...primary, 'flex-shrink': '0' }}>
        Aplicar cambios
      </button>
    </div>
  );
}

const MENU_WIDTH = 320;
const MENU_HEIGHT = 440;

/** Clic derecho en una miniatura: carpeta y etiquetas. Recién al aceptar se guarda. */
export function MediaMenu(props: {
  x: number;
  y: number;
  name: string;
  folders: ReadonlyArray<{ id: string; name: string }>;
  folderId: string | null;
  tags: string[];
  knownTags: string[];
  onAccept: (folderId: string | null, tags: string[]) => void;
  onClose: () => void;
}) {
  const [folderId, setFolderId] = createSignal(props.folderId);
  const [tags, setTags] = createSignal(props.tags);
  const [typed, setTyped] = createSignal('');
  useEscape(() => props.onClose());

  const known = () => [...props.knownTags, ...tags().filter((t) => !hasTag(props.knownTags, t))];
  // lo escrito y no agregado también cuenta: nadie espera perderlo al tocar Aceptar
  const withTyped = () => (hasTag(tags(), typed().trim()) ? tags() : toggleTag(tags(), typed(), known()));
  const addTyped = () => {
    setTags(withTyped());
    setTyped('');
  };

  // el mouse viene en px de ventana; el menú crece hacia arriba y nunca se sale
  const place = (): JSX.CSSProperties => {
    const width = window.innerWidth / uiZoom();
    const height = window.innerHeight / uiZoom();
    return {
      left: `${Math.max(8, Math.min(props.x / uiZoom(), width - MENU_WIDTH - 8))}px`,
      bottom: `${Math.max(8, Math.min(height - props.y / uiZoom(), height - MENU_HEIGHT - 8))}px`,
      'max-height': `${Math.min(MENU_HEIGHT, height - 16)}px`,
    };
  };

  return (
    <div
      data-media-menu-backdrop
      onClick={(e) => e.target === e.currentTarget && props.onClose()}
      onContextMenu={(e) => {
        e.preventDefault();
        if (e.target === e.currentTarget) props.onClose();
      }}
      style={{ position: 'fixed', inset: '0', 'z-index': '45' }}
    >
      <div
        data-media-menu
        role="dialog"
        aria-label={`Ordenar ${props.name}`}
        style={{ position: 'absolute', ...place(), width: `${MENU_WIDTH}px`, 'box-sizing': 'border-box', display: 'flex', 'flex-direction': 'column', gap: '10px', padding: '14px', background: '#1B1917', border: '1px solid #4A443D', 'border-radius': '12px', 'box-shadow': '0 12px 32px rgba(0,0,0,0.6)' }}
      >
        <div title={props.name} style={{ 'font-size': '14px', 'font-weight': '700', overflow: 'hidden', 'text-overflow': 'ellipsis', 'white-space': 'nowrap', 'flex-shrink': '0' }}>{props.name}</div>
        <div style={{ 'min-height': '56px', 'overflow-y': 'auto' }}>
          <Radios
            name="media-folder"
            label="MOVER A CARPETA"
            options={[[null, 'Sin carpeta'] as const, ...props.folders.map((f) => [f.id, f.name] as const)]}
            value={folderId()}
            onChange={setFolderId}
          />
        </div>
        <div style={{ 'flex-shrink': '0' }}>
          <div style={heading}>ETIQUETAS</div>
          <Show when={known().length > 0}>
            <div style={{ display: 'flex', 'flex-wrap': 'wrap', gap: '6px', 'max-height': '92px', 'overflow-y': 'auto', 'margin-bottom': '8px' }}>
              <For each={known()}>
                {(tag) => <TagChip tag={tag} on={hasTag(tags(), tag)} onClick={() => setTags(toggleTag(tags(), tag, known()))} />}
              </For>
            </div>
          </Show>
          <div style={{ display: 'flex', gap: '6px' }}>
            <input
              data-media-tag-input
              aria-label="Etiqueta nueva"
              placeholder="Nueva: rápido, lento…"
              maxLength={30}
              value={typed()}
              onInput={(e) => setTyped(e.currentTarget.value)}
              onKeyDown={(e) => e.key === 'Enter' && addTyped()}
              style={{ flex: '1', 'min-width': '0', height: '34px', padding: '0 10px', 'border-radius': '8px', background: '#131110', border: '1px solid #38332E', color: '#F4F1EC', 'font-size': '14px', 'font-family': 'inherit' }}
            />
            <button data-media-tag-add onClick={addTyped} style={{ ...secondary, height: '34px' }}>Agregar</button>
          </div>
        </div>
        <div style={{ display: 'flex', gap: '8px', 'justify-content': 'flex-end', 'flex-shrink': '0' }}>
          <button data-media-menu-cancel onClick={() => props.onClose()} style={secondary}>Cancelar</button>
          <button data-media-menu-accept onClick={() => props.onAccept(folderId(), withTyped())} style={primary}>Aceptar</button>
        </div>
      </div>
    </div>
  );
}

export function TagChip(props: { tag: string; on: boolean; onClick: () => void }) {
  return (
    <button
      data-media-tag={props.tag}
      aria-pressed={props.on}
      onClick={() => props.onClick()}
      style={{ height: '28px', padding: '0 12px', 'border-radius': '999px', background: props.on ? '#FF6A1A' : '#1E1B18', border: `1px solid ${props.on ? '#FF6A1A' : '#4A443D'}`, color: props.on ? '#131110' : '#F4F1EC', 'font-size': '13px', 'font-weight': '600', cursor: 'pointer', 'font-family': 'inherit' }}
    >
      {props.tag}
    </button>
  );
}
