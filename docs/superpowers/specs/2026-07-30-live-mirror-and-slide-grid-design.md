# Espejo en vivo renderizado + grilla de diapositivas por sección — diseño

Fecha: 2026-07-30

Estado: aprobado (2026-07-30, por el usuario en conversación)

## 1. Objetivo

Cubrir las dos piezas que la Task 33 (`docs/superpowers/specs/2026-07-29-ui-refresh-design.md`, sección 2) dejó explícitamente fuera de alcance: reemplazar el panel "Actual/Siguiente" de texto plano de `MainWindow` por un espejo en vivo renderizado de lo que realmente muestran las salidas PÚBLICO y ESCENARIO, y agregar una grilla de diapositivas del ítem cargado, agrupada por sección (tabs tipo Verso/Coro/Puente), con resaltado EN VIVO/Siguiente y navegación por click — el lenguaje visual del mockup original que trajo el usuario.

## 2. Decisiones ya tomadas por el usuario (2026-07-30, en conversación)

1. **Espejo de video**: mirror completo, con el fondo en movimiento real (no un placeholder estático), a pesar de correr en la misma máquina N3060 que maneja las dos salidas físicas. Ver sección 3 para cómo se logra sin duplicar el costo de decodificación.
2. **Alcance de la grilla**: sólo el ítem actualmente cargado (igual que el mockup), no toda la lista del servicio. Para ítems sin secciones (versículos bíblicos) se muestra una grilla plana sin tabs.

## 3. Arquitectura: espejo de video sin duplicar decodificación

Este es el punto central del diseño, porque el usuario aceptó el riesgo de una superficie de composición extra en el equipo más débil del proyecto.

`BackgroundSlot` (`Media/BackgroundSlot.cs`) ya envuelve un único `MediaPlayer` dentro de un `VideoDrawing`/`DrawingBrush`. WPF permite que el mismo `MediaPlayer` sea referenciado por varios objetos `VideoDrawing`, en distintos árboles visuales, al mismo tiempo: Media Foundation decodifica el video una sola vez; cada `VideoDrawing` adicional sólo agrega un costo de **composición** (dibujar el mismo frame ya decodificado en una superficie más), no un segundo decodificador. Esto es lo que permite cumplir el pedido del usuario sin el costo que el "Modo Compatible" (un solo decodificador activo) buscaba evitar — vale aclararle esto al usuario: el riesgo real es de composición de UI en una GPU integrada muy débil, no de decodificación duplicada, que es bastante más barato de lo que se planteó al preguntar.

Cambio mínimo en `BackgroundPlayer` (`Media/BackgroundPlayer.cs`): hoy fija `_layerA.Fill`/`_layerB.Fill` a un único par de `Rectangle` recibido por constructor y sólo él controla su opacidad (transiciones Compatible/Suave). Para que `MainWindow` pueda mostrar un segundo par de `Rectangle` en miniatura con el mismo contenido:

- Exponer `_slotA.Brush`/`_slotB.Brush` (ya existen, sólo no son accesibles fuera de `BackgroundPlayer`) como propiedades públicas de sólo lectura.
- Agregar un evento `LayerOpacityChanged` (o dos propiedades observables `ActiveLayerBrush`/`ActiveOpacity`) que se dispare en cada punto donde hoy se llama `SetOpacity` internamente, para que `MainWindow` pueda replicar la misma opacidad en sus propios `Rectangle` sin que `BackgroundPlayer` necesite conocer al mirror directamente (mantiene su responsabilidad actual intacta).

Alternativa descartada: crear un segundo `BackgroundPlayer`/`MediaPlayer` apuntando al mismo archivo sólo para el mirror — esa sí duplicaría el decode real. No es necesaria dado el comportamiento de `VideoDrawing` descripto arriba.

## 4. Arquitectura: grilla de diapositivas por sección

`PresentationSession`/`PresentationItemSnapshot` (`Presentation/*.cs`) siguen siendo una lista plana de `SlideSnapshot`, sin tocar — es el contrato ya probado que consumen `PublicOutputWindow`/`StageOutputWindow`. La agrupación por sección ya existe en `SongRecord.Sections`/`Sequence` (`Library/SongSection.cs`) pero se pierde al aplanar en `PresentationSnapshotBuilder.FromSong`.

- `MainWindow` retiene, aparte de lo que ya carga en `_session`, la estructura agrupada del ítem recién cargado (campo nuevo, ej. `_loadedSections`), construida en el mismo momento en que hoy se llama `PresentationSnapshotBuilder.FromSong`/`FromVerse`.
- Tipo nuevo `SlideGridSection` (Key, Label, lista de tarjetas con su índice absoluto dentro del `PresentationItemSnapshot` plano). Para un versículo bíblico (sin secciones) se sintetiza una única sección sin tabs visibles.
- `PresentationSession` gana un método mínimo para saltar a un índice arbitrario (ej. `MoveTo(int index)`, mismo patrón que `MoveNext`/`MovePrevious`), necesario para que un click en una tarjeta de la grilla navegue directamente.
- Resaltado EN VIVO/Siguiente: se compara cada tarjeta contra `_session.CurrentIndex`/`CurrentIndex + 1` por índice absoluto (`card.AbsoluteIndex`), no por identidad del `SlideSnapshot` — la identidad de referencia falla tanto para versículos bíblicos (dos llamadas a `FromVerse` producen instancias distintas) como para secciones de canción repetidas (el mismo objeto `SlideSnapshot` aparece en más de una tarjeta), por lo que `PresentationSession` expone `CurrentIndex` como propiedad de sólo lectura junto a `Current`/`Next`.

## 5. Layout de `MainWindow`

Reemplaza el `ScrollViewer` actual de la columna derecha (Actual/Siguiente en texto plano, Fondo de video, Salidas, métricas):

1. Fila superior: los dos espejos lado a lado (PÚBLICO EN VIVO / ESCENARIO), miniatura 16:9 de tamaño fijo.
2. Debajo: grilla de diapositivas del ítem cargado, con tabs de sección cuando aplica.
3. Debajo: el contenido que ya existía (Fondo de video, Salidas, métricas) — se conserva sin cambios de comportamiento, sólo se reordena para convivir con lo nuevo.

## 6. Alcance

### Incluido
- Espejo PÚBLICO EN VIVO y espejo ESCENARIO, con video en movimiento real (sección 3), reflejando también Blackout/Limpiar texto/Limpiar fondo (ya son parte de `PresentationSession`, el mirror los observa igual que las ventanas de salida reales).
- Grilla de diapositivas del ítem cargado, agrupada por sección, con resaltado EN VIVO/Siguiente y navegación por click.
- Reordenamiento de la columna derecha de `MainWindow` para dar lugar a lo anterior.

### Explícitamente fuera de esta etapa
- Edición de diapositivas desde la grilla (sólo selección/salto, no edición inline).
- Reordenar diapositivas arrastrando tarjetas.
- Cambios al comportamiento de transición pública existente (Compatible/Suave) — el mirror sólo observa el estado, no lo modifica.
- Miniaturas de imagen por tarjeta de diapositiva (siguen siendo texto, igual que hoy).
- Mostrar en la grilla ítems de la lista del servicio distintos al cargado actualmente (decisión de la sección 2).

## 7. Archivos nuevos/modificados

```text
src/Renuevo.Presenter/
├── Media/BackgroundPlayer.cs (modificar: exponer brushes + evento de opacidad para el mirror)
├── Presentation/PresentationSession.cs (modificar: agregar MoveTo(index) o equivalente)
├── Library/PresentationSnapshotBuilder.cs (modificar: además de aplanar, devolver también la agrupación por sección)
├── SlideGridSection.cs (nuevo: Key/Label/tarjetas con índice absoluto)
└── MainWindow.xaml/.xaml.cs (modificar: reemplazar la columna derecha por los dos espejos + la grilla)
```

Sin dependencias NuGet nuevas. No se toca `PublicOutputWindow`/`StageOutputWindow` como ventanas (los espejos son controles nuevos dentro de `MainWindow`, no ventanas nuevas); a definir en el plan si conviene extraer un `UserControl` compartido para el layout de texto (safe area, fuente 80px, los mismos números mágicos de `PublicOutputWindow.xaml`) para que el mirror no duplique esos valores a mano, o si alcanza con duplicar unas pocas líneas de XAML — decisión de implementación, no de diseño.

## 8. Riesgo de rendimiento N3060 (pendiente de medir)

La superficie de composición extra en la máquina N3060 **no debería duplicar el costo de decodificación** (un solo `MediaPlayer` por fondo, se dibuje en 1 o en 3 superficies a la vez — ver sección 3), pero sí agrega trabajo de composición de UI en una GPU integrada de gama muy baja, que no estaba cubierto por el protocolo de aceptación física N3060 existente (`docs/testing/n3060-prototype-acceptance.md`, escrito antes de este diseño).

- Debe agregarse un paso explícito a ese protocolo cuando se ejecute la prueba física, específicamente para medir el impacto de los espejos en FPS/pausa máxima con las tres superficies activas a la vez.
- Si el impacto medido resulta alto, queda documentado acá un plan B sin necesidad de rediseñar de cero: los espejos pueden degradarse a un frame estático/color de fondo (sin `VideoDrawing` en la miniatura) manteniendo el resto del diseño (grilla, resaltado, texto) intacto.

## 9. Preguntas abiertas para el plan

- Tamaño exacto de las miniaturas de los espejos (píxeles fijos vs. proporción del ancho de columna disponible) — se resuelve al escribir el plan con capturas de referencia del mockup.
- Si el `UserControl` compartido de la sección 7 vale la pena o es sobre-ingeniería para esta etapa — a decidir en el plan revisando cuánto XAML se duplicaría realmente.

## 10. Corrección post-implementación (2026-07-30): columnas desproporcionadas, no 3 columnas como el mockup

Reportado por el usuario a partir de capturas reales de su propia sesión (`MainWindow` maximizada, 1920×1055, con "CAMINANDO YO VOY" cargada — grilla ya poblada, 7 tarjetas, resaltado correcto). El problema no es el tamaño fijo de los espejos (sección 9 ya lo tenía anotado como pregunta abierta) sino algo más grave: **la ventana entera está partida en sólo 2 columnas de 50/50** (`MainWindow.xaml`, fila 1: `<ColumnDefinition Width="*" />` × 2), mientras que el mockup original tiene **3 columnas** con proporciones muy distintas — sidebar angosto (~20% del ancho: Lista del servicio + Biblioteca/Biblia), columna central dominante (~45%: la grilla de diapositivas, con las tabs de sección arriba), columna derecha (~30%: los dos espejos + métricas).

La Task 37 metió los espejos y la grilla nueva dentro de la columna derecha existente (compartiendo espacio con "Fondo de video"/"Salidas"/métricas), en vez de darle a la grilla su propia columna como en el mockup. Consecuencia visible en las capturas del usuario: el sidebar izquierdo (Lista del servicio + Biblioteca/Biblia apiladas) ocupa la mitad del ancho de la ventana pese a no necesitar tanto — la lista de canciones de la Biblioteca queda en una caja angosta y baja (el `Expander` "Sin categoría" se ve con apenas 2 líneas visibles y flechitas de scroll diminutas) dentro de una columna que le sobra ancho pero le falta que se aproveche bien; mientras tanto la grilla de diapositivas (lo más importante para operar en vivo) queda apretada al lado de los espejos en la mitad derecha, sin el protagonismo que tiene en el mockup.

Cita textual del usuario: "No se trata de agrandar los tamaños de los espejos, se trata de darle espacio a las secciones que son importantes [...] Hay un problema grave de diseño."

**Corrección aprobada:**

1. La fila 1 de `OperatorSurface` pasa de 2 a 3 columnas: sidebar (Lista del servicio + Biblioteca/Biblia) angosto, columna central para la grilla de diapositivas, columna derecha para los espejos + Fondo de video/Salidas/métricas. Proporciones de referencia (medidas sobre el mockup, ajustables al implementar contra capturas reales): sidebar `Width="5*"`, grilla `Width="9*"`, espejos `Width="7*"` aproximadamente (≈24%/43%/33%) — no son valores sagrados, el criterio de aceptación es visual contra el mockup, no un número exacto.
2. La grilla de diapositivas (`SlideGridHost`, Task 5) se saca de la columna derecha (donde hoy convive con los espejos) y pasa a su propia columna central, con más ancho disponible para que las tarjetas se vean grandes y legibles, como en el mockup.
3. El sidebar izquierdo (Lista del servicio + `TabControl` Biblioteca/Biblia) se angosta; hay que revisar que el `Expander`/`ListBox` de resultados de canciones deje de verse cramped (2 líneas con flechitas) — puede ser un problema aparte de altura no propagada correctamente dentro del `ScrollViewer`/`ItemsControl`/`Expander` anidados, a diagnosticar al implementar (confirmar con capturas si angostar la columna alcanza o si además hace falta ajustar la altura interna).
4. Los espejos pueden quedar con su tamaño fijo actual (224×126) o crecer proporcionalmente dentro de la columna derecha angostada — no es el foco de esta corrección (el usuario aclaró explícitamente que no se trata de agrandar los espejos), pero no deben quedar más anchos que su columna nueva.

Mismo criterio de prueba que la Task 34: **capturas reales en los dos tamaños** (900×820 y maximizada), esta vez comparadas visualmente contra el mockup original, no sólo confirmando que nada se corta.
