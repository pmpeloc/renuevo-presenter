# Rediseño visual (tema + biblioteca con categorías + acciones chicas) — diseño

Fecha: 2026-07-29

Estado: aprobado

## 1. Objetivo

Llevar `MainWindow` al lenguaje visual de las capturas que trajo el usuario (tema oscuro, panel izquierdo unificado, biblioteca con categorías, tira de medios con miniaturas reales, acciones de limpiar independientes del blackout), sin tocar todavía las dos piezas grandes que quedan para una etapa aparte con su propio diseño: el espejo en vivo de "PÚBLICO EN VIVO" (previsualización ya renderizada, no texto plano) y la grilla de diapositivas agrupada por sección.

## 2. Alcance

### Incluido

1. **Infraestructura de tema oscuro**: `ResourceDictionary` con colores/pinceles y estilos base (`Button`, `TextBox`, `ListBox`, `ComboBox`, `TabControl`) en `App.xaml`. Sin ningún paquete NuGet nuevo — `Style`/`ControlTemplate` nativos de WPF, mismo criterio que el resto del repo (BCL/WPF, sin dependencias).
2. **Categorías de canciones**: campo `Category` libre (texto, no una tabla de categorías separada — el operador escribe "Alabanzas", "Lecturas", etc. tal cual, sin catálogo cerrado). Se edita desde `SongEditorWindow`. La biblioteca de canciones en `MainWindow` agrupa por categoría (colapsable), con "Sin categoría" para lo que no tiene ninguna.
3. **Biblioteca de canciones + Biblia por separado**: un panel "Biblioteca" para canciones (buscador + agrupado por categoría, mismo tema visual), y la Biblia mantiene su propio flujo de versión→libro→capítulo debajo o en su propia pestaña — no se fuerza a la Biblia dentro del mismo árbol de categorías (decisión explícita: son flujos de navegación distintos).
4. **Limpiar texto / Limpiar fondo independientes del Blackout**: dos acciones nuevas en `PresentationSession` (`IsPublicTextCleared`, `IsPublicBackgroundCleared`), cada una oculta sólo su capa en `PublicOutputWindow` sin afectar la otra ni el estado de reproducción del fondo (a diferencia de Blackout, que hoy además pausa el video — limpiar fondo NO pausa nada, sólo oculta la capa visual; ver sección 5). Blackout existente sigue siendo la acción "todo oculto" de siempre, sin cambios de comportamiento.
5. **Miniaturas reales en "Cola multimedia"**: para imágenes, una copia redimensionada; para videos, un frame extraído con el FFmpeg ya embebido (misma infraestructura de la etapa 3). Se generan una vez, junto al máster, y se cachean en disco.
6. **Reordenar visualmente el panel izquierdo** de `MainWindow` para que "Lista del servicio" (la actual "Lista de presentación", renombrada) quede arriba y "Biblioteca" (canciones con categorías) debajo, ambos con el tema nuevo.

### Explícitamente fuera de esta etapa

- Espejo en vivo renderizado de "PÚBLICO EN VIVO" (sigue siendo texto plano de Actual/Siguiente por ahora).
- Grilla de diapositivas agrupada por sección con resaltado EN VIVO/Siguiente.
- Cualquier fondo/tema/transición por diapositiva o por canción (sigue sin existir, ver diseño del editor de canciones).
- Rediseño de `SongEditorWindow`, `FreeShowImportPreviewWindow`, o las ventanas de salida (`PublicOutputWindow`/`StageOutputWindow`, que el público nunca ve con este tema de operador de todas formas) — quedan con su estilo actual; se puede reconsiderar en una etapa posterior si hace falta.
- Catálogo cerrado de categorías (con CRUD propio, renombrado global, etc.) — es texto libre por campo, sin tabla nueva.

## 3. Esquema: agregar una columna a una tabla existente

Es la primera vez que este proyecto necesita agregar una columna a una tabla ya existente (hasta ahora sólo se agregaron tablas nuevas con `CREATE TABLE IF NOT EXISTS`, que no sirve para esto). Patrón nuevo, mínimo, sin framework de migraciones:

```csharp
private static void EnsureColumn(SqliteConnection connection, string table, string column, string columnDdl)
{
    using var check = connection.CreateCommand();
    check.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = $column;";
    check.Parameters.AddWithValue("$column", column);
    var exists = (long)check.ExecuteScalar()! > 0;

    if (!exists)
    {
        using var alter = connection.CreateCommand();
        alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {columnDdl};";
        alter.ExecuteNonQuery();
    }
}
```

Se llama desde `LibraryDatabase` justo después de ejecutar el DDL de siempre: `EnsureColumn(Connection, "songs", "category", "category TEXT NULL");`. Idempotente (no rompe una base ya migrada), sin librería nueva, mismo espíritu que `CREATE TABLE IF NOT EXISTS`.

## 4. Categorías: flujo de datos

`SongDraft`/`SongRecord` ganan `string? Category`. `SongLibrary.Create`/`Update`/`Search` lo persisten/leen. `SongEditorModel` gana `Category` (mismo patrón que los otros campos opcionales de metadata). `MainWindow` agrupa `SongLibrary.Search(...)` por `Category` (LINQ `GroupBy`, sin cambiar la consulta SQL — se sigue trayendo la lista completa y se agrupa en memoria, igual de simple que hoy).

## 5. Limpiar texto / Limpiar fondo — diferencia con Blackout

Blackout hoy (`PresentationSession.IsPublicBlackout`) oculta todo Y pausa el video de fondo (silencia audio, restaura posición/volumen al salir — comportamiento ya existente, sin cambios). Las dos acciones nuevas son más quirúrgicas:

- **Limpiar texto**: oculta sólo la capa de texto en `PublicOutputWindow`. El fondo sigue reproduciéndose exactamente igual.
- **Limpiar fondo**: oculta sólo la capa de fondo. El texto sigue mostrándose. El video de fondo **sigue reproduciéndose en memoria** (no se pausa): a diferencia de Blackout, esto es puramente visual — permite volver a mostrar el fondo sin el costo de reabrir el decodificador. Si el operador quiere pausar de verdad el video, ya existe Blackout para eso.

Ninguna de las dos interactúa con `BackgroundPlayer`/`BackgroundSlot` — sólo cambian la visibilidad de una capa XAML en `PublicOutputWindow`, igual de simple que ya hace `BlackoutLayer` hoy.

## 6. Miniaturas de medios

Nueva columna `thumbnail_path TEXT NULL` en `media` (mismo patrón `EnsureColumn` de la sección 3). Se genera junto con el máster, en `MediaNormalizationQueue`, después de `CompleteMasterJob`:
- Imagen: copiar/redimensionar a un ancho fijo (ej. 320px) con `System.Drawing`/`WriteableBitmap` — a definir en el plan cuál usa el repo hoy para imágenes (buscar precedente antes de elegir).
- Video: `ffmpeg -y -i "<master>" -ss 1 -frames:v 1 -vf "scale=320:-1" "<thumbnail>.jpg"` vía `ProcessRunner`, mismo patrón que el resto de comandos FFmpeg de la etapa 3 (`ArgumentList`, nunca shell).

Si falla la generación de la miniatura (video muy corto para el segundo 1, etc.): no bloquea el resto del import — el medio queda `ready` igual, sin miniatura (la UI muestra un ícono genérico en su lugar), se registra el error pero no se reintenta solo.

## 7. Archivos nuevos/modificados

```text
src/Renuevo.Presenter/
├── Themes/ (nuevo: ResourceDictionary del tema oscuro)
├── App.xaml (modificar: fusionar el ResourceDictionary nuevo)
├── Library/
│   ├── LibraryDatabase.cs (modificar: EnsureColumn, dos columnas nuevas)
│   ├── SongDraft.cs, SongRecord.cs (modificar: Category)
│   ├── SongLibrary.cs (modificar: persistir/leer Category)
│   ├── SongEditorModel.cs (modificar: Category)
│   ├── MediaRecord.cs, MediaLibrary.cs (modificar: ThumbnailPath)
├── Ffmpeg/MediaNormalizationQueue.cs (modificar: generar miniatura tras el máster)
├── Presentation/PresentationSession.cs (modificar: IsPublicTextCleared/IsPublicBackgroundCleared)
├── Outputs/PublicOutputWindow.xaml/.xaml.cs (modificar: capas independientes)
├── SongEditorWindow.xaml/.xaml.cs (modificar: campo Categoría)
└── MainWindow.xaml/.xaml.cs (modificar: tema, layout, agrupado, miniaturas, botones nuevos)
```

Sin dependencias nuevas, sin tocar `BackgroundPlayer`/`BackgroundSlot`/`TransitionFrame`/`StageOutputWindow`.

## 8. Corrección post-implementación (2026-07-30): layout no responsivo

La Task 33 se verificó visualmente con capturas reales, pero sólo al tamaño por defecto de la ventana (900×820, el que abre `dotnet run` la primera vez). Al maximizar, el layout no aprovecha el espacio nuevo: varias listas clave usan una altura fija en píxeles en vez de crecer con la ventana (`PlaylistItemsListBox Height="110"`, `MediaListBox MaxHeight="160"`), y "Cola multimedia" quedó embebida en la columna derecha (la mitad del ancho de la ventana, dentro de un `ScrollViewer` vertical) en vez de ser una tira horizontal de ancho completo como mostraba el mockup original — así que ni crece en alto ni usa el ancho completo al maximizar.

**Causa raíz:** ninguna prueba manual de la Task 33 se hizo con la ventana maximizada — sólo al tamaño por defecto. No fue un error de diseño (el diseño de esta sección 8 nunca se escribió antes); fue una omisión de verificación.

**Corrección:**
- Reemplazar las alturas fijas en píxeles de listas clave (`PlaylistItemsListBox`, `MediaListBox`) por filas `Height="*"` dentro de un `Grid` (en vez de `StackPanel`+alto fijo), para que crezcan junto con la ventana.
- Mover "Cola multimedia" de la columna derecha a una franja horizontal de ancho completo, en su propia fila (`Grid.Row`) debajo del contenido de las dos columnas y arriba de la barra de Anterior/Siguiente — más fiel al mockup original, y resuelve el problema de raíz porque una tira horizontal de ancho completo sí tiene sentido que crezca en ancho al maximizar.
- Toda prueba manual de layout de acá en más debe hacerse **en dos tamaños**: el tamaño por defecto y la ventana maximizada — no alcanza con uno solo.
