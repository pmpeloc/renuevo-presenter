import { Show, createSignal, onMount, type JSX } from 'solid-js';

// Puerta de acceso LAN: el equipo local pasa siempre; otro dispositivo debe
// escribir el código de iglesia una vez (queda recordado en cookie).
export function AccessGate(props: { children: JSX.Element; code?: string | null }) {
  const [status, setStatus] = createSignal<'checking' | 'ok' | 'denied'>('checking');
  const [code, setCode] = createSignal('');
  const [error, setError] = createSignal(false);

  onMount(async () => {
    const probe = await fetch('/api/system/info');
    if (!probe.ok && props.code) {
      // ?codigo=... en la dirección: se entra sola, como si se hubiera escrito una vez
      const response = await fetch('/api/auth', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ code: props.code.trim() }),
      });
      setStatus(response.ok ? 'ok' : 'denied');
      return;
    }
    setStatus(probe.ok ? 'ok' : 'denied');
  });

  const submit = async (event: Event) => {
    event.preventDefault();
    setError(false);
    const response = await fetch('/api/auth', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ code: code().trim() }),
    });
    if (response.ok) {
      setStatus('ok');
    } else {
      setError(true);
    }
  };

  return (
    <Show
      when={status() === 'ok'}
      fallback={
        <Show when={status() === 'denied'}>
          <form
            data-access-form
            onSubmit={(e) => void submit(e)}
            style={{
              position: 'fixed',
              inset: '0',
              background: '#131110',
              color: '#F4F1EC',
              display: 'grid',
              'place-items': 'center',
              'font-family': "'Outfit', 'Segoe UI', system-ui, sans-serif",
            }}
          >
            <div style={{ display: 'flex', 'flex-direction': 'column', gap: '14px', width: 'min(340px, 86vw)' }}>
              <span style={{ 'font-size': '22px', 'font-weight': '700', 'text-align': 'center' }}>Renuevo Presenter</span>
              <span style={{ 'font-size': '15px', color: '#A39B90', 'text-align': 'center' }}>Escribí el código de iglesia para entrar desde este dispositivo</span>
              <input
                data-access-code
                type="password"
                placeholder="Código"
                value={code()}
                onInput={(e) => setCode(e.currentTarget.value)}
                style={{ height: '52px', background: '#1E1B18', border: error() ? '1px solid #B3261E' : '1px solid #38332E', 'border-radius': '12px', color: '#F4F1EC', 'font-size': '20px', 'text-align': 'center', 'font-family': 'inherit' }}
              />
              <Show when={error()}>
                <span data-access-error style={{ 'font-size': '14px', color: '#E28B86', 'text-align': 'center' }}>Código incorrecto</span>
              </Show>
              <button type="submit" style={{ height: '52px', background: '#FF6A1A', border: 'none', 'border-radius': '12px', color: '#131110', 'font-size': '17px', 'font-weight': '700', cursor: 'pointer', 'font-family': 'inherit' }}>
                Entrar
              </button>
            </div>
          </form>
        </Show>
      }
    >
      {props.children}
    </Show>
  );
}
