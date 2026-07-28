# Conectar importación de FreeShow y Biblias a la UI — diseño

Fecha: 2026-07-28

Estado: aprobado

## 1. Objetivo

`FreeShowShowParser`, `FreeShowProjectParser`, `FreeShowImportPreview` y `BibleXmlParser`/`BibleLibrary.Import` ya existen y están probados desde la etapa 2, pero `MainWindow` no los usa: no hay ningún botón para importar. Esta mini-etapa sólo conecta esos backends ya construidos a la UI. No se toca ningún parser ni la lógica de `SongLibrary`/`BibleLibrary`.

## 2. Alcance

### Incluido

- Botón "Importar de FreeShow…" en la pestaña Canciones: elige un archivo (`.show`, `.fsproject` o `.zip`), muestra una vista previa con checkboxes (nuevas marcadas, duplicadas por CCLI/título desmarcadas con aviso), el operador confirma qué importar.
- Botón "Importar Biblia…" en la pestaña Biblia: elige un archivo `.xml`, lo importa directo (sin vista previa: una Biblia es un archivo por versión, no una lista de ítems individuales para revisar uno por uno).
- Refrescar la lista de canciones / el combo de versiones bíblicas después de importar.
- Mensajes de error con el mismo patrón que ya usa `OnImportMedia` (MessageBox con el motivo).

### Explícitamente fuera de esta etapa

- Editor de canciones a mano (etapa separada, todavía sin diseñar).
- Mejora general de la UI (etapa separada, todavía sin diseñar).
- Deduplicación de Biblias (si el operador importa el mismo archivo dos veces, quedan dos versiones idénticas en el combo; riesgo bajo, no se agrega detección para esto ahora).
- Editar o fusionar una canción importada con una existente: "importar" siempre crea una fila nueva en `songs`; nunca actualiza una fila existente. Si el operador tilda una que el sistema marcó como duplicada, se crea una canción nueva a propósito (decisión consciente del operador, no un merge automático).

## 3. Flujo FreeShow

1. Operador hace clic en "Importar de FreeShow…" → `OpenFileDialog` filtrado a `Archivos de FreeShow (*.show;*.fsproject;*.zip)|*.show;*.fsproject;*.zip`.
2. Según la extensión: `.show` → `FreeShowShowParser.Parse` (un solo `SongDraft`); `.fsproject`/`.zip` → `FreeShowProjectParser.Parse` (lista de `SongDraft`, ya maneja ZIP con validación de path traversal y tamaño). Si falla el parseo: `MessageBox` con el motivo, no se abre ninguna ventana de vista previa.
3. `FreeShowImportPreview.Evaluate(songLibrary, drafts)` clasifica cada draft. Se abre una ventana de vista previa (`FreeShowImportPreviewWindow`, nueva) con un `ListBox` de checkboxes: título + "Nueva" o "Ya existe: {título de la coincidente}"; las nuevas vienen tildadas, las duplicadas destildadas.
4. Operador tilda/destilda libremente y hace clic en "Importar seleccionadas". Por cada draft tildado: `songLibrary.Create(draft)`. Ninguna fila existente se toca nunca (nunca `Update`).
5. Se cierra la ventana, se refresca la lista de canciones (`SearchSongs()`), sin mensaje de confirmación adicional si todo salió bien (la lista actualizada ya lo confirma visualmente).

## 4. Flujo Biblia

1. Operador hace clic en "Importar Biblia…" → `OpenFileDialog` filtrado a `Archivos XML (*.xml)|*.xml`.
2. `BibleXmlParser.Parse(stream)` → si falla (XML inválido, DTD rechazado, falta el atributo `translation`, etc.): `MessageBox` con el motivo.
3. Si es válido: `bibleLibrary.Import(versionName, versionAbbreviation, verses)`.
4. Se refresca el combo de versiones (`RefreshBibleVersions()`).

## 5. Archivos nuevos/modificados

```text
src/Renuevo.Presenter/
├── Import/FreeShow/
│   └── FreeShowFileImport.cs (nuevo: rutea por extensión, función pura)
├── FreeShowImportPreviewWindow.xaml (nuevo)
├── FreeShowImportPreviewWindow.xaml.cs (nuevo)
├── MainWindow.xaml (modificar: dos botones nuevos)
└── MainWindow.xaml.cs (modificar: dos manejadores nuevos)
```

Sin tablas nuevas, sin cambios de esquema, sin dependencias nuevas.

## 6. Seguridad

Nada nuevo: `FreeShowProjectParser` ya valida path traversal y límites de tamaño (etapa 2); `BibleXmlParser` ya deshabilita DTD/entidades externas (etapa 2). Esta etapa no toca esa lógica, sólo la invoca desde la UI.
