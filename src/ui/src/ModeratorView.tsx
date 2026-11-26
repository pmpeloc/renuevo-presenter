import { Index, Show, createEffect, createSignal, onCleanup } from 'solid-js';
import { DeckFrame } from './DeckFrame';
import { notesToHtml } from './lib/deck';
import { fitFontSize, upcomingCount } from './lib/fit';
import type { ProjectionState } from './lib/state';

// formato del apunte (viene saneado del deck: negrita, cursiva, resaltado, colores, títulos, listas y cajas de color)
const NOTES_CSS = `
[data-moderator-notes-text] p, [data-moderator-notes-text] div { margin: 0 0 .55em; }
[data-moderator-notes-text] h1, [data-moderator-notes-text] h2, [data-moderator-notes-text] h3,
[data-moderator-notes-text] h4, [data-moderator-notes-text] h5, [data-moderator-notes-text] h6 {
  margin: 0 0 .4em; font-size: .8em; font-weight: 800; letter-spacing: .06em; text-transform: uppercase; color: #FF8A47; }
[data-moderator-notes-text] ul, [data-moderator-notes-text] ol { margin: 0 0 .55em; padding-left: 1.15em; }
[data-moderator-notes-text] li { margin-bottom: .15em; }
[data-moderator-notes-text] strong, [data-moderator-notes-text] b { font-weight: 800; }
/* la negrita va en blanco salvo dentro de algo con color en línea (cajas): ahí toma ese color */
[data-moderator-notes-text] :is(strong, b):not([data-moderator-notes-text] [style^="color:"] *, [data-moderator-notes-text] [style*="; color:"] *) { color: #FFFFFF; }
[data-moderator-notes-text] mark { background: #F5D547; color: #131110; padding: 0 .15em; border-radius: 3px; }
[data-moderator-notes-text] blockquote { margin: 0 0 .55em; padding-left: .7em; border-left: 3px solid #4A443D; }
[data-moderator-notes-text] > :last-child { margin-bottom: 0; }
`;

// Vista moderador (deck HTML). Celular: diapositiva, apunte y tira de miniaturas.
// Notebook (`wide`): columna angosta con la actual y las próximas que entren; el apunte, ancho y sin scroll.
// `view` es el deck que muestra el remoto; puede no ser lo que está en vivo (live = false).
export function ModeratorView(props: { view: ProjectionState; live: boolean; wide: boolean; onPick: (index: number) => void }) {
  let notesBox!: HTMLDivElement;
  let notesText!: HTMLDivElement;
  let strip: HTMLDivElement | undefined;
  let upcomingBox: HTMLDivElement | undefined;

  // letra lo más grande posible que entre; en la notebook baja hasta 12px antes de scrollear
  const fit = () => {
    if (!notesBox || !notesText) return;
    const size = fitFontSize(40, (px) => {
      notesText.style.fontSize = `${px}px`;
      return notesText.scrollHeight <= notesBox.clientHeight;
    }, props.wide ? 12 : 18);
    notesText.style.fontSize = `${size}px`;
    notesBox.scrollTop = 0;
  };
  createEffect(() => {
    notesText.innerHTML = notesToHtml(props.view.currentText ?? '') || 'Sin apunte para esta diapositiva';
    void props.wide;
    queueMicrotask(fit);
  });

  // próximas: tantas como entren en filas enteras de 2 columnas
  const [room, setRoom] = createSignal({ width: 0, height: 0 });
  const measure = () => setRoom({ width: upcomingBox?.clientWidth ?? 0, height: upcomingBox?.clientHeight ?? 0 });
  const upcoming = () => {
    const first = props.view.slideIndex + 1;
    const count = upcomingCount({ ...room(), columns: 2, gap: 8, left: props.view.slideCount - first });
    return Array.from({ length: count }, (_, k) => first + k);
  };

  const observer = new ResizeObserver(() => {
    fit();
    measure();
  });
  createEffect(() => {
    void props.wide;
    // después de que <Show> monte la disposición nueva (y su ref)
    queueMicrotask(() => {
      observer.disconnect();
      observer.observe(notesBox);
      if (props.wide && upcomingBox?.isConnected) observer.observe(upcomingBox);
    });
  });
  onCleanup(() => observer.disconnect());

  // celular: la miniatura actual queda centrada en la tira
  createEffect(() => {
    const index = props.view.slideIndex;
    queueMicrotask(() =>
      strip?.children[index]?.scrollIntoView({ behavior: 'smooth', inline: 'center', block: 'nearest' }),
    );
  });

  const accent = () => (props.live ? '#FF6A1A' : '#A39B90');
  const label = { 'font-size': '11px', 'font-weight': '800', 'letter-spacing': '1.5px' };

  const notes = (
    <div style={{ flex: '1', 'min-width': '0', 'min-height': '0', display: 'flex', 'flex-direction': 'column', background: '#1E1B18', border: '1px solid #38332E', 'border-radius': '12px', overflow: 'hidden' }}>
      <Show when={props.wide}>
        <div style={{ display: 'flex', 'align-items': 'center', height: '34px', padding: '0 16px 0 22px', 'border-bottom': '1px solid #2B2724', 'flex-shrink': '0' }}>
          <span style={{ ...label, color: '#A39B90' }}>APUNTE · {props.view.slideIndex + 1}</span>
        </div>
      </Show>
      <div ref={notesBox} data-moderator-notes style={{ flex: '1', 'min-height': '0', 'overflow-y': 'auto', padding: props.wide ? '16px 26px' : '12px 14px' }}>
        <div ref={notesText} data-moderator-notes-text style={{ 'line-height': '1.32', 'font-weight': '500', color: '#EDE8E1' }}></div>
      </div>
    </div>
  );

  return (
    <>
      <style>{NOTES_CSS}</style>
      <Show
        when={props.wide}
        fallback={
          <div style={{ display: 'flex', 'flex-direction': 'column', gap: '10px', padding: '10px 16px', flex: '1', 'min-height': '0' }}>
            <div data-moderator-current onClick={() => props.onPick(props.view.slideIndex)} style={{ position: 'relative', 'aspect-ratio': '16/9', 'border-radius': '10px', overflow: 'hidden', border: `2px solid ${accent()}`, 'flex-shrink': '0', cursor: 'pointer' }}>
              <DeckFrame url={props.view.itemUrl!} index={props.view.slideIndex} />
            </div>
            {notes}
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
                      style={{ position: 'relative', width: '120px', 'aspect-ratio': '16/9', 'flex-shrink': '0', 'border-radius': '8px', overflow: 'hidden', background: '#1E1B18', border: current() ? `2px solid ${accent()}` : '1px solid #2B2724', opacity: current() ? '1' : '0.75', cursor: 'pointer' }}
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
        }
      >
        <div data-moderator-wide style={{ display: 'flex', gap: '16px', padding: '14px 20px 12px', flex: '1', 'min-height': '0' }}>
          <div style={{ width: 'clamp(220px, 24vw, 380px)', 'flex-shrink': '0', display: 'flex', 'flex-direction': 'column', gap: '8px', 'min-height': '0' }}>
            <div style={{ display: 'flex', 'align-items': 'center', gap: '7px' }}>
              <div style={{ width: '8px', height: '8px', 'border-radius': '50%', background: accent(), 'box-shadow': props.live ? '0 0 0 3px rgba(255,106,26,0.25)' : 'none' }}></div>
              <span style={{ ...label, color: accent() }}>
                {props.live ? 'EN PANTALLA' : 'FUERA DEL AIRE'} · {props.view.slideIndex + 1}
              </span>
            </div>
            {/* tocar la actual la vuelve a poner al aire si la compu proyectó otra cosa */}
            <div data-moderator-current onClick={() => props.onPick(props.view.slideIndex)} style={{ cursor: 'pointer', position: 'relative', 'aspect-ratio': '16/9', 'border-radius': '10px', overflow: 'hidden', border: `3px solid ${accent()}`, 'box-shadow': props.live ? '0 0 0 4px rgba(255,106,26,0.18), 0 8px 24px rgba(0,0,0,0.5)' : 'none', 'flex-shrink': '0' }}>
              <DeckFrame url={props.view.itemUrl!} index={props.view.slideIndex} />
            </div>
            <Show when={props.view.slideIndex + 1 < props.view.slideCount}>
              <div style={{ display: 'flex', 'align-items': 'baseline', 'justify-content': 'space-between', 'margin-top': '10px', 'flex-shrink': '0' }}>
                <span style={{ ...label, color: '#A39B90' }}>PRÓXIMAS</span>
                <span style={{ 'font-size': '11px', color: '#6E675E' }}>clic para saltar</span>
              </div>
            </Show>
            <div ref={upcomingBox} style={{ flex: '1', 'min-height': '0', overflow: 'hidden' }}>
              <div style={{ display: 'grid', 'grid-template-columns': 'repeat(2, minmax(0, 1fr))', gap: '8px' }}>
                <Index each={upcoming()}>
                  {(index) => (
                    <div
                      data-moderator-upcoming
                      onClick={() => props.onPick(index())}
                      style={{ position: 'relative', 'aspect-ratio': '16/9', 'border-radius': '8px', overflow: 'hidden', background: '#1E1B18', border: '1px solid #38332E', cursor: 'pointer' }}
                    >
                      <DeckFrame url={props.view.itemUrl!} index={index()} />
                      <span style={{ position: 'absolute', top: '4px', left: '7px', 'font-size': '11px', 'font-weight': '800', color: '#F4F1EC', 'text-shadow': '0 1px 3px rgba(0,0,0,0.9)' }}>{index() + 1}</span>
                    </div>
                  )}
                </Index>
              </div>
            </div>
          </div>
          {notes}
        </div>
      </Show>
    </>
  );
}

// Pie del modo predicación en la notebook: cuánto falta, con una barra por diapositiva (clic = saltar).
export function DeckProgress(props: { view: ProjectionState; live: boolean; onPick: (index: number) => void }) {
  const left = () => props.view.slideCount - props.view.slideIndex - 1;
  return (
    <div data-deck-progress style={{ flex: '1', 'min-width': '0', display: 'flex', 'flex-direction': 'column', gap: '6px' }}>
      <div style={{ display: 'flex', 'align-items': 'baseline', gap: '10px' }}>
        <span style={{ 'font-size': '15px', 'font-weight': '700', 'font-variant-numeric': 'tabular-nums' }}>
          {props.view.slideIndex + 1} de {props.view.slideCount}
        </span>
        <span data-deck-left style={{ 'font-size': '13px', color: '#A39B90' }}>
          {left() === 0 ? 'última' : `faltan ${left()}`}
        </span>
      </div>
      <div style={{ display: 'flex', gap: '3px' }}>
        <Index each={props.view.slides}>
          {(_, index) => (
            <div
              data-deck-progress-step
              title={`Ir a la ${index + 1}`}
              onClick={() => props.onPick(index)}
              style={{
                flex: '1',
                height: '8px',
                'border-radius': '4px',
                cursor: 'pointer',
                background:
                  index === props.view.slideIndex ? (props.live ? '#FF6A1A' : '#A39B90') : index < props.view.slideIndex ? '#7A4A2E' : '#38332E',
              }}
            ></div>
          )}
        </Index>
      </div>
    </div>
  );
}
