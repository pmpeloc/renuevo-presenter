# Editor de canciones — diseño

Fecha: 2026-07-28

Estado: aprobado

## 1. Objetivo

Poder crear una canción desde cero y editar una existente (letra/estructura), sin depender de FreeShow. Estilo visual razonable, no persigue el pixel-perfect del mockup del rediseño general (esa es una etapa aparte, todavía sin diseñar). Fondo/tema/transición **no** forman parte de este editor: el fondo es y sigue siendo una acción en vivo, independiente, que se puede cambiar en cualquier momento (ver `docs/superpowers/specs/2026-07-22-media-library-and-ffmpeg-design.md`); editar una canción sólo toca su letra y estructura.

## 2. Alcance

### Incluido

- Ventana nueva `SongEditorWindow`, abierta desde `MainWindow` en modo "Nueva canción" (en blanco) o "Editar" (precargada con una canción existente).
- Campos de metadata que ya existen en `SongDraft`: Título (obligatorio), Autor, Compositor, Editorial, Copyright, CCLI, Año, Tonalidad. Nada de Tempo/Compás/Duración (decisión explícita: no se usan en ningún otro lugar de la app todavía).
- Estructura: lista de secciones (ej. "Verso 1", "Coro"), cada una con su lista ordenada de diapositivas (texto libre). Agregar/quitar/reordenar secciones y diapositivas dentro de una sección (botones Subir/Bajar, mismo patrón que ya usa la lista de presentación — sin drag-and-drop, para no introducir una mecánica nueva en la app).
- Secuencia: lista aparte, ordenada, de qué secciones se reproducen y en qué orden (puede repetir una sección, ej. Verso 1, Coro, Verso 2, Coro). Agregar una sección existente a la secuencia, quitar, reordenar (Subir/Bajar).
- Guardar: valida (título no vacío, al menos una sección con al menos una diapositiva) y llama `SongLibrary.Create` (nueva) o `SongLibrary.Update` (existente, con la revisión ya cargada — reutiliza la concurrencia optimista que ya existe).
- Cancelar: descarta cambios sin tocar la base.
- Eliminar canción (sólo al editar una existente, no al crear una nueva): confirmación, `SongLibrary.Delete`.
- Entradas nuevas en `MainWindow`, pestaña Canciones: botón "Nueva canción…" y botón "Editar" (habilitado cuando hay una canción seleccionada en la lista de resultados).
- Refrescar la lista de canciones (`SearchSongs()`) al volver de guardar o eliminar.

### Explícitamente fuera de esta etapa

- Fondo, tema o transición por canción o por diapositiva — no existen en este editor, punto (ver sección 1).
- El rediseño visual general de toda la app (tema oscuro, biblioteca con categorías, miniaturas de medios, paneles de vista previa del mockup) — etapa separada, todavía sin diseñar.
- Deshacer/rehacer propio del editor: los `TextBox` de WPF ya traen Ctrl+Z/Y nativo por campo; no se construye una pila de deshacer propia.
- Límite de caracteres por diapositiva: no se impone ninguno en esta etapa.
- Categorías/carpetas de canciones (Alabanzas/Lecturas/Anuncios del mockup) — es parte del rediseño de biblioteca, etapa aparte.

## 3. Garantía de no-mutación en vivo

Ya se cumple con el código existente, sin cambios: `PresentationSnapshotBuilder.FromSong` copia el texto de cada diapositiva a un `PresentationItemSnapshot` inmutable en el momento de "Cargar ahora". Ese snapshot no tiene ninguna referencia viva a la fila de `songs`; guardar una edición después no altera lo que ya está cargado en el `PresentationSession`. Esta etapa no necesita hacer nada especial para sostener esa garantía — ya existe.

## 4. Identificadores de sección/diapositiva

Al crear una sección o diapositiva nueva desde el editor, su `Key`/`Id` es un `Guid.NewGuid().ToString()` — simple, sin colisiones, mismo criterio que ya usan los `Id` de diapositiva que vienen de FreeShow (strings arbitrarios, nunca se muestran al operador).

## 5. Archivos nuevos/modificados

```text
src/Renuevo.Presenter/
├── Library/
│   └── SongEditorModel.cs (nuevo: estado editable en memoria + validación + conversión a/desde SongDraft, lógica pura testeable)
├── SongEditorWindow.xaml (nuevo)
├── SongEditorWindow.xaml.cs (nuevo)
├── MainWindow.xaml (modificar: botones "Nueva canción…"/"Editar")
└── MainWindow.xaml.cs (modificar)
```

Sin cambios de esquema (usa las mismas tablas `songs` de siempre), sin dependencias nuevas.
