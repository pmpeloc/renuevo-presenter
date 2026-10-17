import { Index, Show, createEffect, onCleanup } from 'solid-js';
import { DeckFrame } from './DeckFrame';
import { fitFontSize } from './lib/fit';
import type { ProjectionState } from './lib/state';

// Vista moderador (deck HTML): diapositiva actual, apunte grande, tira de miniaturas.
// `view` es el deck que muestra el celular; puede no ser lo que está en vivo (live = false).
export function ModeratorView(props: { view: ProjectionState; live: boolean; onPick: (index: number) => void }) {
  let notesBox!: HTMLDivElement;
  let notesText!: HTMLDivElement;
  let strip!: HTMLDivElement;

  // letra lo más grande posible que entre; si ni con 18px entra, se scrollea
  const fit = () => {
    if (!notesBox || !notesText) return;
    const size = fitFontSize(40, (px) => {
      notesText.style.fontSize = `${px}px`;
      return notesText.scrollHeight <= notesBox.clientHeight;
    }, 18);
    notesText.style.fontSize = `${size}px`;
    notesBox.scrollTop = 0;
  };
  createEffect(() => {
    void props.view.currentText;
    queueMicrotask(fit);
  });
  const observer = new ResizeObserver(fit);
  queueMicrotask(() => observer.observe(notesBox));
  onCleanup(() => observer.disconnect());

  // la miniatura actual queda centrada en la tira
  createEffect(() => {
    const index = props.view.slideIndex;
    queueMicrotask(() =>
      strip?.children[index]?.scrollIntoView({ behavior: 'smooth', inline: 'center', block: 'nearest' }),
    );
  });

  const accent = () => (props.live ? '#FF6A1A' : '#A39B90');

  return (
    <div style={{ display: 'flex', 'flex-direction': 'column', gap: '10px', padding: '10px 16px', flex: '1', 'min-height': '0' }}>
      <div style={{ position: 'relative', 'aspect-ratio': '16/9', 'border-radius': '10px', overflow: 'hidden', border: `2px solid ${accent()}`, 'flex-shrink': '0' }}>
        <DeckFrame url={props.view.itemUrl!} index={props.view.slideIndex} />
      </div>
      <div
        ref={notesBox}
        data-moderator-notes
        style={{ flex: '1', 'min-height': '0', 'overflow-y': 'auto', background: '#1E1B18', border: '1px solid #38332E', 'border-radius': '10px', padding: '12px 14px' }}
      >
        <div ref={notesText} style={{ 'white-space': 'pre-line', 'line-height': '1.3', 'font-weight': '500', color: '#F4F1EC' }}>
          {props.view.currentText || 'Sin apunte para esta diapositiva'}
        </div>
      </div>
      <div ref={strip} data-moderator-strip style={{ display: 'flex', gap: '8px', 'overflow-x': 'auto', 'flex-shrink': '0', 'padding-bottom': '2px' }}>
        {/* Index (no For): cada estado trae slides nuevos y For recrearía todas las iframes en cada cambio */}
        <Index each={props.view.slides}>
          {(_, index) => {
            const current = () => props.view.slideIndex === index;
            // ponytail: solo ±3 iframes alrededor de la actual; el resto es el número (memoria acotada en el celular)
            const near = () => Math.abs(props.view.slideIndex - index) <= 3;
            return (
              <div
                data-moderator-thumb
                onClick={() => props.onPick(index)}
                style={{
                  position: 'relative',
                  width: '120px',
                  'aspect-ratio': '16/9',
                  'flex-shrink': '0',
                  'border-radius': '8px',
                  overflow: 'hidden',
                  background: '#1E1B18',
                  border: current() ? `2px solid ${accent()}` : '1px solid #2B2724',
                  opacity: current() ? '1' : '0.75',
                  cursor: 'pointer',
                }}
              >
                <Show when={near()}>
                  <DeckFrame url={props.view.itemUrl!} index={index} lazy />
                </Show>
                <span style={{ position: 'absolute', top: '3px', left: '6px', 'font-size': '11px', 'font-weight': '700', color: current() ? accent() : '#F4F1EC', 'text-shadow': '0 1px 3px rgba(0,0,0,0.9)' }}>{index + 1}</span>
              </div>
            );
          }}
        </Index>
      </div>
    </div>
  );
}
