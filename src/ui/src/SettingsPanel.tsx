import { toDataURL } from 'qrcode';
import { For, Show, createResource, createSignal } from 'solid-js';
import { post } from './lib/api';
import { projectionState } from './lib/state';

interface DisplaysInfo {
  displays: { device: string; width: number; height: number; primary: boolean }[];
  publicDevice: string | null;
  stageDevice: string | null;
}

interface SystemInfo {
  churchCodeSet: boolean;
  version: string;
  updateReady: string | null;
  supabaseUrl: string | null;
  supabaseKeySet: boolean;
  lanUrls: string[];
}

function SizeSlider(props: {
  label: string;
  value: number;
  min: number;
  max: number;
  step: number;
  testId: string;
  onInput: (value: number) => void;
}) {
  return (
    <div style={{ display: 'flex', 'align-items': 'center', gap: '10px' }}>
      <span style={{ 'font-size': '14px', width: '160px' }}>{props.label}</span>
      <input
        data-testid={props.testId}
        type="range"
        min={props.min}
        max={props.max}
        step={props.step}
        value={props.value}
        onInput={(e) => props.onInput(Number(e.currentTarget.value))}
        style={{ flex: '1', 'accent-color': '#FF6A1A', cursor: 'pointer' }}
      />
      <span style={{ width: '36px', 'text-align': 'right', 'font-size': '13px', color: '#A39B90', 'font-variant-numeric': 'tabular-nums' }}>
        {props.value}
      </span>
    </div>
  );
}

function PantallasSection(props: { onNeedsRestart: () => void }) {
  const state = projectionState;
  const [info, { refetch }] = createResource(
    async () => (await (await fetch('/api/system/displays')).json()) as DisplaysInfo,
  );
  const [restartNote, setRestartNote] = createSignal(false);

  const assign = async (role: 'public' | 'stage', device: string) => {
    await fetch('/api/system/displays', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        publicDevice: role === 'public' ? device : (info()?.publicDevice ?? ''),
        stageDevice: role === 'stage' ? device : (info()?.stageDevice ?? ''),
      }),
    });
    setRestartNote(true);
    props.onNeedsRestart();
    void refetch();
  };

  const label = (d: { device: string; width: number; height: number; primary: boolean }) =>
    `${d.device.replace('\\\\.\\', '')} — ${d.width}×${d.height}${d.primary ? ' (principal)' : ''}`;
  const selectStyle = {
    height: '42px',
    background: '#131110',
    border: '1px solid #38332E',
    'border-radius': '10px',
    color: '#F4F1EC',
    'font-size': '14px',
    padding: '0 10px',
    'font-family': 'inherit',
    flex: '1',
  };

  const toggleUppercase = () => {
    const display = state()?.display;
    if (display) void post('projection/display', { ...display, uppercase: !(display.uppercase ?? false) });
  };

  const setDisplay = (patch: Record<string, number>) => {
    const display = state()?.display;
    if (display) void post('projection/display', { ...display, ...patch });
  };

  return (
    <div style={{ display: 'flex', 'flex-direction': 'column', gap: '10px', 'border-top': '1px solid #2B2724', 'padding-top': '16px' }}>
      <span style={{ 'font-size': '13px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#A39B90' }}>PANTALLAS</span>
      <Show when={info()}>
        <div style={{ display: 'flex', gap: '10px', 'align-items': 'center' }}>
          <span style={{ 'font-size': '14px', width: '110px' }}>Salida pública</span>
          <select data-display-public style={selectStyle} onChange={(e) => void assign('public', e.currentTarget.value)}>
            <option value="" selected={!info()!.publicDevice}>Automática (primer monitor secundario)</option>
            <For each={info()!.displays}>
              {(d) => <option value={d.device} selected={info()!.publicDevice === d.device}>{label(d)}</option>}
            </For>
          </select>
        </div>
        <div style={{ display: 'flex', gap: '10px', 'align-items': 'center' }}>
          <span style={{ 'font-size': '14px', width: '110px' }}>Escenario</span>
          <select data-display-stage style={selectStyle} onChange={(e) => void assign('stage', e.currentTarget.value)}>
            <option value="" selected={!info()!.stageDevice}>Automática (segundo monitor secundario)</option>
            <For each={info()!.displays}>
              {(d) => <option value={d.device} selected={info()!.stageDevice === d.device}>{label(d)}</option>}
            </For>
          </select>
        </div>
        <Show when={restartNote()}>
          <span data-display-restart style={{ 'font-size': '13px', color: '#FFB98C' }}>Guardado — se aplica al reiniciar la app</span>
        </Show>
      </Show>
      <span style={{ 'font-size': '13px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#A39B90', 'margin-top': '8px' }}>
        TAMAÑO DE LETRA (SALIDA PÚBLICA)
      </span>
      <SizeSlider
        label="Letra de canciones"
        value={state()?.display.sizeVh ?? 10}
        min={5} max={20} step={1}
        testId="size-songs"
        onInput={(v) => setDisplay({ sizeVh: v })}
      />
      <SizeSlider
        label="Letra de versículos"
        value={state()?.display.verseSizeVh ?? state()?.display.sizeVh ?? 10}
        min={5} max={20} step={1}
        testId="size-verses"
        onInput={(v) => setDisplay({ verseSizeVh: v })}
      />
      <SizeSlider
        label="Cita bíblica"
        value={state()?.display.referenceSizeVh ?? 4.5}
        min={2} max={10} step={0.5}
        testId="size-reference"
        onInput={(v) => setDisplay({ referenceSizeVh: v })}
      />
      <label style={{ display: 'flex', 'align-items': 'center', gap: '10px', 'font-size': '14px', cursor: 'pointer', 'margin-top': '4px' }}>
        <input
          data-uppercase-check
          type="checkbox"
          checked={state()?.display.uppercase ?? false}
          onChange={toggleUppercase}
          style={{ width: '18px', height: '18px', 'accent-color': '#FF6A1A' }}
        />
        Mostrar las letras de las canciones en MAYÚSCULAS (editor, miniaturas y en vivo)
      </label>
    </div>
  );
}

export function SettingsPanel(props: { onClose: () => void }) {
  const [info, { refetch }] = createResource(
    async () => (await (await fetch('/api/system/info')).json()) as SystemInfo,
  );
  const [code, setCode] = createSignal('');
  const [saved, setSaved] = createSignal(false);
  const [supabaseUrl, setSupabaseUrl] = createSignal('');
  const [supabaseKey, setSupabaseKey] = createSignal('');
  const [supabaseSaved, setSupabaseSaved] = createSignal(false);
  const [needsRestart, setNeedsRestart] = createSignal(false);

  const saveSupabase = async () => {
    if (!supabaseUrl().trim() || !supabaseKey().trim()) return;
    const response = await fetch('/api/system/supabase', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ url: supabaseUrl().trim(), anonKey: supabaseKey().trim() }),
    });
    if (response.ok) {
      setSupabaseSaved(true);
      setNeedsRestart(true);
      setSupabaseKey('');
      void refetch();
    }
  };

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
      <div style={{ width: 'min(560px, 94vw)', 'max-height': '90vh', 'overflow-y': 'auto', background: '#1B1917', border: '1px solid #38332E', 'border-radius': '14px', padding: '22px', display: 'flex', 'flex-direction': 'column', gap: '18px', color: '#F4F1EC' }}>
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
          <span style={{ 'font-size': '13px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#A39B90' }}>SINCRONIZACIÓN (SUPABASE)</span>
          <span style={{ 'font-size': '14px', color: '#A39B90' }}>
            {info()?.supabaseKeySet
              ? `Configurada: ${info()!.supabaseUrl} (clave guardada). Para cambiarla, completá los dos campos.`
              : 'Sin configurar: la app funciona solo local. Pegá la URL del proyecto y la clave anónima (anon public) de Supabase.'}
          </span>
          <input
            data-supabase-url
            placeholder="https://xxxx.supabase.co"
            value={supabaseUrl()}
            onInput={(e) => setSupabaseUrl(e.currentTarget.value)}
            style={{ height: '44px', background: '#131110', border: '1px solid #38332E', 'border-radius': '10px', color: '#F4F1EC', 'font-size': '14px', padding: '0 12px', 'font-family': 'inherit' }}
          />
          <div style={{ display: 'flex', gap: '8px' }}>
            <input
              data-supabase-key
              type="password"
              placeholder="Clave anónima (anon public)"
              value={supabaseKey()}
              onInput={(e) => setSupabaseKey(e.currentTarget.value)}
              style={{ flex: '1', height: '44px', background: '#131110', border: '1px solid #38332E', 'border-radius': '10px', color: '#F4F1EC', 'font-size': '14px', padding: '0 12px', 'font-family': 'inherit' }}
            />
            <button
              data-supabase-save
              onClick={() => void saveSupabase()}
              style={{ height: '44px', padding: '0 18px', background: '#FF6A1A', border: 'none', 'border-radius': '10px', color: '#131110', 'font-size': '14px', 'font-weight': '700', cursor: 'pointer', 'font-family': 'inherit' }}
            >
              Guardar
            </button>
          </div>
          <Show when={supabaseSaved()}>
            <span data-supabase-saved style={{ 'font-size': '13px', color: '#FFB98C' }}>Guardado — se aplica al reiniciar la app</span>
          </Show>
        </div>

        <PantallasSection onNeedsRestart={() => setNeedsRestart(true)} />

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

        <div style={{ display: 'flex', 'justify-content': 'flex-end', gap: '8px' }}>
          <Show when={needsRestart() || info()?.updateReady}>
            <button
              data-settings-restart
              title="Cierra y vuelve a abrir la app para aplicar los cambios"
              onClick={() => void post('system/restart')}
              style={{ height: '42px', padding: '0 20px', background: '#FF6A1A', border: 'none', 'border-radius': '10px', color: '#131110', 'font-size': '14px', 'font-weight': '700', cursor: 'pointer', 'font-family': 'inherit' }}
            >
              Reiniciar
            </button>
          </Show>
          <button data-settings-close onClick={() => props.onClose()} style={{ height: '42px', padding: '0 20px', background: 'transparent', border: '1px solid #38332E', 'border-radius': '10px', color: '#C9C2B8', 'font-size': '14px', 'font-weight': '600', cursor: 'pointer', 'font-family': 'inherit' }}>
            Cerrar
          </button>
        </div>
      </div>
    </div>
  );
}
