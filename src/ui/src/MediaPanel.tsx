import { For, Show, createEffect, createResource, createSignal } from 'solid-js';
import { post } from './lib/api';
import { mediaThumbWidth, setMediaThumbWidth } from './lib/prefs';
import { catalogMediaRev, currentSyncStatus, mediaProgressMap, projectionState } from './lib/state';

interface MediaRecord {
  id: string;
  hash: string;
  kind: string;
  originalName: string;
  file: string | null;
  status: string;
  error: string | null;
  localOnly: boolean;
}

// Footer de medios: pestañas Videos/Imágenes, agregar + arrastrar y soltar,
// progreso de la cola visible, clic = fondo al vuelo.
export function MediaPanel() {
  const state = projectionState;
  const [kind, setKind] = createSignal<'video' | 'image'>('video');
  const [dragging, setDragging] = createSignal(false);
  let fileInput!: HTMLInputElement;

  const [items, { refetch }] = createResource(
    () => kind(),
    async (k) => (await (await fetch(`/api/media?kind=${k}`)).json()) as MediaRecord[],
  );
  createEffect(() => {
    void catalogMediaRev();
    void refetch();
  });

  const upload = async (files: FileList | File[]) => {
    const form = new FormData();
    for (const file of files) form.append('files', file);
    await fetch('/api/media/upload', { method: 'POST', body: form });
  };

  const inUse = (media: MediaRecord) =>
    media.file !== null && state()?.backgroundUrl === `/media/${media.file}`;

  // Aviso de espacio en la nube (plan gratuito de Supabase): naranja al 80 %, rojo al 95 %.
  const storageUse = () => {
    const status = currentSyncStatus();
    if (!status || status.storageLimitBytes <= 0) return null;
    const ratio = status.storageBytes / status.storageLimitBytes;
    if (ratio < 0.8) return null;
    const gb = (bytes: number) => (bytes / 1_000_000_000).toFixed(2).replace('.', ',');
    return {
      critical: ratio >= 0.95,
      text: `Nube: ${gb(status.storageBytes)} GB de ${gb(status.storageLimitBytes)} GB usados${
        ratio >= 0.95 ? ' — límite casi lleno, las subidas van a empezar a fallar' : ' — cerca del límite del plan gratuito'
      }`,
    };
  };

  const thumbnail = (media: MediaRecord) =>
    media.kind === 'image' ? `/media/${media.file}` : `/media/${media.hash}.jpg`;

  return (
    <div
      data-media-panel
      onDragOver={(e) => {
        e.preventDefault();
        setDragging(true);
      }}
      onDragLeave={() => setDragging(false)}
      onDrop={(e) => {
        e.preventDefault();
        setDragging(false);
        if (e.dataTransfer?.files.length) void upload(e.dataTransfer.files);
      }}
      style={{
        'flex-shrink': '0',
        'border-top': dragging() ? '2px dashed #FF6A1A' : '1px solid #2B2724',
        display: 'flex',
        'flex-direction': 'column',
        background: dragging() ? 'rgba(255,106,26,0.05)' : 'transparent',
      }}
    >
      <Show when={storageUse()}>
        <div
          data-storage-warning
          style={{
            padding: '6px 16px',
            'font-size': '13px',
            'font-weight': '600',
            color: storageUse()!.critical ? '#FFFFFF' : '#FFB98C',
            background: storageUse()!.critical ? '#B3261E' : 'rgba(255,106,26,0.12)',
            'border-bottom': '1px solid #2B2724',
          }}
        >
          {storageUse()!.text}
        </div>
      </Show>
      <div style={{ display: 'flex', 'align-items': 'center', gap: '4px', height: '44px', padding: '0 16px' }}>
        <For each={[['video', 'Videos'], ['image', 'Imágenes']] as const}>
          {([key, label]) => (
            <button
              data-media-tab={key}
              onClick={() => setKind(key)}
              style={{
                background: 'none',
                border: 'none',
                'border-bottom': kind() === key ? '3px solid #FF6A1A' : '3px solid transparent',
                color: kind() === key ? '#FF6A1A' : '#A39B90',
                'font-size': '15px',
                'font-weight': kind() === key ? '700' : '600',
                height: '100%',
                padding: '0 16px',
                cursor: 'pointer',
                'font-family': 'inherit',
              }}
            >
              {label}
            </button>
          )}
        </For>
        <div style={{ flex: '1' }}></div>
        <div style={{ display: 'flex', 'align-items': 'center', gap: '8px', 'margin-right': '14px' }} title="Tamaño de las miniaturas">
          <span style={{ 'font-size': '12px', color: '#6E675E' }}>Tamaño</span>
          <input
            data-media-size
            type="range"
            min="120"
            max="280"
            step="20"
            value={mediaThumbWidth()}
            onInput={(e) => setMediaThumbWidth(Number(e.currentTarget.value))}
            style={{ width: '100px', 'accent-color': '#FF6A1A' }}
          />
        </div>
        <span style={{ 'font-size': '13px', color: '#6E675E', 'margin-right': '12px' }}>o arrastrá archivos acá</span>
        <button
          data-media-add
          onClick={() => fileInput.click()}
          style={{ display: 'flex', 'align-items': 'center', gap: '8px', height: '34px', padding: '0 14px', 'border-radius': '8px', background: '#1E1B18', border: '1px solid #38332E', color: '#F4F1EC', 'font-size': '14px', 'font-weight': '600', cursor: 'pointer', 'font-family': 'inherit' }}
        >
          + Agregar
        </button>
        <input
          ref={fileInput}
          type="file"
          multiple
          accept="video/*,image/*"
          style={{ display: 'none' }}
          onChange={(e) => {
            if (e.currentTarget.files?.length) void upload(e.currentTarget.files);
            e.currentTarget.value = '';
          }}
        />
      </div>
      <div style={{ display: 'flex', gap: '12px', padding: '4px 16px 14px 16px', 'overflow-x': 'auto' }}>
        <For each={items() ?? []}>
          {(media) => (
            <div
              data-media-thumb
              data-status={media.status}
              title={media.error ?? media.originalName}
              onClick={() => {
                if (media.status === 'ready') {
                  void post('projection/background', { mediaId: inUse(media) ? null : media.id });
                }
              }}
              style={{
                position: 'relative',
                width: `${mediaThumbWidth()}px`,
                height: `${Math.round((mediaThumbWidth() * 9) / 16)}px`,
                'flex-shrink': '0',
                'border-radius': '9px',
                overflow: 'hidden',
                border: inUse(media) ? '2px solid #FF6A1A' : media.status === 'error' ? '1px solid #B3261E' : '1px solid #2B2724',
                background: '#1B1917',
                cursor: media.status === 'ready' ? 'pointer' : 'default',
                display: 'flex',
                'align-items': 'center',
                'justify-content': 'center',
              }}
            >
              <Show when={media.status === 'ready'}>
                <img src={thumbnail(media)} alt={media.originalName} style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', 'object-fit': 'cover' }} />
              </Show>
              <Show when={media.status === 'pending'}>
                <span style={{ 'font-size': '13px', color: '#A39B90' }}>En cola…</span>
              </Show>
              <Show when={media.status === 'processing'}>
                <div style={{ display: 'flex', 'flex-direction': 'column', 'align-items': 'center', gap: '8px' }}>
                  <span style={{ 'font-size': '13px', color: '#A39B90' }}>
                    Optimizando… {Math.round((mediaProgressMap()[media.id] ?? 0) * 100)}%
                  </span>
                  <div style={{ width: '120px', height: '6px', 'border-radius': '3px', background: '#2B2724', overflow: 'hidden' }}>
                    <div style={{ width: `${Math.round((mediaProgressMap()[media.id] ?? 0) * 100)}%`, height: '100%', background: '#FF6A1A' }}></div>
                  </div>
                </div>
              </Show>
              <Show when={media.status === 'error'}>
                <span style={{ 'font-size': '12px', color: '#E28B86', padding: '0 8px', 'text-align': 'center' }}>Error al optimizar</span>
              </Show>
              <Show when={inUse(media)}>
                <span data-in-use style={{ position: 'absolute', top: '6px', right: '7px', padding: '2px 8px', 'border-radius': '999px', background: '#FF6A1A', color: '#131110', 'font-size': '10px', 'font-weight': '800' }}>
                  EN USO
                </span>
              </Show>
              <Show when={media.localOnly}>
                <span
                  data-local-only
                  title="Supera el límite de subida del plan gratuito de Supabase (50 MB por archivo): está disponible solo en esta computadora. Con un plan mayor se podrá subir."
                  style={{ position: 'absolute', top: '6px', left: '7px', padding: '2px 8px', 'border-radius': '999px', background: 'rgba(0,0,0,0.75)', border: '1px solid #5C554D', color: '#C9C2B8', 'font-size': '10px', 'font-weight': '700' }}
                >
                  SOLO LOCAL
                </span>
              </Show>
              <span style={{ position: 'absolute', bottom: '6px', left: '8px', right: '8px', 'font-size': '12px', 'font-weight': '600', color: '#FFFFFF', 'text-shadow': '0 1px 4px rgba(0,0,0,0.9)', overflow: 'hidden', 'text-overflow': 'ellipsis', 'white-space': 'nowrap' }}>
                {media.originalName}
              </span>
            </div>
          )}
        </For>
      </div>
    </div>
  );
}
