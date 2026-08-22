import { Show } from 'solid-js';
import { SlideView } from './SlideView';
import { projectionState } from './lib/state';

export function PublicOutput() {
  const state = projectionState;
  return (
    <div style={{ position: 'fixed', inset: '0', background: '#000000', overflow: 'hidden' }} data-page="public">
      <Show when={state()}>
        {(s) => (
          <Show when={s().outputsOn}>
          <>
            <Show when={s().backgroundUrl && s().backgroundKind === 'video'}>
              <video
                data-background
                src={s().backgroundUrl!}
                autoplay
                loop
                style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': 'cover' }}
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
            <SlideView
              text={s().currentText}
              reference={s().reference}
              display={s().display}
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
