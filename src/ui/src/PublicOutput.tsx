import { Show, createEffect, createSignal, onCleanup, onMount } from 'solid-js';
import { DeckFrame } from './DeckFrame';
import { SlideView } from './SlideView';
import { Swap, TRANSITION_CSS } from './Swap';
import { post } from './lib/api';
import { mediaFit } from './lib/fit';
import { loopRestartDue, videoDrift } from './lib/loop';
import { MEDIA_TRANSITION_MS, TEXT_TRANSITION_MS } from './lib/look';
import { backgroundTimer, watchFrames } from './lib/telemetry';
import { presentationShown, projectionState, videoPosition, videoSeekRequest } from './lib/state';

/**
 * Salida pública. Con `obs` es la página para la fuente «Navegador» de OBS (/output/obs): la
 * misma imagen, que llega por el mismo WebSocket al mismo tiempo que al proyector. `withBackground`
 * en false deja solo la letra (y las diapositivas) sobre transparente, para superponer en la cámara.
 * En modo OBS el video va sin sonido (el sonido sale del proyector), no informa su posición (eso
 * lo hace solo el proyector) y la sigue: si se desfasa más de medio segundo salta a donde va.
 */
export function PublicOutput(props: { obs?: boolean; withBackground?: boolean }) {
  const state = projectionState;
  const showBackground = () => props.withBackground ?? true;
  // sin fondo, la página entera tiene que ser transparente para que OBS deje ver lo de abajo
  // OBS deja la página abierta días: cuando la app se actualiza (o se reinicia con otra versión)
  // la página se recarga sola, sin tocar OBS. El WebSocket ya se reconecta solo cada segundo.
  onMount(() => {
    if (!props.obs) return;
    let version: string | null = null;
    const check = async () => {
      try {
        const response = await fetch('/api/system/info');
        if (!response.ok) return;
        const current = ((await response.json()) as { version: string }).version;
        if (version !== null && current !== version) window.location.reload();
        version = current;
      } catch {
        // la app está cerrada o reiniciándose: se vuelve a probar en un rato
      }
    };
    void check();
    const timer = setInterval(() => void check(), 15_000);
    onCleanup(() => clearInterval(timer));
  });
  onMount(() => {
    if (showBackground()) return;
    const previous = [document.documentElement.style.background, document.body.style.background];
    document.documentElement.style.background = 'transparent';
    document.body.style.background = 'transparent';
    onCleanup(() => {
      document.documentElement.style.background = previous[0];
      document.body.style.background = previous[1];
    });
  });
  let videoElement: HTMLVideoElement | undefined;
  let lastReport = 0;
  // monitor de recursos: solo la salida real, OBS puede estar en otra compu
  const appearing = backgroundTimer();
  if (!props.obs) onCleanup(watchFrames(() => videoElement));
  // fondo vertical (video tipo TikTok): entero, en vez de recortado
  const [fit, setFit] = createSignal<'contain' | 'cover'>('cover');

  // Los costados que el fondo vertical deja libres se llenan con el mismo fondo, agrandado,
  // borroso y más apagado. Se pinta en un lienzo chico que el navegador estira: un solo video
  // decodificado y casi sin costo, aun en una netbook (un segundo <video> con blur no).
  let fill: HTMLCanvasElement | undefined;
  const FILL_WIDTH = 160;
  const paintFill = (source: HTMLVideoElement | HTMLImageElement, width: number, height: number) => {
    if (!fill || fit() !== 'contain' || !width || !height) return;
    const fillHeight = Math.round((FILL_WIDTH * height) / width);
    if (fill.width !== FILL_WIDTH || fill.height !== fillHeight) {
      fill.width = FILL_WIDTH;
      fill.height = fillHeight;
    }
    const context = fill.getContext('2d');
    if (!context) return;
    context.filter = 'blur(2px)';
    // un poco más grande que el lienzo: el desenfoque no deja los bordes transparentes
    context.drawImage(source, -4, -4, FILL_WIDTH + 8, fillHeight + 8);
  };
  const followVideo = (video: HTMLVideoElement) => {
    videoElement = video;
    video.playbackRate = rate();
    const frame = () => {
      // el corte del loop se decide por cuadro (timeupdate dispara solo ~4 veces por segundo)
      if (loopRestartDue(video.currentTime, video.duration, loop())) video.currentTime = 0;
      paintFill(video, video.videoWidth, video.videoHeight);
      video.requestVideoFrameCallback(frame); // deja de llamarse sola cuando el video se quita
    };
    video.requestVideoFrameCallback(frame);
  };

  // scrubbing desde el operador
  createEffect(() => {
    const seek = videoSeekRequest();
    if (seek && videoElement && Number.isFinite(seek.time)) {
      videoElement.currentTime = seek.time;
    }
  });

  // El video de fondo se repite salvo que el operador apague "Loop": entonces llega al final y
  // se queda en el último cuadro. Al volver a prenderlo, uno que ya había terminado arranca de nuevo.
  const loop = () => state()?.display.videoLoop ?? true;
  const paused = () => state()?.display.videoPaused ?? false;
  const rate = () => state()?.display.videoRate ?? 1;
  createEffect(() => {
    const value = rate();
    if (videoElement?.isConnected) videoElement.playbackRate = value;
  });
  createEffect(() => {
    if (loop() && videoElement?.ended) void videoElement.play();
  });

  // Una presentación tapa el fondo: el video no se quita (volver a cargarlo trababa el cambio
  // de PowerPoint a fondo o a la Biblia), queda oculto y en pausa, sin gastar, y al volver sigue.
  const covered = () => presentationShown(state());
  createEffect(() => {
    const video = videoElement;
    if (!video?.isConnected) return;
    if (covered() || paused()) video.pause();
    else if (!video.ended || loop()) void video.play().catch(() => {});
  });

  // OBS sigue al proyector: salta solo si se desfasó (cerca del empalme del loop no, sería ida y vuelta)
  createEffect(() => {
    const position = videoPosition();
    const video = videoElement;
    if (!props.obs || !position || !video?.isConnected || !Number.isFinite(position.time)) return;
    const drift = videoDrift(video.currentTime, position.time, video.duration, loop());
    if (drift > 0.5 && position.time < video.duration) video.currentTime = position.time;
  });

  const onTimeUpdate = (event: Event) => {
    const video = event.currentTarget as HTMLVideoElement;
    if (props.obs) return;
    const now = Date.now();
    if (now - lastReport > 500 && video.duration > 0) {
      lastReport = now;
      void post('projection/video-position', { time: video.currentTime, duration: video.duration });
    }
  };

  return (
    <div style={{ position: 'fixed', inset: '0', background: showBackground() ? '#000000' : 'transparent', overflow: 'hidden' }} data-page={props.obs ? 'obs' : 'public'}>
      <style>{TRANSITION_CSS}</style>
      <Show when={state()}>
        {(s) => (
          <Show when={s().outputsOn && (showBackground() || !s().black)}>
          <>
            <Show when={showBackground() && s().backgroundUrl && !covered()}>
              <canvas
                ref={fill}
                data-background-fill
                style={{
                  position: 'absolute',
                  inset: '0',
                  width: '100%',
                  height: '100%',
                  'object-fit': 'cover',
                  display: fit() === 'contain' ? 'block' : 'none',
                  opacity: '0.5',
                }}
              ></canvas>
            </Show>
            {/* Fondo, diapositiva y letra van cada uno en un Swap: con una transición elegida, lo
                anterior sale mientras lo nuevo entra; sin transición todo cambia en el lugar. */}
            <Show when={showBackground()}>
            <div data-background-layer style={{ position: 'absolute', inset: '0', visibility: covered() ? 'hidden' : 'visible' }}>
            <Swap
              name="media"
              item={s().backgroundUrl && { url: s().backgroundUrl!, video: s().backgroundKind === 'video' }}
              id={(background) => background.url}
              effect={s().display.mediaTransition}
              ms={MEDIA_TRANSITION_MS}
            >
              {(background) => (
                <Show
                  when={background().video}
                  fallback={
                    <img
                      data-background
                      src={background().url}
                      alt=""
                      onLoad={(e) => {
                        const image = e.currentTarget;
                        setFit(mediaFit(image.naturalWidth, image.naturalHeight));
                        paintFill(image, image.naturalWidth, image.naturalHeight);
                      }}
                      style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': fit() }}
                    />
                  }
                >
                  <video
                    ref={followVideo}
                    data-background
                    src={background().url}
                    autoplay={!covered() && !paused()}
                    loop={loop()}
                    muted={props.obs || (s().display.videoMuted ?? false)}
                    onTimeUpdate={onTimeUpdate}
                    onLoadStart={() => !props.obs && appearing.start()}
                    onLoadedData={() => !props.obs && appearing.shown()}
                    onLoadedMetadata={(e) => setFit(mediaFit(e.currentTarget.videoWidth, e.currentTarget.videoHeight))}
                    style={{
                      position: 'absolute',
                      inset: '0',
                      width: '100%',
                      height: '100%',
                      'object-fit': fit(),
                    }}
                  ></video>
                </Show>
              )}
            </Swap>
            </div>
            </Show>
            <Swap
              name="still"
              item={showBackground() && !s().clear && s().slides[s().slideIndex]?.image}
              id={(image) => image}
              effect={s().display.mediaTransition}
              ms={MEDIA_TRANSITION_MS}
            >
              {(image) => (
                <img
                  data-pptx-still
                  src={image()}
                  alt=""
                  style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': 'contain', background: '#000000' }}
                />
              )}
            </Swap>
            <Show when={showBackground() && s().itemKind === 'html' && s().itemUrl && !s().clear}>
              <DeckFrame url={s().itemUrl!} index={s().slideIndex} />
            </Show>
            <Swap
              name="text"
              item={
                s().itemKind !== 'html' && !s().clear && s().currentText
                  ? { text: s().currentText!, reference: s().reference, song: s().itemKind === 'song', id: `${s().itemId}|${s().slideIndex}|${s().currentText}` }
                  : null
              }
              id={(slide) => slide.id}
              effect={s().display.textTransition}
              ms={TEXT_TRANSITION_MS}
            >
              {(slide) => (
                <SlideView
                  text={slide().text}
                  reference={slide().reference}
                  rich={slide().song}
                  display={{ ...s().display, uppercase: (s().display.uppercase ?? false) && slide().song }}
                />
              )}
            </Swap>
            <Show when={s().black && showBackground()}>
              <div data-black style={{ position: 'absolute', inset: '0', background: '#000000' }}></div>
            </Show>
          </>
          </Show>
        )}
      </Show>
    </div>
  );
}
