import { Show, createSignal, onCleanup } from 'solid-js';
import { SlideView } from './SlideView';
import { post } from './lib/api';
import { formatClock } from './lib/clock';
import { projectionState } from './lib/state';

const panel = { background: '#1E1B18', border: '1px solid #38332E', 'border-radius': '10px' };
const button = {
  ...panel,
  color: '#F4F1EC',
  'font-size': '15px',
  'font-weight': '600',
  height: '44px',
  padding: '0 18px',
  cursor: 'pointer',
};
const activeButton = { ...button, background: '#FF6A1A', border: '1px solid #FF6A1A', color: '#131110' };

// Vista básica del operador (etapa 2): estado, pánico y controles de pantalla.
// Las columnas de servicio/canciones/medios llegan con las etapas 3-5.
export function Operator() {
  const state = projectionState;
  const [now, setNow] = createSignal(formatClock(new Date()));
  const timer = setInterval(() => setNow(formatClock(new Date())), 1000);
  const onKey = (event: KeyboardEvent) => {
    if (event.key === 'ArrowRight' || event.key === 'ArrowDown' || event.key === ' ') void post('projection/next');
    if (event.key === 'ArrowLeft' || event.key === 'ArrowUp') void post('projection/prev');
  };
  window.addEventListener('keydown', onKey);
  onCleanup(() => {
    clearInterval(timer);
    window.removeEventListener('keydown', onKey);
  });

  const display = () => state()?.display;
  const setPosition = (position: string) => void post('projection/display', { ...display()!, position });
  const toggleBox = () => void post('projection/display', { ...display()!, blackBox: !display()!.blackBox });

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
      <div style={{ display: 'flex', 'align-items': 'center', gap: '20px', height: '64px', padding: '0 20px', 'border-bottom': '1px solid #2B2724' }}>
        <span style={{ 'font-size': '17px', 'font-weight': '600' }}>Renuevo Presenter</span>
        <Show when={state()?.itemTitle}>
          <div style={{ display: 'flex', 'align-items': 'center', gap: '8px', padding: '8px 14px', 'border-radius': '999px', background: 'rgba(255,106,26,0.12)', border: '1px solid rgba(255,106,26,0.35)' }}>
            <div style={{ width: '9px', height: '9px', 'border-radius': '50%', background: '#FF6A1A' }}></div>
            <span data-live-pill style={{ 'font-size': '14px', 'font-weight': '600', color: '#FFB98C' }}>
              EN VIVO · {state()!.itemTitle} · {state()!.slideIndex + 1}/{state()!.slideCount}
            </span>
          </div>
        </Show>
        <div style={{ flex: '1' }}></div>
        <span style={{ 'font-size': '30px', 'font-weight': '700', 'font-variant-numeric': 'tabular-nums' }}>{now()}</span>
        <button data-black-btn style={state()?.black ? activeButton : button} onClick={() => void post('projection/black', { on: !state()?.black })}>
          Pantalla negra
        </button>
        <button data-clear-btn style={state()?.clear ? activeButton : button} onClick={() => void post('projection/clear', { on: !state()?.clear })}>
          Limpiar
        </button>
      </div>

      <div style={{ flex: '1', display: 'flex', 'align-items': 'flex-start', 'justify-content': 'center', gap: '24px', padding: '24px' }}>
        <div style={{ display: 'flex', 'flex-direction': 'column', gap: '8px' }}>
          <span style={{ 'font-size': '13px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#A39B90' }}>SALIDA PÚBLICA</span>
          <Show when={display()}>
            <div style={{ display: 'flex', gap: '10px', 'margin-bottom': '4px' }}>
              <div style={{ display: 'flex', border: '1px solid #38332E', 'border-radius': '9px', overflow: 'hidden' }}>
                {(['top', 'middle', 'bottom'] as const).map((position) => (
                  <button
                    data-pos={position}
                    style={{
                      width: '52px',
                      height: '34px',
                      border: 'none',
                      cursor: 'pointer',
                      background: display()!.position === position ? 'rgba(255,106,26,0.2)' : 'transparent',
                      color: display()!.position === position ? '#FF6A1A' : '#A39B90',
                      'font-size': '12px',
                      'font-weight': '700',
                    }}
                    onClick={() => setPosition(position)}
                  >
                    {position === 'top' ? 'Arriba' : position === 'middle' ? 'Medio' : 'Abajo'}
                  </button>
                ))}
              </div>
              <button data-box-btn style={display()!.blackBox ? { ...activeButton, height: '34px', 'font-size': '13px' } : { ...button, height: '34px', 'font-size': '13px' }} onClick={toggleBox}>
                Caja negra
              </button>
            </div>
            <div style={{ position: 'relative', width: '640px', 'aspect-ratio': '16/9', background: '#0a1220', 'border-radius': '10px', overflow: 'hidden', border: '1px solid #38332E' }}>
              <SlideView text={state()!.currentText} reference={state()!.reference} display={display()!} hidden={state()!.clear} />
              <Show when={state()!.black}>
                <div style={{ position: 'absolute', inset: '0', background: '#000000' }}></div>
              </Show>
            </div>
          </Show>
        </div>
      </div>
    </div>
  );
}
