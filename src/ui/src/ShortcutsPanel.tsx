import { For, createSignal, onCleanup } from 'solid-js';
import {
  DEFAULT_SHORTCUTS,
  SHORTCUT_ACTIONS,
  assignShortcut,
  comboOf,
  saveShortcuts,
  shortcuts,
  type ShortcutAction,
} from './lib/shortcuts';

// true mientras el panel está montado: el operador ignora el teclado mientras se eligen teclas
const [shortcutsPanelOpenSignal, setShortcutsPanelOpen] = createSignal(false);
export const shortcutsPanelOpen = shortcutsPanelOpenSignal;

// Ventana de atajos: clic en una acción y después la tecla que se quiera (F2, una letra, Ctrl+algo…).
export function ShortcutsPanel(props: { onClose: () => void }) {
  const [capturing, setCapturing] = createSignal<ShortcutAction | null>(null);

  // en captura (fase de captura del evento): la tecla no llega al resto de la app
  const onKey = (event: KeyboardEvent) => {
    const action = capturing();
    if (!action) {
      if (event.key === 'Escape') {
        event.stopPropagation(); // cierra solo los atajos, no la ventana de Ajustes de abajo
        props.onClose();
      }
      return;
    }
    event.preventDefault();
    event.stopPropagation();
    if (event.key === 'Escape') return void setCapturing(null);
    if (event.key === 'Backspace' || event.key === 'Delete') {
      saveShortcuts(assignShortcut(shortcuts(), action, null));
      return void setCapturing(null);
    }
    const combo = comboOf(event);
    if (!combo) return; // flechas, espacio o solo Ctrl/Shift: sigue esperando
    saveShortcuts(assignShortcut(shortcuts(), action, combo));
    setCapturing(null);
  };
  window.addEventListener('keydown', onKey, true);
  setShortcutsPanelOpen(true);
  onCleanup(() => {
    window.removeEventListener('keydown', onKey, true);
    setShortcutsPanelOpen(false);
  });

  const small = { height: '36px', padding: '0 14px', 'border-radius': '9px', background: 'transparent', border: '1px solid #38332E', color: '#C9C2B8', 'font-size': '14px', 'font-weight': '600', cursor: 'pointer', 'font-family': 'inherit' };
  // armado acá y no en el JSX: Solid aplica los spread de `style` después de las propiedades fijas y las pisa
  const primary = { ...small, background: '#FF6A1A', border: '1px solid #FF6A1A', color: '#131110', 'font-weight': '700' };

  return (
    <div style={{ position: 'fixed', inset: '0', background: 'rgba(0,0,0,0.6)', 'z-index': '60', display: 'grid', 'place-items': 'center' }}>
      <div data-shortcuts-panel style={{ width: 'min(560px, 94%)', 'max-height': '90%', 'overflow-y': 'auto', background: '#1B1917', border: '1px solid #38332E', 'border-radius': '14px', padding: '22px', display: 'flex', 'flex-direction': 'column', gap: '10px', color: '#F4F1EC' }}>
        <span style={{ 'font-size': '18px', 'font-weight': '700' }}>Atajos de teclado</span>
        <span style={{ 'font-size': '13px', color: '#A39B90', 'line-height': '1.5' }}>
          Hacé clic en un atajo y apretá la tecla que quieras (F2, una letra, un número, Ctrl + algo). Suprimir lo deja sin atajo. Las flechas y la barra espaciadora siempre pasan de diapositiva. Los atajos no actúan mientras escribís en un cuadro de texto.
        </span>
        <For each={SHORTCUT_ACTIONS}>
          {([action, label]) => (
            <div style={{ display: 'flex', 'align-items': 'center', gap: '10px', 'min-height': '42px', 'border-top': '1px solid #2B2724', 'padding-top': '8px' }}>
              <span style={{ flex: '1', 'font-size': '15px' }}>{label}</span>
              <button
                data-shortcut={action}
                onClick={() => setCapturing(capturing() === action ? null : action)}
                style={{
                  'min-width': '150px',
                  height: '36px',
                  padding: '0 12px',
                  'border-radius': '9px',
                  background: capturing() === action ? 'rgba(255,106,26,0.15)' : '#131110',
                  border: capturing() === action ? '1px solid #FF6A1A' : '1px solid #38332E',
                  color: capturing() === action ? '#FFB98C' : shortcuts()[action] ? '#F4F1EC' : '#6E675E',
                  'font-size': '14px',
                  'font-weight': '700',
                  cursor: 'pointer',
                  'font-family': 'inherit',
                }}
              >
                {capturing() === action ? 'Apretá una tecla…' : (shortcuts()[action] ?? 'Sin atajo')}
              </button>
            </div>
          )}
        </For>
        <div style={{ display: 'flex', 'justify-content': 'space-between', 'margin-top': '8px' }}>
          <button data-shortcuts-reset style={small} onClick={() => { setCapturing(null); saveShortcuts(DEFAULT_SHORTCUTS); }}>
            Restablecer
          </button>
          <button data-shortcuts-close style={primary} onClick={props.onClose}>
            Listo
          </button>
        </div>
      </div>
    </div>
  );
}
