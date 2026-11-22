import { Show, createEffect, createSignal, onCleanup } from 'solid-js';
import { formatClock } from './lib/clock';
import { fitFontSize } from './lib/fit';
import { notesPlain } from './lib/deck';
import { stripRich } from './lib/richText';
import { projectionState } from './lib/state';

// El escenario muestra texto plano: sin las marcas de la letra ni el HTML del apunte del deck.
export const stagePlain = (kind: string | null | undefined, text: string | null | undefined) =>
  kind === 'song' ? stripRich(text ?? '') : kind === 'html' ? notesPlain(text ?? '') : (text ?? '');

// Texto que llena el 100% del espacio disponible (mismo patrón que SlideView):
// sin tamaño fijo, así nunca queda chico ni se desborda. Se reajusta si cambia
// el tamaño del contenedor (ventana o miniatura del operador).
export function StageText(props: { text: string; uppercase: boolean; dim?: boolean; reflow?: unknown; testId?: string; minPx?: number }) {
  let container!: HTMLDivElement;
  let content!: HTMLDivElement;

  const fit = () => {
    if (!container || !content) return;
    const fits = (px: number) => {
      content.style.fontSize = `${px}px`;
      return content.scrollHeight <= container.clientHeight && content.scrollWidth <= container.clientWidth;
    };
    const min = props.minPx ?? 12;
    content.style.fontSize = `${fitFontSize(Math.max(min, container.clientHeight), fits, min)}px`;
  };
  createEffect(() => {
    void props.text;
    void props.uppercase;
    void props.reflow; // re-ajustar cuando aparece/desaparece la sección Siguiente
    fit();
  });
  const observer = new ResizeObserver(fit);
  queueMicrotask(() => container && observer.observe(container));
  onCleanup(() => observer.disconnect());

  return (
    <div ref={container} style={{ flex: '1', 'min-height': '0', position: 'relative', overflow: 'hidden' }}>
      <div
        ref={content}
        data-testid={props.testId}
        style={{
          position: 'absolute',
          inset: '0',
          display: 'flex',
          'align-items': 'center',
          'font-weight': props.dim ? '500' : '700',
          opacity: props.dim ? '0.65' : '1',
          'line-height': '1.2',
          'white-space': 'pre-line',
          'text-transform': props.uppercase ? 'uppercase' : 'none',
        }}
      >
        <span>{props.text}</span>
      </div>
    </div>
  );
}

// El escenario no obedece negro/limpiar: los músicos siguen viendo la letra.
export function StageOutput() {
  const state = projectionState;
  const [now, setNow] = createSignal(formatClock(new Date()));
  const timer = setInterval(() => setNow(formatClock(new Date())), 1000);
  onCleanup(() => clearInterval(timer));

  // los músicos leen la letra limpia: el formato por partes es solo para la salida pública
  const plain = (text: string | null | undefined) => stagePlain(state()?.itemKind, text);
  const uppercase = () => (state()?.display.uppercase ?? false) && state()?.itemKind === 'song';
  const sectionLabel = { 'font-size': '4vh', 'font-weight': '700', 'letter-spacing': '0.2em', color: '#FF6A1A' } as const;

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
        padding: '2vh 4vw',
        'font-family': "'Outfit', 'Segoe UI', system-ui, sans-serif",
        overflow: 'hidden',
      }}
    >
      <div style={{ display: 'flex', 'justify-content': 'space-between', 'align-items': 'center' }}>
        <span data-current-label style={sectionLabel}>ACTUAL</span>
        <span data-clock style={{ 'font-size': '14vh', 'font-weight': '700', color: '#FF6A1A', 'font-variant-numeric': 'tabular-nums', 'line-height': '1', background: '#000000', padding: '0.5vh 1.5vh', 'border-radius': '1vh', 'z-index': '2' }}>
          {now()}
        </span>
      </div>
      {/* Actual 65% / Siguiente 35% del área de contenido */}
      <Show
        when={!state()?.slides[state()!.slideIndex]?.image}
        fallback={
          <div style={{ flex: '65', display: 'flex', 'align-items': 'center', 'justify-content': 'center', 'min-height': '0', padding: '1vh 0' }}>
            <img
              data-stage-still
              src={state()!.slides[state()!.slideIndex]!.image!}
              alt=""
              style={{ 'max-width': '100%', 'max-height': '100%', 'object-fit': 'contain' }}
            />
          </div>
        }
      >
        <div data-current style={{ flex: '65', display: 'flex', 'flex-direction': 'column', 'min-height': '0' }}>
          <StageText text={plain(state()?.currentText)} uppercase={uppercase()} reflow={state()?.nextText} testId="stage-current-text" />
        </div>
      </Show>
      <Show when={state()?.nextText}>
        <div style={{ flex: '35', 'min-height': '0', display: 'flex', 'flex-direction': 'column', 'border-top': '1px solid #333', padding: '1vh 0 0 0' }}>
          <div style={sectionLabel}>SIGUIENTE</div>
          <div data-next style={{ flex: '1', 'min-height': '0', display: 'flex', 'flex-direction': 'column' }}>
            <StageText text={plain(state()!.nextText)} uppercase={uppercase()} dim reflow={state()?.currentText} testId="stage-next-text" />
          </div>
        </div>
      </Show>
    </div>
    </Show>
  );
}
