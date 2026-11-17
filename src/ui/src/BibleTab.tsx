import { For, Show, createEffect, createResource, createSignal, untrack } from 'solid-js';
import { SlideView } from './SlideView';
import { post } from './lib/api';
import { preferredVersion } from './lib/bibles';
import { bibleGridColumns, bibleTable, setBibleTable } from './lib/prefs';
import { projectionState } from './lib/state';

interface Version {
  code: string;
  name: string;
}

interface Book {
  number: number;
  name: string;
  chapters: number;
}

interface Verse {
  book: number;
  chapter: number;
  verse: number;
  text: string;
}

interface SearchResult {
  target: { book: number; chapter: number; verse: number | null } | null;
  matches: Verse[];
}

const getJson = async <T,>(url: string): Promise<T> => (await fetch(url)).json() as Promise<T>;

const liveId = (version: string, book: number, chapter: number) => `bible:${version}:${book}:${chapter}`;

// Último pasaje elegido (local a este equipo): sobrevive al cambiar de pestaña y al recargar.
const REF_KEY = 'renuevo-bible-ref';
interface SavedRef {
  version: string | null;
  book: number;
  chapter: number;
  verse: number | null;
}
function loadRef(): SavedRef {
  try {
    const saved = JSON.parse(localStorage.getItem(REF_KEY) ?? 'null') as SavedRef | null;
    if (saved && Number.isInteger(saved.book) && Number.isInteger(saved.chapter)) return saved;
  } catch {
    // sin almacenamiento o dato corrupto: se usa el valor por defecto
  }
  return { version: null, book: 43, chapter: 3, verse: null }; // Juan 3
}

export function BibleTab() {
  const state = projectionState;
  const saved = loadRef();
  const [versions] = createResource(() => getJson<Version[]>('/api/bibles'));
  const [version, setVersion] = createSignal<string | null>(saved.version);
  createEffect(() => {
    const list = versions();
    // la versión guardada puede ya no estar instalada
    if (list?.length && !list.some((v) => v.code === version())) setVersion(preferredVersion(list)!.code);
  });

  const [books] = createResource(version, (v) => getJson<Book[]>(`/api/bibles/${v}/books`));
  const [book, setBook] = createSignal(saved.book);
  const [chapter, setChapter] = createSignal(saved.chapter);
  const [highlight, setHighlight] = createSignal<number | null>(saved.verse);
  createEffect(() => {
    const ref: SavedRef = { version: version(), book: book(), chapter: chapter(), verse: highlight() };
    try {
      localStorage.setItem(REF_KEY, JSON.stringify(ref));
    } catch {
      // ignorar
    }
  });

  const [verses] = createResource(
    () => (version() ? { v: version()!, b: book(), c: chapter() } : null),
    ({ v, b, c }) => getJson<Verse[]>(`/api/bibles/${v}/books/${b}/chapters/${c}`),
  );

  const [query, setQuery] = createSignal('');
  const [searchOpen, setSearchOpen] = createSignal(false);
  const [searchResult] = createResource(
    () => (query().trim().length >= 3 && version() ? { v: version()!, q: query().trim() } : null),
    ({ v, q }) => getJson<SearchResult>(`/api/bibles/${v}/search?q=${encodeURIComponent(q)}`),
  );
  createEffect(() => {
    const target = searchResult()?.target;
    if (target) {
      setBook(target.book);
      setChapter(target.chapter);
      setHighlight(target.verse);
    }
  });

  const bookName = (n: number) => books()?.find((b) => b.number === n)?.name ?? `Libro ${n}`;
  const reference = (verse: Verse) => `${bookName(verse.book)} ${verse.chapter}:${verse.verse} · ${version()}`;

  const project = (index: number, list: Verse[]) => {
    setHighlight(list[index]?.verse ?? null); // el último proyectado es el que se recuerda
    void post('projection/live', {
      id: liveId(version()!, book(), chapter()),
      title: `${bookName(book())} ${chapter()}`,
      kind: 'bible',
      slides: list.map((verse) => ({ text: verse.text, reference: reference(verse) })),
      index,
    });
  };

  // Cambiar de versión conserva el pasaje; si el capítulo está en vivo, lo re-proyecta en la versión nueva.
  const switchVersion = async (code: string) => {
    const wasLive = state()?.itemId === liveId(untrack(version)!, untrack(book), untrack(chapter));
    setVersion(code);
    if (wasLive) {
      const list = await getJson<Verse[]>(`/api/bibles/${code}/books/${untrack(book)}/chapters/${untrack(chapter)}`);
      const index = Math.min(state()?.slideIndex ?? 0, list.length - 1);
      void post('projection/live', {
        id: liveId(code, untrack(book), untrack(chapter)),
        title: `${bookName(untrack(book))} ${untrack(chapter)}`,
        kind: 'bible',
        slides: list.map((verse) => ({
          text: verse.text,
          reference: `${bookName(verse.book)} ${verse.chapter}:${verse.verse} · ${code}`,
        })),
        index,
      });
    }
  };

  // Selector en tabla: primero el libro (Antiguo / Nuevo Testamento), después el capítulo.
  const [pickerOpen, setPickerOpen] = createSignal(false);
  const [pickBook, setPickBook] = createSignal<number | null>(null);
  const testaments = () =>
    ([
      ['ot', 'ANTIGUO TESTAMENTO', (books() ?? []).filter((b) => b.number <= 39)],
      ['nt', 'NUEVO TESTAMENTO', (books() ?? []).filter((b) => b.number > 39)],
    ] as const).filter(([, , list]) => list.length > 0);
  const chapterNumbers = (bookNumber: number) =>
    Array.from({ length: books()?.find((b) => b.number === bookNumber)?.chapters ?? 0 }, (_, i) => i + 1);
  const cell = (active: boolean) => ({
    height: '34px',
    padding: '0 8px',
    'border-radius': '8px',
    border: active ? '1px solid #FF6A1A' : '1px solid #2B2724',
    background: active ? 'rgba(255,106,26,0.15)' : '#1E1B18',
    color: active ? '#FFB98C' : '#F4F1EC',
    'font-size': '13px',
    'font-weight': active ? '700' : '500',
    cursor: 'pointer',
    'font-family': 'inherit',
    overflow: 'hidden',
    'text-overflow': 'ellipsis',
    'white-space': 'nowrap',
  });
  const navBook = (active: boolean) => ({
    'min-height': '30px',
    padding: '0 10px',
    'border-radius': '8px',
    border: 'none',
    background: active ? 'rgba(255,106,26,0.15)' : 'transparent',
    color: active ? '#FFB98C' : '#F4F1EC',
    'font-size': '14px',
    'font-weight': active ? '700' : '500',
    'text-align': 'left',
    cursor: 'pointer',
    'font-family': 'inherit',
    'flex-shrink': '0',
  });
  const navChapter = (active: boolean) => ({
    height: '28px',
    padding: '0',
    'border-radius': '6px',
    border: active ? '1px solid #FF6A1A' : '1px solid #2B2724',
    background: active ? '#FF6A1A' : '#1E1B18',
    color: active ? '#131110' : '#C9C2B8',
    'font-size': '12px',
    'font-weight': '700',
    cursor: 'pointer',
    'font-family': 'inherit',
  });
  const layoutButton = (active: boolean) => ({
    height: '38px',
    padding: '0 12px',
    border: 'none',
    background: active ? 'rgba(255,106,26,0.2)' : 'transparent',
    color: active ? '#FF6A1A' : '#A39B90',
    'font-size': '13px',
    'font-weight': '700',
    cursor: 'pointer',
    'font-family': 'inherit',
  });

  const isChapterLive = () => state()?.itemId === liveId(version() ?? '', book(), chapter());
  const select = {
    height: '40px',
    background: '#1E1B18',
    border: '1px solid #38332E',
    'border-radius': '10px',
    color: '#F4F1EC',
    'font-size': '15px',
    'font-weight': '600',
    padding: '0 10px',
    'font-family': 'inherit',
  };
  // armado en una función y no en el JSX: Solid aplica los spread de `style` después de las propiedades fijas
  const pickerButton = () => ({ ...select, cursor: 'pointer', border: pickerOpen() ? '1px solid #FF6A1A' : '1px solid #38332E' });

  return (
    <div style={{ display: 'flex', 'flex-direction': 'column', flex: '1', 'min-height': '0' }}>
      <div style={{ display: 'flex', 'align-items': 'center', gap: '10px', padding: '12px 16px 0 16px', 'flex-wrap': 'wrap' }}>
        <div style={{ display: 'flex', gap: '6px' }}>
          <For each={versions() ?? []}>
            {(v) => (
              <button
                data-version={v.code}
                title={v.name}
                onClick={() => void switchVersion(v.code)}
                style={{
                  height: '38px',
                  padding: '0 14px',
                  'border-radius': '999px',
                  border: version() === v.code ? '1px solid #FF6A1A' : '1px solid #38332E',
                  background: version() === v.code ? '#FF6A1A' : '#1E1B18',
                  color: version() === v.code ? '#131110' : '#C9C2B8',
                  'font-size': '14px',
                  'font-weight': '700',
                  cursor: 'pointer',
                  'font-family': 'inherit',
                }}
              >
                {v.code}
              </button>
            )}
          </For>
        </div>
        <div title="Cómo elegir el libro y el capítulo" style={{ display: 'flex', border: '1px solid #38332E', 'border-radius': '10px', overflow: 'hidden' }}>
          <button data-bible-layout="list" style={layoutButton(bibleTable() === 0)} onClick={() => { setBibleTable(0); setPickerOpen(false); }}>
            Cascada
          </button>
          <button data-bible-layout="table" style={layoutButton(bibleTable() === 1)} onClick={() => setBibleTable(1)}>
            Tabla
          </button>
          <button data-bible-layout="menu" style={layoutButton(bibleTable() === 2)} onClick={() => { setBibleTable(2); setPickerOpen(false); }}>
            Menú
          </button>
        </div>
        <Show when={bibleTable() === 1 && (books()?.length ?? 0) > 0}>
          <button
            data-book-picker
            style={pickerButton()}
            onClick={() => { setPickBook(null); setPickerOpen(!pickerOpen()); }}
          >
            {bookName(book())} {chapter()} ▾
          </button>
        </Show>
        <Show when={bibleTable() === 0 && (books()?.length ?? 0) > 0}>
          <select data-book style={select} value={book()} onChange={(e) => { setBook(Number(e.currentTarget.value)); setChapter(1); setHighlight(null); }}>
            <For each={books()!}>{(b) => <option value={b.number} selected={b.number === book()}>{b.name}</option>}</For>
          </select>
          <select data-chapter style={select} value={chapter()} onChange={(e) => { setChapter(Number(e.currentTarget.value)); setHighlight(null); }}>
            <For each={Array.from({ length: books()!.find((b) => b.number === book())?.chapters ?? 0 }, (_, i) => i + 1)}>
              {(c) => <option value={c} selected={c === chapter()}>{c}</option>}
            </For>
          </select>
        </Show>
        <input
          data-bible-search
          placeholder='Buscar referencia o texto… (ej: "Juan 3:16" o "de tal manera amó")'
          value={query()}
          onInput={(e) => { setQuery(e.currentTarget.value); setSearchOpen(true); }}
          onFocus={() => setSearchOpen(true)}
          onBlur={() => setSearchOpen(false)}
          onKeyDown={(e) => { if (e.key === 'Escape') { setQuery(''); setSearchOpen(false); } }}
          style={{ flex: '1', 'min-width': '220px', height: '40px', background: '#1E1B18', border: '1px solid #38332E', 'border-radius': '10px', color: '#F4F1EC', 'font-size': '14px', padding: '0 12px', 'font-family': 'inherit' }}
        />
      </div>

      {/* Tabla de libros (de izquierda a derecha, de arriba hacia abajo) y, elegido el libro, sus
          capítulos. Es una ventana encima de todo: no empuja ni tapa a medias los versículos. */}
      <Show when={bibleTable() === 1 && pickerOpen()}>
        <div
          data-book-overlay
          onClick={() => setPickerOpen(false)}
          style={{ position: 'fixed', inset: '0', background: 'rgba(0,0,0,0.6)', 'z-index': '40', display: 'flex', 'align-items': 'center', 'justify-content': 'center' }}
        >
        <div
          data-book-table
          onClick={(e) => e.stopPropagation()}
          style={{ display: 'flex', 'flex-direction': 'column', gap: '8px', 'box-sizing': 'border-box', width: 'min(1040px, 94%)', 'max-height': '90%', 'overflow-y': 'auto', background: '#1B1917', border: '1px solid #38332E', 'border-radius': '14px', padding: '16px 18px', 'box-shadow': '0 20px 60px rgba(0,0,0,0.6)' }}
        >
          <div style={{ display: 'flex', 'align-items': 'center', 'justify-content': 'space-between' }}>
            <span style={{ 'font-size': '16px', 'font-weight': '700' }}>Elegir libro y capítulo</span>
            <button data-book-close title="Cerrar" style={cell(false)} onClick={() => setPickerOpen(false)}>
              ✕
            </button>
          </div>
          <Show
            when={pickBook() !== null}
            fallback={
              <For each={testaments()}>
                {([key, label, list]) => (
                  <>
                    <span data-testament={key} style={{ 'font-size': '11px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#A39B90' }}>{label}</span>
                    <div style={{ display: 'grid', 'grid-template-columns': 'repeat(auto-fill, minmax(116px, 1fr))', gap: '6px' }}>
                      <For each={list}>
                        {(b) => (
                          <button data-book-cell={b.number} title={b.name} style={cell(b.number === book())} onClick={() => setPickBook(b.number)}>
                            {b.name}
                          </button>
                        )}
                      </For>
                    </div>
                  </>
                )}
              </For>
            }
          >
            <div style={{ display: 'flex', 'align-items': 'center', gap: '10px' }}>
              <button data-book-back style={cell(false)} onClick={() => setPickBook(null)}>
                ‹ Libros
              </button>
              <span style={{ 'font-size': '14px', 'font-weight': '700' }}>{bookName(pickBook()!)}</span>
              <span style={{ 'font-size': '11px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#A39B90' }}>CAPÍTULO</span>
            </div>
            <div style={{ display: 'grid', 'grid-template-columns': 'repeat(auto-fill, minmax(46px, 1fr))', gap: '6px' }}>
              <For each={chapterNumbers(pickBook()!)}>
                {(c) => (
                  <button
                    data-chapter-cell={c}
                    style={cell(pickBook() === book() && c === chapter())}
                    onClick={() => {
                      setBook(pickBook()!);
                      setChapter(c);
                      setHighlight(null);
                      setPickerOpen(false);
                    }}
                  >
                    {c}
                  </button>
                )}
              </For>
            </div>
          </Show>
        </div>
        </div>
      </Show>

      {/* como un select: se cierra al vaciar la búsqueda, con Escape o al clickear afuera */}
      <Show when={searchOpen() && query().trim().length >= 3 && (searchResult()?.matches?.length ?? 0) > 0}>
        <div style={{ display: 'flex', 'flex-direction': 'column', gap: '2px', margin: '10px 16px 0 16px', 'max-height': '160px', 'overflow-y': 'auto', background: '#1B1917', border: '1px solid #2B2724', 'border-radius': '10px', padding: '6px' }}>
          <For each={searchResult()!.matches}>
            {(match) => (
              /* mousedown: se dispara antes del blur del input, que cierra la lista */
              <div
                data-match
                onMouseDown={() => {
                  setBook(match.book);
                  setChapter(match.chapter);
                  setHighlight(match.verse);
                  setQuery('');
                }}
                style={{ display: 'flex', gap: '10px', padding: '8px 10px', 'border-radius': '8px', cursor: 'pointer', 'align-items': 'baseline' }}
              >
                <span style={{ 'font-size': '13px', 'font-weight': '700', color: '#FF6A1A', 'white-space': 'nowrap' }}>
                  {bookName(match.book)} {match.chapter}:{match.verse}
                </span>
                <span style={{ 'font-size': '13px', color: '#C9C2B8', overflow: 'hidden', 'text-overflow': 'ellipsis', 'white-space': 'nowrap' }}>{match.text}</span>
              </div>
            )}
          </For>
        </div>
      </Show>

      <div style={{ display: 'flex', flex: '1', 'min-height': '0' }}>
      {/* Menú de navegación: libros siempre a la vista a la izquierda; el libro elegido despliega sus capítulos */}
      <Show when={bibleTable() === 2}>
        <div data-bible-nav style={{ width: '230px', 'flex-shrink': '0', display: 'flex', 'flex-direction': 'column', gap: '2px', padding: '12px 8px 12px 16px', 'margin-top': '10px', 'border-right': '1px solid #2B2724', 'overflow-y': 'auto' }}>
          <For each={testaments()}>
            {([key, label, list]) => (
              <>
                <span data-testament={key} style={{ 'font-size': '11px', 'font-weight': '700', 'letter-spacing': '1.5px', color: '#A39B90', padding: '6px 4px 2px 4px' }}>{label}</span>
                <For each={list}>
                  {(b) => (
                    <>
                      <button
                        data-nav-book={b.number}
                        ref={(el) => b.number === book() && queueMicrotask(() => el.scrollIntoView({ block: 'center' }))}
                        style={navBook(b.number === book())}
                        onClick={() => {
                          if (b.number === book()) return;
                          setBook(b.number);
                          setChapter(1);
                          setHighlight(null);
                        }}
                      >
                        {b.name}
                      </button>
                      <Show when={b.number === book()}>
                        <div style={{ display: 'grid', 'grid-template-columns': 'repeat(5, minmax(0, 1fr))', gap: '4px', padding: '4px 0 8px 0' }}>
                          <For each={chapterNumbers(b.number)}>
                            {(c) => (
                              <button data-nav-chapter={c} style={navChapter(c === chapter())} onClick={() => { setChapter(c); setHighlight(null); }}>
                                {c}
                              </button>
                            )}
                          </For>
                        </div>
                      </Show>
                    </>
                  )}
                </For>
              </>
            )}
          </For>
        </div>
      </Show>
      <div style={{ display: 'grid', 'grid-template-columns': `repeat(${bibleGridColumns()}, minmax(0, 1fr))`, 'grid-auto-rows': 'max-content', gap: '12px', padding: '14px 16px', 'overflow-y': 'auto', 'align-content': 'start', flex: '1', 'min-width': '0', 'min-height': '0' }}>
        <For each={verses() ?? []}>
          {(verse, index) => {
            const isLive = () => isChapterLive() && state()?.slideIndex === index();
            return (
              <div
                data-verse-card
                onClick={() => project(index(), verses()!)}
                style={{
                  position: 'relative',
                  'aspect-ratio': '16/9',
                  background: isLive() ? '#26201A' : '#1E1B18',
                  border: isLive() ? '2px solid #FF6A1A' : highlight() === verse.verse ? '2px solid #A39B90' : '1px solid #2B2724',
                  'border-radius': '10px',
                  overflow: 'hidden',
                  cursor: 'pointer',
                }}
              >
                <SlideView text={verse.text} display={{ position: 'middle', blackBox: false, fontFamily: 'Outfit', sizeVh: 11 }} />
                <span style={{ position: 'absolute', top: '6px', left: '10px', 'font-size': '12px', 'font-weight': '700', color: isLive() ? '#FF6A1A' : '#6E675E' }}>
                  {bookName(book())} {chapter()}:{verse.verse}
                </span>
                <Show when={isLive()}>
                  <span data-live-chip style={{ position: 'absolute', top: '6px', right: '8px', padding: '3px 9px', 'border-radius': '999px', background: '#FF6A1A', color: '#131110', 'font-size': '11px', 'font-weight': '800' }}>
                    EN VIVO
                  </span>
                </Show>
              </div>
            );
          }}
        </For>
      </div>
      </div>
    </div>
  );
}
