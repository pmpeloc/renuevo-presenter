import { createEffect, createMemo, For, onCleanup, Show } from 'solid-js';
import { fitFontSize } from './lib/fit';
import { parseRich, type RichSegment } from './lib/richText';
import type { DisplaySettings } from './lib/state';

// Piso del ajuste automático. Bajo a propósito: lo que no puede pasar es que falte texto.
const MIN_PX = 4;

// Renderizador único de slides: lo usan la salida pública, las previews del
// operador y las miniaturas, para que lo que se ve sea exactamente lo que sale.
export function SlideView(props: {
  text: string | null;
  reference?: string | null;
  display: DisplaySettings;
  hidden?: boolean;
  /** Letra de canción: puede traer formato por partes ([b], [color=…]…). Los versículos nunca. */
  rich?: boolean;
}) {
  let container!: HTMLDivElement;
  let content!: HTMLDivElement;
  let refEl: HTMLDivElement | undefined;

  const justify = () =>
    props.display.position === 'top' ? 'flex-start' : props.display.position === 'bottom' ? 'flex-end' : 'center';

  // versículos (hay referencia) con su propio tamaño, independiente del de canciones
  const maxVh = () => (props.reference ? (props.display.verseSizeVh ?? 10) : props.display.sizeVh);

  // Estilo general elegido en Ajustes: uno para las canciones y otro para los versículos.
  const textStyle = () => {
    const d = props.display;
    const verse = !!props.reference;
    return {
      color: (verse ? d.verseColor : d.color) ?? '#FFFFFF',
      'font-weight': ((verse ? d.verseBold : d.bold) ?? true) ? '700' : '400',
      'font-style': (verse ? d.verseItalic : d.italic) ? 'italic' : 'normal',
      'text-decoration': (verse ? d.verseUnderline : d.underline) ? 'underline' : 'none',
    };
  };
  // Formato de una parte de la letra, encima del estilo general. Tamaño en em: el ajuste
  // automático sigue mandando sobre el conjunto.
  const segmentStyle = (segment: RichSegment) => ({
    // si la letra ya va en negrita, la negrita de una parte tiene que notarse igual
    'font-weight': segment.b ? (textStyle()['font-weight'] === '700' ? '900' : '700') : undefined,
    'font-style': segment.i ? 'italic' : undefined,
    'text-decoration': segment.u ? 'underline' : undefined,
    color: segment.color,
    'font-size': segment.size ? `${segment.size / 100}em` : undefined,
  });

  // La letra arranca en el tamaño elegido en Ajustes y se achica lo necesario para que
  // TODO el texto (y su cita) entre dentro del margen, sea cual sea la resolución.
  const fit = () => {
    if (!container || !content?.isConnected) return;
    // el espacio útil es el contenedor SIN su margen: medir contra el contenedor entero
    // dejaba que el texto se metiera en el margen y se cortara con posición arriba/abajo
    const style = getComputedStyle(container);
    // Redondeo hacia arriba a propósito: el margen es 3 % y casi nunca da píxeles enteros
    // (57,6 px a 1920), mientras que scrollWidth/scrollHeight vienen redondeados. Un texto de
    // varias líneas ocupa todo el ancho útil (1804,8 → 1805) y contra 1804,8 "no entraba"
    // nunca: la letra se achicaba hasta quedar en una sola línea diminuta.
    const height = Math.ceil(container.clientHeight - parseFloat(style.paddingTop) - parseFloat(style.paddingBottom));
    const width = Math.ceil(container.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight));
    if (height <= 0 || width <= 0) return;
    // tamaño de la cita relativo al contenedor (no al viewport): las miniaturas escalan igual
    const referencePx = props.display.referenceSizeVh
      ? Math.max(8, Math.round((container.clientHeight * props.display.referenceSizeVh) / 100))
      : null;
    const fits = (px: number) => {
      content.style.fontSize = `${px}px`;
      // la cita nunca queda más grande que el versículo: si no, un texto muy largo no entraría nunca
      if (refEl) refEl.style.fontSize = referencePx ? `${Math.min(referencePx, px)}px` : '0.45em';
      return content.scrollHeight <= height && content.scrollWidth <= width;
    };
    const maxPx = Math.max(MIN_PX, Math.round((container.clientHeight * maxVh()) / 100));
    fits(fitFontSize(maxPx, fits, MIN_PX));
  };

  // Todo lo que cambia cuánto ocupa el texto, resumido en un valor. Es un memo a propósito:
  // `display` suele armarse a partir del estado de proyección, que cambia con CADA acción
  // (pasar de diapositiva, Limpiar, pantalla negra…). Sin el memo, cada acción volvía a
  // medir todas las miniaturas de la grilla (unas 300 mediciones con una canción de 40
  // diapositivas) y en una compu lenta la pantalla se trababa cerca de un segundo.
  const fitKey = createMemo(() =>
    JSON.stringify([
      props.text,
      props.reference,
      !!props.hidden,
      maxVh(),
      props.display.referenceSizeVh,
      props.display.fontFamily,
      props.display.blackBox,
      props.display.uppercase,
      !!props.rich,
      textStyle()['font-weight'], // negrita y cursiva cambian cuánto ocupa el texto
      textStyle()['font-style'],
    ]),
  );
  createEffect(() => {
    void fitKey();
    // En una microtarea y no acá mismo: este efecto puede correr antes de que Solid termine
    // de poner el texto nuevo en pantalla, y entonces se medía la diapositiva ANTERIOR.
    queueMicrotask(fit);
  });
  // lo mismo para el texto por partes: si no cambió, no se vuelven a crear sus elementos
  const text = createMemo(() => props.text ?? '');
  const segments = createMemo(() => parseRich(text()));
  // también cuando cambia el tamaño de la pantalla o termina de cargar la tipografía
  // (medido con la letra de reemplazo, el texto ocupa distinto)
  const observer = new ResizeObserver(fit);
  queueMicrotask(() => container && observer.observe(container));
  document.fonts?.addEventListener('loadingdone', fit);
  onCleanup(() => {
    observer.disconnect();
    document.fonts?.removeEventListener('loadingdone', fit);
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
          data-slide-content
          style={{
            background: props.display.blackBox ? (props.display.boxColor ?? '#000000') : 'transparent',
            padding: props.display.blackBox ? '0.3em 0.6em' : '0',
            'border-radius': props.display.blackBox ? '0.08em' : '0',
            color: '#FFFFFF',
            'font-family': `'${props.display.fontFamily}', 'Segoe UI', system-ui, sans-serif`,
            'text-align': 'center',
            'line-height': '1.3',
            'text-transform': props.display.uppercase ? 'uppercase' : 'none',
            'white-space': 'pre-line',
            'max-width': '100%',
            'text-shadow': props.display.blackBox ? 'none' : '0 0.05em 0.15em rgba(0,0,0,0.8)',
          }}
        >
          <span data-slide-text style={textStyle()}>
            <Show when={props.rich} fallback={props.text}>
              <For each={segments()}>{(segment) => <span style={segmentStyle(segment)}>{segment.text}</span>}</For>
            </Show>
          </span>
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
