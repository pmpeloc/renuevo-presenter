export function post(path: string, body?: unknown): Promise<Response> {
  return fetch(`/api/${path}`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body ?? {}),
  });
}

export function sendMedia(method: string, path: string, body?: unknown): Promise<Response> {
  return fetch(`/api/media/${path}`, {
    method,
    headers: { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
}

/** Imagen chica de un medio: la propia imagen, o el cuadro fijo que se guarda de cada video. */
export const mediaThumb = (media: { kind: string; file: string | null; hash: string }) =>
  media.kind === 'image' ? `/media/${media.file}` : `/media/${media.hash}.jpg`;
