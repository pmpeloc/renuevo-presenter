import { toDataURL } from 'qrcode';
import { createEffect, For, Show, createResource, createSignal, onCleanup } from 'solid-js';
import { post } from './lib/api';
import { useEscape } from './lib/escape';
import {
  animatedPreview,
  setAnimatedPreview,
  setSettingsCodeOpen,
  setSettingsObsOpen,
  setSettingsScreensOpen,
  setSettingsSyncOpen,
  settingsCodeOpen,
  settingsObsOpen,
  settingsScreensOpen,
  settingsSyncOpen,
} from './lib/prefs';
import { TEXT_COLORS } from './lib/richText';
import { projectionState } from './lib/state';
import { ShortcutsPanel } from './ShortcutsPanel';

// Colores legibles sobre #1B1917 para la versión; cambia cada vez que se abre Ajustes
const VERSION_COLORS = ['#FF6A1A', '#6FBF73', '#5BC0EB', '#B497FF', '#FFD400', '#FF8FB1', '#4FD1C5', '#F4A261'];
let lastVersionColor = '';
function nextVersionColor() {
  const options = VERSION_COLORS.filter((c) => c !== lastVersionColor);
  lastVersionColor = options[Math.floor(Math.random() * options.length)];
  return lastVersionColor;
}

const sectionTitle = {
  display: 'flex',
  'align-items': 'center',
  gap: '6px',
  padding: '0',
  background: 'transparent',
  border: 'none',
  cursor: 'pointer',
  'font-family': 'inherit',
  'font-size': '13px',
  'font-weight': '700',
  'letter-spacing': '1.5px',
  color: '#A39B90',
  'text-align': 'left',
} as const;

function CollapseTitle(props: { id: string; open: boolean; onToggle: () => void; children: string }) {
  return (
    <button data-collapse={props.id} aria-expanded={props.open} onClick={() => props.onToggle()} style={sectionTitle}>
      <span style={{ width: '12px' }}>{props.open ? '▾' : '▸'}</span>
      {props.children}
    </button>
  );
}

interface Telemetry {
  now: { cpu: number; app: number; web: number; ffmpeg: number; freeMb: number } | null;
  stallCount: number;
  stalls: { at: string; kind: string; ms: number; context: string }[];
}

// Monitor de recursos: trabaja solo, de fondo. Acá apenas se asoma, en un renglón que se pone al día
// mientras Ajustes está abierto; el detalle de los últimos frenos sale al dejar el mouse encima.
function MonitorLine() {
  const [data, { refetch }] = createResource(async () => {
    const response = await fetch('/api/telemetry');
    return response.ok ? ((await response.json()) as Telemetry) : undefined;
  });
  const timer = setInterval(() => void refetch(), 5000);
  onCleanup(() => clearInterval(timer));
  const stalls = () => data.latest?.stalls ?? [];
  return (
    <Show when={data.latest?.now}>
      {(now) => (
        <span
          data-monitor
          title={
            stalls().length
              ? `Últimos frenos:\n${stalls().map((s) => `${new Date(s.at).toLocaleTimeString('es-AR')} · ${(s.ms / 1000).toFixed(1).replace('.', ',')} s · ${s.kind} · ${s.context}`).join('\n')}`
              : 'Monitor de recursos: todavía no se trabó nada desde que se abrió la app'
          }
          style={{ color: '#A39B90', 'margin-left': '12px' }}
        >
          Procesador {Math.round(now().cpu)} % (la app {Math.round(now().app + now().web + now().ffmpeg)} %) · Memoria libre {(now().freeMb / 1024).toFixed(1).replace('.', ',')} GB · Frenos: {data.latest!.stallCount}
        </span>
      )}
    </Show>
  );
}

// Transmisión: OBS (fuente «Navegador») abre una de estas direcciones. Anda sin internet: todo
// sale de esta compu por la red local, a la misma hora que el proyector.
function ObsSection(props: { lanUrls: string[]; hostUrl?: string }) {
  const open = () => settingsObsOpen() === 1;
  const [copied, setCopied] = createSignal<string | null>(null);
  const copy = (text: string) => {
    void navigator.clipboard?.writeText(text).then(() => {
      setCopied(text);
      setTimeout(() => copied() === text && setCopied(null), 2000);
    });
  };
  const row = (key: string, label: string, url: string) => (
    <div style={{ display: 'flex', 'align-items': 'center', gap: '10px', padding: '8px 12px', background: '#131110', border: '1px solid #2B2724', 'border-radius': '10px' }}>
      <div style={{ flex: '1', 'min-width': '0', display: 'flex', 'flex-direction': 'column', gap: '2px' }}>
        <span style={{ 'font-size': '13px', color: '#A39B90' }}>{label}</span>
        <span data-obs-url={key} style={{ 'font-size': '14px', 'font-weight': '600', 'word-break': 'break-all' }}>{url}</span>
      </div>
      <button
        data-obs-copy={key}
        onClick={() => copy(url)}
        style={{ height: '34px', padding: '0 12px', 'flex-shrink': '0', background: copied() === url ? '#FF6A1A' : 'transparent', border: '1px solid #FF6A1A', 'border-radius': '8px', color: copied() === url ? '#131110' : '#FFB98C', 'font-size': '13px', 'font-weight': '700', cursor: 'pointer', 'font-family': 'inherit' }}
      >
        {copied() === url ? 'Copiada' : 'Copiar'}
      </button>
    </div>
  );
  return (
    <div style={{ display: 'flex', 'flex-direction': 'column', gap: '8px', 'border-top': '1px solid #2B2724', 'padding-top': '12px' }}>
      <CollapseTitle id="obs" open={open()} onToggle={() => setSettingsObsOpen(open() ? 0 : 1)}>TRANSMISIÓN (OBS)</CollapseTitle>
      <Show when={open()}>
        <span style={{ 'font-size': '14px', color: '#A39B90', 'line-height': '1.5' }}>
          En OBS: Fuentes → + → Navegador → pegá una dirección, ancho 1920 y alto 1080. Sale lo mismo que en el
          proyector, al mismo tiempo y sin internet.
        </span>
        {row('fondo', 'En esta compu · con el fondo', `${window.location.origin}/output/obs`)}
        {row('letras', 'En esta compu · solo letras (fondo transparente, para poner sobre la cámara)', `${window.location.origin}/output/obs?fondo=no`)}
        <Show when={props.hostUrl}>
          <span style={{ 'font-size': '13px', color: '#A39B90', 'line-height': '1.5' }}>
            Desde otra compu de la misma red (hasta varias a la vez): cambiá TU-CÓDIGO por el código de iglesia. Va
            con el nombre de esta compu, así queda conectada aunque el router le cambie la IP o se actualice la app.
          </span>
          {row('red-fondo', 'Otra compu · con el fondo', `${props.hostUrl}/output/obs?codigo=TU-CÓDIGO`)}
          {row('red-letras', 'Otra compu · solo letras', `${props.hostUrl}/output/obs?fondo=no&codigo=TU-CÓDIGO`)}
        </Show>
        <Show when={props.lanUrls.length > 0}>
          <span data-obs-ip style={{ 'font-size': '12px', color: '#6E675E', 'line-height': '1.5' }}>
            Si la otra compu no la encuentra por el nombre, usá la IP: {props.lanUrls.map((url) => `${url}/output/obs`).join(' · ')}
          </span>
        </Show>
      </Show>
    </div>
  );
}

interface DisplaysInfo {
  displays: { device: string; width: number; height: number; primary: boolean }[];
  publicDevice: string | null;
  stageDevice: string | null;
}

interface UpdateStatus {
  state: 'idle' | 'checking' | 'downloading' | 'ready' | 'latest' | 'failed' | 'manual';
  target: string | null;
  progress: number;
  problem: string | null;
}

const updateText = (s: UpdateStatus) => {
  switch (s.state) {
    case 'checking':
      return 'Buscando…';
    case 'downloading':
      return `Bajando la v${s.target}: ${s.progress} %`;
    case 'ready':
      return `La v${s.target} está lista: se instala al reiniciar o cerrar la app.`;
    case 'latest':
      return 'Ya tenés la última versión.';
    case 'failed':
      return `No se pudo actualizar. ${s.problem ?? ''}`;
    case 'manual':
      return 'Esta copia no se actualiza sola: hay que instalarla con el instalador.';
    default:
      return '';
  }
};

// La app sigue buscando sola al abrir y cada hora; esto es para no tener que esperar.
function UpdateLine(props: { onReady: () => void }) {
  const [status, { refetch }] = createResource(async () => {
    const response = await fetch('/api/system/update');
    return response.ok ? ((await response.json()) as UpdateStatus) : undefined;
  });
  const timer = setInterval(() => void refetch(), 1000);
  onCleanup(() => clearInterval(timer));
  const state = () => status.latest?.state;
  const busy = () => state() === 'checking' || state() === 'downloading';
  createEffect(() => {
    if (state() === 'ready') props.onReady();
  });
  const check = async () => {
    await fetch('/api/system/update/check', { method: 'POST' });
    void refetch();
  };
  return (
    <Show when={status.latest}>
      {(now) => (
        <div style={{ display: 'flex', 'align-items': 'center', gap: '10px', 'margin-top': '6px' }}>
          <button
            data-update-check
            disabled={busy() || state() === 'ready'}
            onClick={() => void check()}
            style={{ height: '30px', padding: '0 12px', 'flex-shrink': '0', background: 'transparent', border: '1px solid #38332E', 'border-radius': '8px', color: '#C9C2B8', 'font-size': '13px', 'font-weight': '600', cursor: busy() || state() === 'ready' ? 'default' : 'pointer', opacity: busy() || state() === 'ready' ? '0.5' : '1', 'font-family': 'inherit' }}
          >
            Buscar actualización
          </button>
          <span data-update-status style={{ 'font-size': '13px', color: state() === 'failed' || state() === 'manual' ? '#FF9A62' : '#A39B90' }}>{updateText(now())}</span>
        </div>
      )}
    </Show>
  );
}

interface SystemInfo {
  churchCodeSet: boolean;
  version: string;
  updateReady: string | null;
  supabaseUrl: string | null;
  supabaseKeySet: boolean;
  lanUrls: string[];
  hostUrl?: string;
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

// Estilo general del texto: una fila para las canciones y otra para los versículos.
function TextStyleRow(props: {
  label: string;
  kind: 'song' | 'verse';
  color: string | null | undefined;
  bold: boolean;
  italic: boolean;
  underline: boolean;
  onChange: (patch: Record<string, string | boolean>) => void;
}) {
  // los versículos guardan sus campos con prefijo: verseColor, verseBold…
  const field = (name: string) => (props.kind === 'song' ? name : `verse${name[0].toUpperCase()}${name.slice(1)}`);
  const current = () => (props.color ?? '#FFFFFF').toUpperCase();
  const swatch = (color: string) => ({
    width: '26px',
    height: '26px',
    'border-radius': '50%',
    border: current() === color ? '2px solid #FF6A1A' : '2px solid #38332E',
    background: color,
    cursor: 'pointer',
    padding: '0',
    'flex-shrink': '0',
  });
  const toggle = (on: boolean) => ({
    width: '34px',
    height: '32px',
    'border-radius': '8px',
    background: on ? '#FF6A1A' : '#131110',
    border: on ? '1px solid #FF6A1A' : '1px solid #38332E',
    color: on ? '#131110' : '#F4F1EC',
    'font-size': '15px',
    cursor: 'pointer',
    'font-family': 'inherit',
    'flex-shrink': '0',
  });
  return (
    <div style={{ display: 'flex', 'align-items': 'center', gap: '6px', 'flex-wrap': 'wrap' }}>
      <span style={{ 'font-size': '14px', width: '110px' }}>{props.label}</span>
      <For each={TEXT_COLORS}>
        {(color) => (
          <button data-style-color={`${props.kind}:${color}`} title={`Color ${color}`} style={swatch(color)} onClick={() => props.onChange({ [field('color')]: color })}></button>
        )}
      </For>
      <input
        data-style-color-custom={props.kind}
        type="color"
        title="Otro color"
        value={current()}
        onChange={(e) => props.onChange({ [field('color')]: e.currentTarget.value.toUpperCase() })}
        style={{ width: '32px', height: '30px', padding: '0', border: '1px solid #38332E', 'border-radius': '6px', background: '#131110', cursor: 'pointer' }}
      />
      <span style={{ width: '1px', height: '22px', background: '#38332E', margin: '0 4px' }}></span>
      <button data-style-toggle={`${props.kind}:bold`} title="Negrita" style={toggle(props.bold)} onClick={() => props.onChange({ [field('bold')]: !props.bold })}>
        <b>N</b>
      </button>
      <button data-style-toggle={`${props.kind}:italic`} title="Cursiva" style={toggle(props.italic)} onClick={() => props.onChange({ [field('italic')]: !props.italic })}>
        <i>K</i>
      </button>
      <button data-style-toggle={`${props.kind}:underline`} title="Subrayado" style={toggle(props.underline)} onClick={() => props.onChange({ [field('underline')]: !props.underline })}>
        <u>S</u>
      </button>
    </div>
  );
}

function PantallasSection(props: { onNeedsRestart: () => void; open: boolean; onToggle: () => void }) {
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

  const setDisplay = (patch: Record<string, number | string | boolean>) => {
    const display = state()?.display;
    if (display) void post('projection/display', { ...display, ...patch });
  };

  const positionButton = (active: boolean) => ({
    width: '64px',
    height: '32px',
    border: 'none',
    cursor: 'pointer',
    background: active ? 'rgba(255,106,26,0.2)' : 'transparent',
    color: active ? '#FF6A1A' : '#A39B90',
    'font-size': '12px',
    'font-weight': '700',
    'font-family': 'inherit',
  });

  return (
    <div style={{ display: 'flex', 'flex-direction': 'column', gap: '10px' }}>
      <CollapseTitle id="screens" open={props.open} onToggle={props.onToggle}>PANTALLAS</CollapseTitle>
      <Show when={props.open}>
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
        value={state()?.display.verseSizeVh ?? 10}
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
      <span style={{ 'font-size': '13px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#A39B90', 'margin-top': '8px' }}>
        COLOR Y ESTILO DE LETRA (SALIDA PÚBLICA)
      </span>
      <TextStyleRow
        label="Canciones"
        kind="song"
        color={state()?.display.color}
        bold={state()?.display.bold ?? true}
        italic={state()?.display.italic ?? false}
        underline={state()?.display.underline ?? false}
        onChange={setDisplay}
      />
      <TextStyleRow
        label="Versículos"
        kind="verse"
        color={state()?.display.verseColor}
        bold={state()?.display.verseBold ?? true}
        italic={state()?.display.verseItalic ?? false}
        underline={state()?.display.verseUnderline ?? false}
        onChange={setDisplay}
      />
      {/* antes eran tres botones sobre la vista previa del operador */}
      <div style={{ display: 'flex', 'align-items': 'center', gap: '6px' }}>
        <span style={{ 'font-size': '14px', width: '110px' }}>Posición</span>
        <div style={{ display: 'flex', border: '1px solid #38332E', 'border-radius': '9px', overflow: 'hidden' }}>
          <For each={[['top', 'Arriba'], ['middle', 'Medio'], ['bottom', 'Abajo']] as const}>
            {([position, label]) => (
              <button data-pos={position} onClick={() => setDisplay({ position })} style={positionButton((state()?.display.position ?? 'middle') === position)}>
                {label}
              </button>
            )}
          </For>
        </div>
      </div>
      <span style={{ 'font-size': '12px', color: '#6E675E' }}>
        Para dar formato solo a una palabra o frase de una canción, abrí la canción con Editar y usá los botones de arriba de la letra.
      </span>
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
      <label style={{ display: 'flex', 'align-items': 'center', gap: '10px', 'font-size': '14px', cursor: 'pointer' }}>
        <input
          data-animated-preview
          type="checkbox"
          checked={animatedPreview() === 1}
          onChange={(e) => setAnimatedPreview(e.currentTarget.checked ? 1 : 0)}
          style={{ width: '18px', height: '18px', 'accent-color': '#FF6A1A' }}
        />
        Ver el video de fondo en movimiento en la vista previa (solo en esta compu; apagalo si se pone lenta)
      </label>
      </Show>
    </div>
  );
}

export function SettingsPanel(props: { onClose: () => void }) {
  useEscape(() => props.onClose());
  const [info, { refetch }] = createResource(
    async () => (await (await fetch('/api/system/info')).json()) as SystemInfo,
  );
  const [code, setCode] = createSignal('');
  const [saved, setSaved] = createSignal(false);
  const [supabaseUrl, setSupabaseUrl] = createSignal('');
  const [supabaseKey, setSupabaseKey] = createSignal('');
  const [supabaseSaved, setSupabaseSaved] = createSignal(false);
  const [needsRestart, setNeedsRestart] = createSignal(false);
  const [shortcutsOpen, setShortcutsOpen] = createSignal(false);
  const versionColor = nextVersionColor();
  const codeOpen = () => settingsCodeOpen() === 1;
  const syncOpen = () => settingsSyncOpen() === 1;
  const screensOpen = () => settingsScreensOpen() === 1;
  // con código y sincronización contraídos sobra lugar: el QR se agranda
  const qrSize = () => (!codeOpen() && !syncOpen() ? 220 : 104);
  const smallButton = {
    height: '30px',
    padding: '0 12px',
    background: 'transparent',
    border: '1px solid #38332E',
    'border-radius': '8px',
    color: '#C9C2B8',
    'font-size': '13px',
    'font-weight': '600',
    cursor: 'pointer',
    'font-family': 'inherit',
  };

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
      {/* Ancha y en dos columnas: entra entera en la pantalla sin tener que desplazarse */}
      <div data-settings-panel style={{ 'box-sizing': 'border-box', width: 'min(1140px, 96%)', 'max-height': '94%', 'overflow-y': 'auto', background: '#1B1917', border: '1px solid #38332E', 'border-radius': '14px', padding: '18px 22px', display: 'flex', 'flex-direction': 'column', gap: '12px', color: '#F4F1EC' }}>
        <div style={{ display: 'flex', 'align-items': 'baseline', gap: '10px' }}>
          <span style={{ 'font-size': '18px', 'font-weight': '700' }}>Ajustes</span>
          <button data-shortcuts-btn title="Atajos de teclado" onClick={() => setShortcutsOpen(true)} style={smallButton}>
            Atajos
          </button>
          <Show when={info()?.updateReady}>
            <span data-update-ready style={{ 'font-size': '13px', 'font-weight': '600', color: '#6FBF73' }}>
              Actualización v{info()!.updateReady} descargada — se aplica al reiniciar la app
            </span>
          </Show>
        </div>

        <div style={{ display: 'flex', 'flex-wrap': 'wrap', 'align-items': 'flex-start', gap: '14px 28px' }}>
        <div style={{ flex: '1 1 440px', 'min-width': '0', display: 'flex', 'flex-direction': 'column', gap: '12px' }}>
        <div style={{ display: 'flex', 'flex-direction': 'column', gap: '8px' }}>
          <CollapseTitle id="code" open={codeOpen()} onToggle={() => setSettingsCodeOpen(codeOpen() ? 0 : 1)}>CÓDIGO DE IGLESIA</CollapseTitle>
          <Show when={codeOpen()}>
          <span style={{ 'font-size': '14px', color: '#A39B90' }}>
            {info()?.churchCodeSet
              ? 'Ya hay un código configurado. Escribí uno nuevo para reemplazarlo (los dispositivos deberán volver a ingresarlo).'
              : 'Escribí el código de tu iglesia: esta compu comparte canciones, videos e imágenes con las demás que tengan el mismo.'}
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
          </Show>
        </div>

        <div style={{ display: 'flex', 'flex-direction': 'column', gap: '8px', 'border-top': '1px solid #2B2724', 'padding-top': '12px' }}>
          <CollapseTitle id="sync" open={syncOpen()} onToggle={() => setSettingsSyncOpen(syncOpen() ? 0 : 1)}>SINCRONIZACIÓN (SUPABASE)</CollapseTitle>
          <Show when={syncOpen()}>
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
          </Show>
        </div>

        <ObsSection lanUrls={info()?.lanUrls ?? []} hostUrl={info()?.hostUrl} />

        <div style={{ display: 'flex', 'flex-direction': 'column', gap: '8px', 'border-top': '1px solid #2B2724', 'padding-top': '12px' }}>
          <span style={{ 'font-size': '13px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#A39B90' }}>ACCESO DESDE LA RED</span>
          <span style={{ 'font-size': '14px', color: '#A39B90' }}>
            Escaneá el QR con el celular (mismo wifi) — funciona aunque cambie la IP de esta computadora:
          </span>
          <For each={info()?.lanUrls ?? []}>
            {(url) => {
              const [qr] = createResource(() =>
                toDataURL(`${url}/remote`, { width: 360, margin: 1, color: { dark: '#131110', light: '#F4F1EC' } }),
              );
              return (
                <div style={{ display: 'flex', gap: '14px', 'align-items': 'center', padding: '8px 12px', background: '#131110', border: '1px solid #2B2724', 'border-radius': '10px' }}>
                  <Show when={qr()}>
                    <img data-remote-qr src={qr()!} alt="QR del remoto" style={{ width: `${qrSize()}px`, height: `${qrSize()}px`, 'border-radius': '8px', 'flex-shrink': '0' }} />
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
        </div>
        <div style={{ flex: screensOpen() ? '1 1 440px' : '0 0 auto', 'min-width': '0' }}>
          <PantallasSection onNeedsRestart={() => setNeedsRestart(true)} open={screensOpen()} onToggle={() => setSettingsScreensOpen(screensOpen() ? 0 : 1)} />
        </div>
        </div>

        <div style={{ display: 'flex', 'justify-content': 'space-between', 'align-items': 'center', gap: '8px' }}>
          <span style={{ 'font-size': '13px', 'min-width': '0' }}>
            <span data-app-version style={{ 'font-weight': '600', color: versionColor }}>v{info()?.version ?? '…'}</span>
            <MonitorLine />
            <UpdateLine onReady={() => void refetch()} />
          </span>
          <div style={{ display: 'flex', gap: '8px' }}>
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
      <Show when={shortcutsOpen()}>
        <ShortcutsPanel onClose={() => setShortcutsOpen(false)} />
      </Show>
    </div>
  );
}
