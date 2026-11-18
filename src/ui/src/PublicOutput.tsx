import { Show, createEffect, createSignal } from 'solid-js';
import { DeckFrame } from './DeckFrame';
import { SlideView } from './SlideView';
import { post } from './lib/api';
import { mediaFit } from './lib/fit';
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

  const onTimeUpdate = (event: Event) => {
    const video = event.currentTarget as HTMLVideoElement;
    // fade corto antes del empalme del loop para disimular el corte del clip
    setLoopFade(video.duration > 2 && video.duration - video.currentTime < 0.4);
    const now = Date.now();
    if (now - lastReport > 500 && video.duration > 0) {
      lastReport = now;
      void post('projection/video-position', { time: video.currentTime, duration: video.duration });
    }
  };

  return (
    <div style={{ position: 'fixed', inset: '0', background: '#000000', overflow: 'hidden' }} data-page="public">
      <Show when={state()}>
        {(s) => (
          <Show when={s().outputsOn}>
          <>
            <Show when={s().backgroundUrl && !presentationShown(s())}>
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
            <Show when={s().backgroundUrl && s().backgroundKind === 'video' && !presentationShown(s())}>
              <video
                ref={followVideo}
                data-background
                src={s().backgroundUrl!}
                autoplay
                loop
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
            <Show when={s().backgroundUrl && s().backgroundKind === 'image' && !presentationShown(s())}>
              <img
                data-background
                src={s().backgroundUrl!}
                alt=""
                onLoad={(e) => {
                  const image = e.currentTarget;
                  setFit(mediaFit(image.naturalWidth, image.naturalHeight));
                  paintFill(image, image.naturalWidth, image.naturalHeight);
                }}
                style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': fit() }}
              />
            </Show>
            <Show when={s().slides[s().slideIndex]?.image && !s().clear}>
              <img
                data-pptx-still
                src={s().slides[s().slideIndex]!.image!}
                alt=""
                style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': 'contain', background: '#000000' }}
              />
            </Show>
            <Show when={s().itemKind === 'html' && s().itemUrl && !s().clear}>
              <DeckFrame url={s().itemUrl!} index={s().slideIndex} />
            </Show>
            <SlideView
              text={s().itemKind === 'html' ? null : s().currentText}
              reference={s().reference}
              rich={s().itemKind === 'song'}
              display={{ ...s().display, uppercase: (s().display.uppercase ?? false) && s().itemKind === 'song' }}
              hidden={s().clear}
            />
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
