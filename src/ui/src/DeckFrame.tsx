// Deck HTML en un iframe aislado (origen opaco: sin acceso a /api ni a la cookie).
// Cambiar `index` solo cambia el hash (#N, desde 1): el deck reacciona a hashchange.
export function DeckFrame(props: { url: string; index: number; lazy?: boolean }) {
  return (
    <iframe
      data-deck-frame
      src={`${props.url}#${props.index + 1}`}
      sandbox="allow-scripts"
      loading={props.lazy ? 'lazy' : 'eager'}
      tabIndex={-1}
      style={{ position: 'absolute', inset: '0', width: '100%', height: '100%', border: '0', 'pointer-events': 'none', background: '#000000' }}
    ></iframe>
  );
}
