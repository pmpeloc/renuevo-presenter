const page = {
  background: '#131110',
  color: '#F4F1EC',
  'min-height': '100vh',
  display: 'grid',
  'place-items': 'center',
  'font-family': "'Segoe UI', system-ui, sans-serif",
};

// ponytail: router por pathname; con 4 rutas fijas no hace falta librería.
export function App() {
  const path = window.location.pathname;
  if (path.startsWith('/output/public')) return <div style={{ ...page, background: '#000' }}>salida pública</div>;
  if (path.startsWith('/output/stage')) return <div style={{ ...page, background: '#000' }}>escenario</div>;
  return (
    <div style={page}>
      <h1>Renuevo Presenter — operador</h1>
    </div>
  );
}
