import { For, createComputed, createSignal, onCleanup, untrack, type Accessor, type JSX } from 'solid-js';

// Los efectos: el contenido nuevo entra (in) mientras el anterior sale (out).
export const TRANSITION_CSS = `
@keyframes tr-in-fade { from { opacity: 0 } }
@keyframes tr-out-fade { to { opacity: 0 } }
@keyframes tr-in-slide { from { opacity: 0; transform: translateY(8%) } }
@keyframes tr-out-slide { to { opacity: 0; transform: translateY(-8%) } }
@keyframes tr-in-zoom { from { opacity: 0; transform: scale(0.92) } }
@keyframes tr-out-zoom { to { opacity: 0; transform: scale(1.08) } }
@keyframes tr-in-blur { from { opacity: 0; filter: blur(14px) } }
@keyframes tr-out-blur { to { opacity: 0; filter: blur(14px) } }
`;

interface Layer<T> {
  item: Accessor<T>;
  setItem: (item: T) => void;
  effect: Accessor<string | null>;
  setEffect: (effect: string | null) => void;
  leaving: Accessor<boolean>;
  setLeaving: (leaving: boolean) => void;
}

// Cambia un contenido por otro con una transición opcional. Cada contenido va en su capa: al
// cambiar, la capa anterior sale mientras la nueva entra, y después se quita. Sin transición
// (lo normal) hay una sola capa y el contenido se actualiza en el lugar, igual que siempre.
export function Swap<T>(props: {
  name: string;
  item: T | null | undefined | false | '';
  /** Cambia cuando el contenido es otro (no cuando cambia un detalle del mismo contenido). */
  id: (item: T) => string;
  effect: string | null | undefined;
  ms: number;
  children: (item: Accessor<T>) => JSX.Element;
}) {
  const [layers, setLayers] = createSignal<Layer<T>[]>([]);
  let current: Layer<T> | undefined;
  let currentId: string | null = null;
  const timers = new Set<ReturnType<typeof setTimeout>>();
  onCleanup(() => timers.forEach(clearTimeout));
  const remove = (layer: Layer<T>) => setLayers((list) => list.filter((other) => other !== layer));

  createComputed(() => {
    const item = props.item || null;
    const id = item ? props.id(item) : null;
    const effect = props.effect ?? null;
    untrack(() => {
      if (current && item && (id === currentId || !effect)) {
        // el mismo contenido, o uno nuevo sin transición: se actualiza en el lugar
        current.setItem(item);
        if (id !== currentId) current.setEffect(null);
        currentId = id;
        return;
      }
      if (id === currentId) return; // sigue sin haber nada
      const old = current;
      if (old && effect) {
        old.setEffect(effect);
        old.setLeaving(true);
        const timer = setTimeout(() => {
          timers.delete(timer);
          remove(old);
        }, props.ms);
        timers.add(timer);
      } else if (old) {
        remove(old);
      }
      current = undefined;
      currentId = id;
      if (item) {
        const [get, set] = createSignal<T>(item);
        const [layerEffect, setEffect] = createSignal(effect);
        const [leaving, setLeaving] = createSignal(false);
        current = { item: get, setItem: (value) => set(() => value), effect: layerEffect, setEffect, leaving, setLeaving };
        const layer = current;
        setLayers((list) => [...list, layer]);
      }
    });
  });

  return (
    <For each={layers()}>
      {(layer) => (
        <div
          data-layer={props.name}
          style={{
            position: 'absolute',
            inset: '0',
            animation: layer.effect() ? `tr-${layer.leaving() ? 'out' : 'in'}-${layer.effect()} ${props.ms}ms ease both` : 'none',
          }}
        >
          {props.children(layer.item)}
        </div>
      )}
    </For>
  );
}
