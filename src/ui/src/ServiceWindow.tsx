import { For, Show, createEffect, createSignal, onCleanup, onMount } from 'solid-js';
import { post } from './lib/api';
import { useEscape } from './lib/escape';
import { projectionState } from './lib/state';

export interface ServiceItem {
  id: string;
  kind: string;
  refId: string | null;
  title: string;
}

const small = {
  height: '28px',
  padding: '0 10px',
  'border-radius': '8px',
  background: '#1E1B18',
  border: '1px solid #38332E',
  color: '#A39B90',
  'font-size': '13px',
  'font-weight': '600',
  cursor: 'pointer',
  'font-family': 'inherit',
};

const SLIDE_MS = 200;

// SERVICIO: sale de izquierda a derecha sobre la zona de las letras, desde las pestañas hasta la mitad
// (pedido del dueño, 2026-12-26; antes era una ventana suelta). La mitad de abajo queda libre.
// Al cerrar sigue montado lo que tarda en esconderse.
export function ServiceDrawer(props: { open: boolean; items: ServiceItem[]; onPick: (item: ServiceItem) => void; onClose: () => void }) {
  const [mounted, setMounted] = createSignal(props.open);
  createEffect(() => {
    if (props.open) return void setMounted(true);
    const timer = setTimeout(() => setMounted(false), SLIDE_MS);
    onCleanup(() => clearTimeout(timer));
  });
  return (
    <Show when={mounted()}>
      <ServicePanel {...props} />
    </Show>
  );
}

function ServicePanel(props: { open: boolean; items: ServiceItem[]; onPick: (item: ServiceItem) => void; onClose: () => void }) {
  useEscape(() => props.onClose());
  const state = projectionState;
  // arranca escondido a la izquierda y recién ahí sale: si no, aparecería de golpe
  let box!: HTMLDivElement;
  const [placed, setPlaced] = createSignal(false);
  onMount(() => {
    void box.offsetWidth;
    setPlaced(true);
  });

  const [confirmClear, setConfirmClear] = createSignal(false);
  const clearService = () => {
    if (!confirmClear()) {
      setConfirmClear(true);
      setTimeout(() => setConfirmClear(false), 3000);
      return;
    }
    setConfirmClear(false);
    void post('service/clear');
  };
  const [dragId, setDragId] = createSignal<string | null>(null);
  const dropOn = (targetId: string) => {
    const from = dragId();
    if (!from || from === targetId) return;
    const ids = props.items.map((i) => i.id).filter((id) => id !== from);
    ids.splice(ids.findIndex((id) => id === targetId), 0, from);
    void post('service/reorder', { ids });
  };
  const isLive = (item: ServiceItem) =>
    item.refId !== null && [item.refId, `pptx:${item.refId}`, `deck:${item.refId}`].includes(state()?.itemId ?? '');
  const clearStyle = () => ({ ...small, color: confirmClear() ? '#FF6A1A' : '#A39B90' });

  return (
    <div
      ref={box}
      data-service-window
      style={{
        position: 'absolute',
        left: '0',
        top: '52px', // debajo de las pestañas
        bottom: '50%',
        width: '300px',
        'max-width': '90%',
        transform: props.open && placed() ? 'none' : 'translateX(-100%)',
        'pointer-events': props.open ? 'auto' : 'none',
        transition: matchMedia('(prefers-reduced-motion: reduce)').matches ? 'none' : `transform ${SLIDE_MS}ms ease-out`,
        'box-sizing': 'border-box',
        overflow: 'hidden',
        'z-index': '20',
        display: 'flex',
        'flex-direction': 'column',
        background: '#1B1917',
        border: '1px solid #4A443D',
        'border-width': '0 1px 1px 0',
        'border-radius': '0 0 12px 0',
        'box-shadow': '8px 10px 28px rgba(0,0,0,0.5)',
      }}
    >
      <div
        data-service-title
        style={{ display: 'flex', 'align-items': 'center', gap: '8px', padding: '8px 8px 8px 14px', 'border-bottom': '1px solid #2B2724', 'flex-shrink': '0' }}
      >
        <span style={{ flex: '1', 'font-size': '13px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#A39B90' }}>SERVICIO</span>
        <button data-clear-service style={clearStyle()} onClick={clearService}>
          {confirmClear() ? '¿Vaciar todo?' : 'Vaciar'}
        </button>
        <button data-service-close title="Cerrar (se vuelve a abrir con el botón Servicio)" style={small} onClick={props.onClose}>
          ✕
        </button>
      </div>
      <div style={{ display: 'flex', 'flex-direction': 'column', gap: '4px', padding: '8px', 'overflow-y': 'auto', flex: '1', 'min-height': '0' }}>
        <Show when={props.items.length === 0}>
          <span style={{ 'font-size': '13px', color: '#6E675E', padding: '8px 6px', 'line-height': '1.5' }}>
            Vacío. Agregá canciones o diapositivas con el "+" de cada una.
          </span>
        </Show>
        <For each={props.items}>
          {(item) => (
            <div
              data-service-item
              draggable={true}
              onDragStart={() => setDragId(item.id)}
              onDragOver={(e) => e.preventDefault()}
              onDrop={() => dropOn(item.id)}
              onClick={() => props.onPick(item)}
              style={{
                display: 'flex',
                'align-items': 'center',
                gap: '10px',
                'min-height': '34px',
                padding: '0 10px',
                'border-radius': '9px',
                background: isLive(item) ? 'rgba(255,106,26,0.12)' : '#211E1B',
                border: isLive(item) ? '1px solid rgba(255,106,26,0.4)' : '1px solid transparent',
                cursor: 'pointer',
                'flex-shrink': '0',
              }}
            >
              <span style={{ flex: '1', 'font-size': '14px', 'font-weight': isLive(item) ? '600' : '500', color: isLive(item) ? '#FFB98C' : '#F4F1EC', overflow: 'hidden', 'text-overflow': 'ellipsis', 'white-space': 'nowrap' }}>
                {item.title}
              </span>
              <button
                data-remove-item
                title="Quitar del servicio"
                onClick={(e) => {
                  e.stopPropagation();
                  void fetch(`/api/service/${item.id}`, { method: 'DELETE' });
                }}
                style={{ background: 'none', border: 'none', color: '#8A8279', cursor: 'pointer', 'font-size': '16px', 'font-family': 'inherit' }}
              >
                ×
              </button>
            </div>
          )}
        </For>
      </div>
    </div>
  );
}
