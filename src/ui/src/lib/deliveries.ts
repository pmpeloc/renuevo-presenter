import { uploadDeck } from './deck';

// Presentaciones enviadas desde elrenuevo.ar. El host las baja y las comprueba; acá se importan los .zip
// (los apuntes salen del HTML, igual que al agregar una carpeta a mano) y se muestran los avisos.

export interface PendingDeck {
  id: string;
  version: number;
  title: string;
  files: string[];
}

export interface DeliveryNotice {
  id: string;
  text: string;
  sticky: boolean;
}

export interface DeliveriesState {
  pending: PendingDeck[];
  notices: DeliveryNotice[];
  replaced: Record<string, { kind: 'pptx' | 'html'; refId: string; title: string }>;
}

export async function fetchDeliveries(): Promise<DeliveriesState | null> {
  try {
    const response = await fetch('/api/deliveries');
    // sin entregas (pruebas, versión sin el servicio) la ruta no existe y contesta la página
    if (!response.ok || !response.headers.get('content-type')?.includes('json')) return null;
    return (await response.json()) as DeliveriesState;
  } catch {
    return null;
  }
}

const importing = new Set<string>();

/** Importa cada .zip pendiente una sola vez. Lo que falla por la red queda pendiente para la próxima. */
export async function importPending(pending: PendingDeck[]): Promise<void> {
  for (const deck of pending) {
    const key = `${deck.id}-${deck.version}`;
    if (importing.has(key)) continue;
    importing.add(key);
    try {
      const base = `/api/deliveries/${deck.id}/${deck.version}`;
      const files: File[] = [];
      for (const path of deck.files) {
        const response = await fetch(`${base}/files/${path.split('/').map(encodeURIComponent).join('/')}`);
        if (!response.ok) throw new Error(`${path}: ${response.status}`);
        files.push(new File([await response.blob()], path));
      }
      const result = await uploadDeck(files, deck);
      if ('error' in result && result.invalid) {
        await fetch(`${base}/failed`, {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ message: 'El .zip no trae diapositivas.' }),
        });
      }
    } catch {
      // el host sigue teniendo el archivo: se vuelve a probar
    } finally {
      importing.delete(key);
    }
  }
}
