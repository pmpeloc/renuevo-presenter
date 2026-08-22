import { Operator } from './Operator';
import { PublicOutput } from './PublicOutput';
import { StageOutput } from './StageOutput';
import { connectProjection } from './lib/state';

// ponytail: router por pathname; con rutas fijas no hace falta librería.
export function App() {
  connectProjection();
  const path = window.location.pathname;
  if (path.startsWith('/output/public')) return <PublicOutput />;
  if (path.startsWith('/output/stage')) return <StageOutput />;
  return <Operator />;
}
