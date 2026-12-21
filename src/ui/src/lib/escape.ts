import { onCleanup } from 'solid-js';

// Pila de ventanas que se cierran con Esc: solo responde la de arriba de todo (la última que se
// abrió). Cada ventana decide qué hacer en su manejador (cerrarse, o no si tiene cambios sin guardar).
const stack: Array<() => void> = [];
let listening = false;

interface EscapeEvent {
  key: string;
  defaultPrevented?: boolean;
  isComposing?: boolean;
  repeat?: boolean;
}

// Devuelve true si la tecla fue para la ventana de arriba.
export function handleEscape(event: EscapeEvent): boolean {
  if (event.key !== 'Escape' || event.defaultPrevented || event.isComposing || event.repeat) return false;
  const top = stack[stack.length - 1];
  if (!top) return false;
  top();
  return true;
}

export function pushEscape(handler: () => void): () => void {
  stack.push(handler);
  // fase de burbuja: lo que ya usa Esc por dentro (menú Formato, captura de atajos, renombres)
  // la frena antes y tiene prioridad
  if (!listening && typeof window !== 'undefined') {
    listening = true;
    window.addEventListener('keydown', (event) => void handleEscape(event));
  }
  return () => {
    const index = stack.lastIndexOf(handler);
    if (index >= 0) stack.splice(index, 1);
  };
}

// Para usar dentro de un componente: Esc ejecuta `handler` mientras la ventana esté montada y arriba.
export function useEscape(handler: () => void): void {
  onCleanup(pushEscape(handler));
}
