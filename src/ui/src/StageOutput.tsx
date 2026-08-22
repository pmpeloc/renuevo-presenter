import { Show, createSignal, onCleanup } from 'solid-js';
import { formatClock } from './lib/clock';
import { projectionState } from './lib/state';

// El escenario no obedece negro/limpiar: los músicos siguen viendo la letra.
export function StageOutput() {
  const state = projectionState;
  const [now, setNow] = createSignal(formatClock(new Date()));
  const timer = setInterval(() => setNow(formatClock(new Date())), 1000);
  onCleanup(() => clearInterval(timer));

  // salida apagada: negro total, sin reloj ni contenido
  return (
    <Show when={state()?.outputsOn ?? true} fallback={<div data-page="stage" style={{ position: 'fixed', inset: '0', background: '#000000' }}></div>}>
    <div
      data-page="stage"
      style={{
        position: 'fixed',
        inset: '0',
        background: '#000000',
        color: '#FFFFFF',
        display: 'flex',
        'flex-direction': 'column',
        padding: '3vh 4vw',
        'font-family': "'Outfit', 'Segoe UI', system-ui, sans-serif",
        overflow: 'hidden',
      }}
    >
      <div style={{ display: 'flex', 'justify-content': 'space-between', 'align-items': 'baseline' }}>
        <span style={{ 'font-size': '3vh', 'font-weight': '600', opacity: '0.7' }}>
          {state()?.itemTitle ?? ''}
        </span>
        <span data-clock style={{ 'font-size': '7vh', 'font-weight': '700', color: '#FF6A1A', 'font-variant-numeric': 'tabular-nums', background: '#000000', padding: '0.5vh 1.5vh', 'border-radius': '1vh', 'z-index': '2' }}>
          {now()}
        </span>
      </div>
      <Show
        when={!state()?.slides[state()!.slideIndex]?.image}
        fallback={
          <div style={{ flex: '1', display: 'flex', 'align-items': 'center', 'justify-content': 'center', 'min-height': '0', padding: '1vh 0' }}>
            <img
              data-stage-still
              src={state()!.slides[state()!.slideIndex]!.image!}
              alt=""
              style={{ 'max-width': '100%', 'max-height': '100%', 'object-fit': 'contain' }}
            />
          </div>
        }
      >
        <div data-current style={{ flex: '1', display: 'flex', 'align-items': 'center', 'font-size': '7.5vh', 'font-weight': '700', 'line-height': '1.25', 'white-space': 'pre-line', 'text-transform': (state()?.display.uppercase ?? false) && state()?.itemKind === 'song' ? 'uppercase' : 'none' }}>
          {state()?.currentText ?? ''}
        </div>
      </Show>
      <Show when={state()?.nextText}>
        <div style={{ 'border-top': '1px solid #333', padding: '2vh 0 0 0' }}>
          <div style={{ 'font-size': '2vh', 'font-weight': '700', 'letter-spacing': '0.2em', opacity: '0.5' }}>SIGUIENTE</div>
          <div data-next style={{ 'font-size': '4vh', 'font-weight': '500', opacity: '0.65', 'line-height': '1.25', 'white-space': 'pre-line', 'text-transform': (state()?.display.uppercase ?? false) && state()?.itemKind === 'song' ? 'uppercase' : 'none' }}>
            {state()?.nextText}
          </div>
        </div>
      </Show>
    </div>
    </Show>
  );
}
