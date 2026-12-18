import { Show, createEffect, createSignal } from 'solid-js';
import { DeckFrame } from './DeckFrame';
import { SlideView } from './SlideView';
import { Swap, TRANSITION_CSS } from './Swap';
import { post } from './lib/api';
import { mediaFit } from './lib/fit';
import { MEDIA_TRANSITION_MS, TEXT_TRANSITION_MS } from './lib/look';
import { presentationShown, projectionState, videoSeekRequest } from './lib/state';

export function PublicOutput() {
  const state = projectionState;
  let videoElement: HTMLVideoElement | undefined;
  let lastReport = 0;
  const [loopFade, setLoopFade] = createSignal(false);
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
    const frame = () => {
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
  createEffect(() => {
    if (loop() && videoElement?.ended) void videoElement.play();
  });

  // Una presentación tapa el fondo: el video no se quita (volver a cargarlo trababa el cambio
  // de PowerPoint a fondo o a la Biblia), queda oculto y en pausa, sin gastar, y al volver sigue.
  const covered = () => presentationShown(state());
  createEffect(() => {
    const video = videoElement;
    if (!video?.isConnected) return;
    if (covered()) video.pause();
    else if (!video.ended || loop()) void video.play().catch(() => {});
  });

  const onTimeUpdate = (event: Event) => {
    const video = event.currentTarget as HTMLVideoElement;
    // fade corto antes del empalme del loop para disimular el corte del clip
    setLoopFade(loop() && video.duration > 2 && video.duration - video.currentTime < 0.4);
    const now = Date.now();
    if (now - lastReport > 500 && video.duration > 0) {
      lastReport = now;
      void post('projection/video-position', { time: video.currentTime, duration: video.duration });
    }
  };

  return (
    <div style={{ position: 'fixed', inset: '0', background: '#000000', overflow: 'hidden' }} data-page="public">
      <style>{TRANSITION_CSS}</style>
      <Show when={state()}>
        {(s) => (
          <Show when={s().outputsOn}>
          <>
            <Show when={s().backgroundUrl && !covered()}>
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
                  opacity: loopFade() ? '0' : '0.5',
                  transition: 'opacity 0.35s ease',
                }}
              ></canvas>
            </Show>
            {/* Fondo, diapositiva y letra van cada uno en un Swap: con una transición elegida, lo
                anterior sale mientras lo nuevo entra; sin transición todo cambia en el lugar. */}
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
                    autoplay={!covered()}
                    loop={loop()}
                    muted={s().display.videoMuted ?? false}
                    onTimeUpdate={onTimeUpdate}
                    onLoadedMetadata={(e) => setFit(mediaFit(e.currentTarget.videoWidth, e.currentTarget.videoHeight))}
                    style={{
                      position: 'absolute',
                      inset: '0',
                      width: '100%',
                      height: '100%',
                      'object-fit': fit(),
                      opacity: loopFade() ? '0' : '1',
                      transition: 'opacity 0.35s ease',
                    }}
                  ></video>
                </Show>
              )}
            </Swap>
            </div>
            <Swap
              name="still"
              item={!s().clear && s().slides[s().slideIndex]?.image}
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
            <Show when={s().itemKind === 'html' && s().itemUrl && !s().clear}>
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
            <Show when={s().black}>
              <div data-black style={{ position: 'absolute', inset: '0', background: '#000000' }}></div>
            </Show>
          </>
          </Show>
        )}
      </Show>
    </div>
  );
}
