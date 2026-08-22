import { toDataURL } from 'qrcode';
import { For, Show, createResource, createSignal } from 'solid-js';

interface SystemInfo {
  churchCodeSet: boolean;
  version: string;
  updateReady: string | null;
  lanUrls: string[];
}

export function SettingsPanel(props: { onClose: () => void }) {
  const [info, { refetch }] = createResource(
    async () => (await (await fetch('/api/system/info')).json()) as SystemInfo,
  );
  const [code, setCode] = createSignal('');
  const [saved, setSaved] = createSignal(false);

  const save = async () => {
    if (!code().trim()) return;
    const response = await fetch('/api/system/church-code', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ code: code().trim() }),
    });
    if (response.ok) {
      setSaved(true);
      setCode('');
      void refetch();
    }
  };

  return (
    <div style={{ position: 'fixed', inset: '0', background: 'rgba(0,0,0,0.6)', 'z-index': '50', display: 'grid', 'place-items': 'center' }}>
      <div style={{ width: 'min(560px, 94vw)', background: '#1B1917', border: '1px solid #38332E', 'border-radius': '14px', padding: '22px', display: 'flex', 'flex-direction': 'column', gap: '18px', color: '#F4F1EC' }}>
        <div style={{ display: 'flex', 'align-items': 'baseline', gap: '10px' }}>
          <span style={{ 'font-size': '18px', 'font-weight': '700' }}>Ajustes</span>
          <span data-app-version style={{ 'font-size': '13px', color: '#6E675E' }}>v{info()?.version ?? '…'}</span>
          <Show when={info()?.updateReady}>
            <span data-update-ready style={{ 'font-size': '13px', 'font-weight': '600', color: '#6FBF73' }}>
              Actualización v{info()!.updateReady} descargada — se aplica al reiniciar la app
            </span>
          </Show>
        </div>

        <div style={{ display: 'flex', 'flex-direction': 'column', gap: '8px' }}>
          <span style={{ 'font-size': '13px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#A39B90' }}>CÓDIGO DE IGLESIA</span>
          <span style={{ 'font-size': '14px', color: '#A39B90' }}>
            {info()?.churchCodeSet
              ? 'Ya hay un código configurado. Escribí uno nuevo para reemplazarlo (los dispositivos deberán volver a ingresarlo).'
              : 'Sin código no se puede entrar desde otros dispositivos (remoto y editor).'}
          </span>
          <div style={{ display: 'flex', gap: '8px' }}>
            <input
              data-settings-code
              placeholder="Código nuevo"
              value={code()}
              onInput={(e) => setCode(e.currentTarget.value)}
              style={{ flex: '1', height: '44px', background: '#131110', border: '1px solid #38332E', 'border-radius': '10px', color: '#F4F1EC', 'font-size': '15px', padding: '0 12px', 'font-family': 'inherit' }}
            />
            <button data-settings-save onClick={() => void save()} style={{ height: '44px', padding: '0 18px', background: '#FF6A1A', border: 'none', 'border-radius': '10px', color: '#131110', 'font-size': '14px', 'font-weight': '700', cursor: 'pointer', 'font-family': 'inherit' }}>
              Guardar
            </button>
          </div>
          <Show when={saved()}>
            <span data-settings-saved style={{ 'font-size': '14px', color: '#6FBF73' }}>Código guardado</span>
          </Show>
        </div>

        <div style={{ display: 'flex', 'flex-direction': 'column', gap: '8px', 'border-top': '1px solid #2B2724', 'padding-top': '16px' }}>
          <span style={{ 'font-size': '13px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#A39B90' }}>ACCESO DESDE LA RED</span>
          <span style={{ 'font-size': '14px', color: '#A39B90' }}>
            Escaneá el QR con el celular (mismo wifi) — funciona aunque cambie la IP de esta computadora:
          </span>
          <For each={info()?.lanUrls ?? []}>
            {(url) => {
              const [qr] = createResource(() =>
                toDataURL(`${url}/remote`, { width: 180, margin: 1, color: { dark: '#131110', light: '#F4F1EC' } }),
              );
              return (
                <div style={{ display: 'flex', gap: '14px', 'align-items': 'center', padding: '10px 12px', background: '#131110', border: '1px solid #2B2724', 'border-radius': '10px' }}>
                  <Show when={qr()}>
                    <img data-remote-qr src={qr()!} alt="QR del remoto" style={{ width: '120px', height: '120px', 'border-radius': '8px' }} />
                  </Show>
                  <div style={{ display: 'flex', 'flex-direction': 'column', gap: '4px' }}>
                    <span style={{ 'font-size': '14px', 'font-weight': '600' }}>Remoto: {url}/remote</span>
                    <span style={{ 'font-size': '14px', color: '#C9C2B8' }}>Editor de canciones: {url}/editor</span>
                    <span style={{ 'font-size': '12px', color: '#6E675E' }}>En Chrome: menú ⋮ → "Agregar a pantalla de inicio" para dejarla como app</span>
                  </div>
                </div>
              );
            }}
          </For>
        </div>

        <div style={{ display: 'flex', 'justify-content': 'flex-end' }}>
          <button data-settings-close onClick={() => props.onClose()} style={{ height: '42px', padding: '0 20px', background: 'transparent', border: '1px solid #38332E', 'border-radius': '10px', color: '#C9C2B8', 'font-size': '14px', 'font-weight': '600', cursor: 'pointer', 'font-family': 'inherit' }}>
            Cerrar
          </button>
        </div>
      </div>
    </div>
  );
}
