import { Show, createEffect, createSignal, onCleanup } from 'solid-js';
import { post } from './lib/api';
import { fetchDeliveries, importPending, type DeliveriesState, type DeliveryNotice } from './lib/deliveries';
import { catalogDeliveriesRev } from './lib/state';

const RETRY_MS = 60_000;
const SHOWN_MS = 12_000;

/** Avisos de lo que llega desde elrenuevo.ar. De a uno, sobre el nombre de la app: ahí no tapan ningún control.
 *  No toman el teclado. */
export function DeliveryNotices(props: { onState: (state: DeliveriesState) => void }) {
  const [notices, setNotices] = createSignal<DeliveryNotice[]>([]);
  const timers = new Map<string, number>();

  const dismiss = (id: string) => {
    window.clearTimeout(timers.get(id));
    timers.delete(id);
    setNotices((list) => list.filter((n) => n.id !== id));
    void post(`deliveries/notices/${id}/dismiss`);
  };
  const refresh = async () => {
    const state = await fetchDeliveries();
    if (!state) return;
    // los mismos objetos: un aviso que ya está a la vista no se vuelve a dibujar
    setNotices((shown) => state.notices.map((n) => shown.find((s) => s.id === n.id) ?? n));
    props.onState(state);
    void importPending(state.pending);
  };
  // primero el que pide una decisión; los demás esperan su turno y se van solos
  const current = () => notices().find((n) => n.sticky) ?? notices()[0];
  createEffect(() => {
    const notice = current();
    if (notice && !notice.sticky && !timers.has(notice.id)) timers.set(notice.id, window.setTimeout(() => dismiss(notice.id), SHOWN_MS));
  });
  createEffect(() => {
    void catalogDeliveriesRev();
    void refresh();
  });
  const retry = window.setInterval(() => void refresh(), RETRY_MS);
  onCleanup(() => {
    window.clearInterval(retry);
    timers.forEach((timer) => window.clearTimeout(timer));
  });

  return (
    <div role="status" style={{ position: 'fixed', top: '6px', left: '50%', transform: 'translateX(-50%)', 'z-index': '40', width: 'max-content', 'max-width': 'max(300px, min(600px, calc(100% - 780px)))' }}>
      <Show when={current()} keyed>
        {(notice) => (
          <div
            data-delivery-notice
            style={{ display: 'flex', 'align-items': 'center', gap: '8px', 'min-height': '52px', 'box-sizing': 'border-box', padding: '4px 6px 4px 16px', background: '#1B1917', border: '1px solid #FF6A1A', 'border-radius': '12px', 'box-shadow': '0 8px 24px rgba(0,0,0,0.6)', color: '#F4F1EC', 'font-size': '14px', 'line-height': '1.3' }}
          >
            <span style={{ flex: '1' }}>{notice.text}</span>
            <button
              title="Cerrar el aviso"
              onClick={(e) => {
                e.currentTarget.blur(); // el foco no queda en un botón que desaparece
                dismiss(notice.id);
              }}
              style={{ background: 'none', border: 'none', color: '#A39B90', cursor: 'pointer', 'font-size': '15px', 'font-family': 'inherit', padding: '10px 12px' }}
            >
              ✕
            </button>
          </div>
        )}
      </Show>
    </div>
  );
}
