import { For, Show, createSignal, onCleanup } from 'solid-js';
import { post } from './lib/api';
import { dragMove } from './lib/drag';
import { useEscape } from './lib/escape';
import { leftWidth, serviceHeight, serviceWidth, serviceX, serviceY, setServiceHeight, setServiceWidth, setServiceX, setServiceY } from './lib/prefs';
import { projectionState } from './lib/state';
import { uiZoom } from './lib/zoom';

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

// SERVICIO como ventana flotante: queda encima de la pantalla sin bloquear nada (se sigue
// operando todo lo demás con ella abierta). Se mueve desde su barra de título y se estira
// desde su esquina inferior derecha; posición y tamaño se recuerdan en cada compu.
export function ServiceWindow(props: { items: ServiceItem[]; onPick: (item: ServiceItem) => void; onClose: () => void }) {
  useEscape(() => props.onClose());
  const state = projectionState;
  let box!: HTMLDivElement;

  // la primera vez aparece al lado de la columna izquierda, debajo de las pestañas
  const x = () => (serviceX() >= 0 ? serviceX() : leftWidth() + 16);
  const y = () => (serviceY() >= 0 ? serviceY() : 124);
  const move = dragMove({
    get: () => ({ x: box.offsetLeft, y: box.offsetTop }),
    set: (left, top) => {
      // nunca queda fuera de la ventana: siempre se puede volver a agarrar
      const width = window.innerWidth / uiZoom();
      const height = window.innerHeight / uiZoom();
      setServiceX(Math.round(Math.max(0, Math.min(width - 120, left))));
      setServiceY(Math.round(Math.max(0, Math.min(height - 48, top))));
    },
  });
  // el tamaño lo cambia el navegador (CSS resize): se guarda cuando cambia
  const observer = new ResizeObserver(() => {
    if (!box.offsetWidth) return;
    setServiceWidth(box.offsetWidth);
    setServiceHeight(box.offsetHeight);
  });
  queueMicrotask(() => box && observer.observe(box));
  onCleanup(() => observer.disconnect());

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
        position: 'fixed',
        left: `min(${x()}px, calc(100% - 120px))`,
        top: `min(${y()}px, calc(100% - 48px))`,
        width: `${serviceWidth()}px`,
        height: `${serviceHeight()}px`,
        'min-width': '240px',
        'min-height': '130px',
        'max-width': '90%',
        'max-height': '90%',
        'box-sizing': 'border-box',
        resize: 'both',
        overflow: 'hidden',
        'z-index': '30',
        display: 'flex',
        'flex-direction': 'column',
        background: '#1B1917',
        border: '1px solid #4A443D',
        'border-radius': '12px',
        'box-shadow': '0 14px 44px rgba(0,0,0,0.6)',
      }}
    >
      <div
        data-service-title
        title="Arrastrá para mover la ventana"
        {...move}
        style={{ display: 'flex', 'align-items': 'center', gap: '8px', padding: '8px 8px 8px 14px', 'border-bottom': '1px solid #2B2724', cursor: 'move', 'touch-action': 'none', 'user-select': 'none', 'flex-shrink': '0' }}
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
                'min-height': '42px',
                padding: '0 10px',
                'border-radius': '9px',
                background: isLive(item) ? 'rgba(255,106,26,0.12)' : '#211E1B',
                border: isLive(item) ? '1px solid rgba(255,106,26,0.4)' : '1px solid transparent',
                cursor: 'pointer',
                'flex-shrink': '0',
              }}
            >
              <span style={{ flex: '1', 'font-size': '15px', 'font-weight': isLive(item) ? '600' : '500', color: isLive(item) ? '#FFB98C' : '#F4F1EC', overflow: 'hidden', 'text-overflow': 'ellipsis', 'white-space': 'nowrap' }}>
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
