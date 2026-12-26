import { AccessGate } from './AccessGate';
import { EditorPage } from './EditorPage';
import { Operator } from './Operator';
import { PublicOutput } from './PublicOutput';
import { RemoteView } from './RemoteView';
import { StageOutput } from './StageOutput';
import { connectProjection } from './lib/state';
import { watchStalls } from './lib/telemetry';

// H.264 es el default seguro; solo se ingesta en HEVC cuando esta máquina confirmó decodificarlo.
function reportHevcSupport() {
  const supported = document.createElement('video').canPlayType('video/mp4; codecs="hvc1.1.6.L93.B0"') !== '';
  void fetch('/api/system/hevc', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ supported }),
  });
}

// ponytail: router por pathname; con rutas fijas no hace falta librería.
export function App() {
  connectProjection();
  reportHevcSupport();
  const path = window.location.pathname;
  if (path.startsWith('/output/obs'))
    return (
      <AccessGate code={new URLSearchParams(window.location.search).get('codigo')}>
        <PublicOutput obs withBackground={new URLSearchParams(window.location.search).get('fondo') !== 'no'} />
      </AccessGate>
    );
  if (path.startsWith('/output/public')) {
    watchStalls('salida');
    return <PublicOutput />;
  }
  if (path.startsWith('/output/stage')) return <StageOutput />;
  if (path.startsWith('/remote'))
    return (
      <AccessGate>
        <RemoteView />
      </AccessGate>
    );
  if (path.startsWith('/editor'))
    return (
      <AccessGate>
        <EditorPage />
      </AccessGate>
    );
  watchStalls('operador');
  return <Operator />;
}
