import { Show, createSignal } from 'solid-js';
import { post } from './lib/api';
import { useEscape } from './lib/escape';

const field = {
  height: '42px',
  background: '#131110',
  border: '1px solid #38332E',
  'border-radius': '10px',
  color: '#F4F1EC',
  'font-size': '14px',
  padding: '0 12px',
  'font-family': 'inherit',
};
const label = { 'font-size': '13px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#A39B90' };

export function ImportPanel(props: { onClose: () => void }) {
  useEscape(() => props.onClose());
  const [showDir, setShowDir] = createSignal('');
  const [showResult, setShowResult] = createSignal('');
  const [biblePath, setBiblePath] = createSignal('');
  const [bibleCode, setBibleCode] = createSignal('');
  const [bibleName, setBibleName] = createSignal('');
  const [bibleResult, setBibleResult] = createSignal('');
  const [busy, setBusy] = createSignal(false);

  const importFreeShow = async () => {
    setBusy(true);
    setShowResult('Importando…');
    const response = await post('import/freeshow', { directory: showDir().trim() });
    if (response.ok) {
      const result = (await response.json()) as { imported: number; skipped: number; errors: string[] };
      setShowResult(`Importadas: ${result.imported} · ya existían: ${result.skipped} · con error: ${result.errors.length}`);
    } else {
      setShowResult('Error: carpeta no encontrada');
    }
    setBusy(false);
  };

  const importBible = async () => {
    setBusy(true);
    setBibleResult('Importando…');
    const response = await post('import/bible', {
      path: biblePath().trim(),
      code: bibleCode().trim().toUpperCase(),
      name: bibleName().trim() || bibleCode().trim().toUpperCase(),
    });
    if (response.ok) {
      const result = (await response.json()) as { verses: number };
      setBibleResult(`Importados ${result.verses} versículos como ${bibleCode().trim().toUpperCase()}`);
    } else {
      setBibleResult('Error: archivo no encontrado o inválido');
    }
    setBusy(false);
  };

  return (
    <div style={{ position: 'fixed', inset: '0', background: 'rgba(0,0,0,0.6)', 'z-index': '50', display: 'grid', 'place-items': 'center' }}>
      <div style={{ width: 'min(640px, 94%)', background: '#1B1917', border: '1px solid #38332E', 'border-radius': '14px', padding: '22px', display: 'flex', 'flex-direction': 'column', gap: '18px', color: '#F4F1EC' }}>
        <span style={{ 'font-size': '18px', 'font-weight': '700' }}>Importar</span>

        <div style={{ display: 'flex', 'flex-direction': 'column', gap: '8px' }}>
          <span style={label}>CANCIONES DE FREESHOW</span>
          <div style={{ display: 'flex', gap: '8px' }}>
            <input data-freeshow-dir placeholder="Carpeta con archivos .show" value={showDir()} onInput={(e) => setShowDir(e.currentTarget.value)} style={{ ...field, flex: '1' }} />
            <button data-freeshow-import disabled={busy() || !showDir().trim()} onClick={() => void importFreeShow()} style={{ height: '42px', padding: '0 18px', background: '#FF6A1A', border: 'none', 'border-radius': '10px', color: '#131110', 'font-size': '14px', 'font-weight': '700', cursor: 'pointer', 'font-family': 'inherit' }}>
              Importar
            </button>
          </div>
          <Show when={showResult()}>
            <span data-freeshow-result style={{ 'font-size': '14px', color: '#FFB98C' }}>{showResult()}</span>
          </Show>
        </div>

        <div style={{ display: 'flex', 'flex-direction': 'column', gap: '8px', 'border-top': '1px solid #2B2724', 'padding-top': '16px' }}>
          <span style={label}>BIBLIA (XML BEBLIA)</span>
          <input data-bible-path placeholder="Ruta del archivo XML" value={biblePath()} onInput={(e) => setBiblePath(e.currentTarget.value)} style={field} />
          <div style={{ display: 'flex', gap: '8px' }}>
            <input data-bible-code placeholder="Código (ej: RVR1960)" value={bibleCode()} onInput={(e) => setBibleCode(e.currentTarget.value)} style={{ ...field, width: '180px' }} />
            <input data-bible-name placeholder="Nombre completo (opcional)" value={bibleName()} onInput={(e) => setBibleName(e.currentTarget.value)} style={{ ...field, flex: '1' }} />
            <button data-bible-import disabled={busy() || !biblePath().trim() || !bibleCode().trim()} onClick={() => void importBible()} style={{ height: '42px', padding: '0 18px', background: '#FF6A1A', border: 'none', 'border-radius': '10px', color: '#131110', 'font-size': '14px', 'font-weight': '700', cursor: 'pointer', 'font-family': 'inherit' }}>
              Importar
            </button>
          </div>
          <Show when={bibleResult()}>
            <span data-bible-result style={{ 'font-size': '14px', color: '#FFB98C' }}>{bibleResult()}</span>
          </Show>
        </div>

        <div style={{ display: 'flex', 'justify-content': 'flex-end' }}>
          <button data-import-close onClick={() => props.onClose()} style={{ height: '42px', padding: '0 20px', background: 'transparent', border: '1px solid #38332E', 'border-radius': '10px', color: '#C9C2B8', 'font-size': '14px', 'font-weight': '600', cursor: 'pointer', 'font-family': 'inherit' }}>
            Cerrar
          </button>
        </div>
      </div>
    </div>
  );
}
