import { Show, createEffect, createSignal } from 'solid-js';
import { DeckFrame } from './DeckFrame';
import { SlideView } from './SlideView';
import { post } from './lib/api';
import { projectionState, videoSeekRequest } from './lib/state';

export function PublicOutput() {
  const state = projectionState;
  let videoElement: HTMLVideoElement | undefined;
  let lastReport = 0;
  const [loopFade, setLoopFade] = createSignal(false);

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
            <Show when={s().backgroundUrl && s().backgroundKind === 'video'}>
              <video
                ref={videoElement}
                data-background
                src={s().backgroundUrl!}
                autoplay
                loop
                onTimeUpdate={onTimeUpdate}
                style={{
                  position: 'absolute',
                  inset: '0',
                  width: '100%',
                  height: '100%',
                  'object-fit': 'cover',
                  opacity: loopFade() ? '0' : '1',
                  transition: 'opacity 0.35s ease',
                }}
              ></video>
            </Show>
            <Show when={s().backgroundUrl && s().backgroundKind === 'image'}>
              <img
                data-background
                src={s().backgroundUrl!}
                alt=""
                style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': 'cover' }}
              />
            </Show>
            <Show when={s().slides[s().slideIndex]?.image}>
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
