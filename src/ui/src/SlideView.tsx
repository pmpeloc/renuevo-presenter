import { createEffect, Show } from 'solid-js';
import { fitFontSize } from './lib/fit';
import type { DisplaySettings } from './lib/state';

// Renderizador único de slides: lo usan la salida pública, las previews del
// operador y las miniaturas, para que lo que se ve sea exactamente lo que sale.
export function SlideView(props: {
  text: string | null;
  reference?: string | null;
  display: DisplaySettings;
  hidden?: boolean;
}) {
  let container!: HTMLDivElement;
  let content!: HTMLDivElement;
  let refEl: HTMLDivElement | undefined;

  const justify = () =>
    props.display.position === 'top' ? 'flex-start' : props.display.position === 'bottom' ? 'flex-end' : 'center';

  // versículos (hay referencia) con su propio tamaño; canciones con sizeVh
  const maxVh = () => (props.reference ? (props.display.verseSizeVh ?? props.display.sizeVh) : props.display.sizeVh);

  createEffect(() => {
    // dependencias reactivas: re-ajustar cuando cambian texto, referencia o ajustes
    void props.text;
    void props.reference;
    void maxVh();
    void props.display.referenceSizeVh;
    void props.display.fontFamily;
    if (!container || !content) return;
    if (refEl) {
      // tamaño de la cita relativo al contenedor (no al viewport): las miniaturas escalan igual
      refEl.style.fontSize = props.display.referenceSizeVh
        ? `${Math.max(8, Math.round((container.clientHeight * props.display.referenceSizeVh) / 100))}px`
        : '0.45em';
    }
    const maxPx = Math.max(12, Math.round((container.clientHeight * maxVh()) / 100));
    const fits = (px: number) => {
      content.style.fontSize = `${px}px`;
      return content.scrollHeight <= container.clientHeight && content.scrollWidth <= container.clientWidth;
    };
    content.style.fontSize = `${fitFontSize(maxPx, fits)}px`;
  });

  return (
    <div
      ref={container}
      style={{
        position: 'absolute',
        inset: '0',
        display: 'flex',
        'flex-direction': 'column',
        'align-items': 'center',
        'justify-content': justify(),
        padding: '3%',
        overflow: 'hidden',
      }}
    >
      <Show when={!props.hidden && props.text}>
        <div
          ref={content}
          style={{
            background: props.display.blackBox ? '#000000' : 'transparent',
            padding: props.display.blackBox ? '0.3em 0.6em' : '0',
            'border-radius': props.display.blackBox ? '0.08em' : '0',
            color: '#FFFFFF',
            'font-family': `'${props.display.fontFamily}', 'Segoe UI', system-ui, sans-serif`,
            'font-weight': '700',
            'text-align': 'center',
            'line-height': '1.3',
            'text-transform': props.display.uppercase ? 'uppercase' : 'none',
            'white-space': 'pre-line',
            'max-width': '100%',
            'text-shadow': props.display.blackBox ? 'none' : '0 0.05em 0.15em rgba(0,0,0,0.8)',
          }}
        >
          {props.text}
          <Show when={props.reference}>
            <div ref={refEl} style={{ 'font-size': '0.45em', 'font-weight': '600', opacity: '0.85', 'margin-top': '0.3em' }}>
              {props.reference}
            </div>
          </Show>
        </div>
      </Show>
    </div>
  );
}
