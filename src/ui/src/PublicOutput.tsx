import { Show } from 'solid-js';
import { SlideView } from './SlideView';
import { projectionState } from './lib/state';

export function PublicOutput() {
  const state = projectionState;
  return (
    <div style={{ position: 'fixed', inset: '0', background: '#000000', overflow: 'hidden' }} data-page="public">
      <Show when={state()}>
        {(s) => (
          <>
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
        )}
      </Show>
    </div>
  );
}
