# Decisiones de diseño — Renuevo Presenter v2

Registro de decisiones cerradas durante la fase de diseño conversacional.
Cada tópico se cierra explícitamente; las decisiones listadas no se reabren
salvo pedido expreso del dueño del producto.

## Contexto

- Reinicio desde cero. El repositorio anterior (`renuevo-presenter`, WPF/.NET 10)
  es solo referencia de decisiones previas; no se continúa ni se modifica.
- Uso interno exclusivo. Las licencias no condicionan ninguna elección; el
  criterio es rendimiento y calidad del resultado.
- El código lo escribe y mantiene Claude Code CLI (Fable 5). El dueño del
  producto aporta criterio de producto y de desarrollador, no revisa código.
- Equipo de referencia (donde corre Claude Code y donde se valida todo):
  Intel Core i5-8350U, Intel UHD Graphics 620, 16 GB RAM, Windows 11,
  segundo monitor conectado. Si funciona bien ahí, se considera aprobado.
- Restricciones que se mantienen: la proyección nunca depende de internet;
  no se incluyen biblias protegidas ni medios del usuario en el repositorio;
  ninguna edición muta silenciosamente contenido ya proyectado; ningún
  conflicto de sincronización se resuelve sobrescribiendo sin confirmación.

## 1. Stack — CERRADO (2026-08-22)

1. **UI**: SolidJS + TypeScript + Vite. Una sola base de UI para operador,
   salida pública, salida de escenario y editor LAN. Elegido por rendimiento
   (reactividad fina, sin virtual DOM, runtime mínimo).
2. **Host de escritorio**: .NET 10 (C#) con WebView2 usando el runtime del
   sistema. .NET gestiona ventanas, monitores, procesos y acceso a disco;
   toda la interfaz es web. Sin WPF/XAML para UI.
3. **Reproducción**: `<video>` e `<img>` nativos de Chromium con
   decodificación por hardware; transiciones con CSS/Web Animations.
   Contrato único host → ventana de salida (estado de proyección) para
   mantener las salidas reemplazables.
4. **Códec de video**: HEVC (x265) por defecto por menor peso. Requiere la
   extensión "HEVC Video Extensions" de Microsoft; el instalador la instala
   y la app verifica soporte al arrancar. Si no hay soporte, la ingesta cae
   a H.264 y lo informa. AV1 descartado (sin decodificación por hardware en
   UHD 620).
5. **Ingesta de medios**: FFmpeg externo en cola de segundo plano, nunca
   durante una proyección activa. Video: x265 CRF ~22, máximo 1080p30, AAC
   128 kbps. Imágenes: WebP calidad ~82, lado mayor 1920 px. Hash del
   original para evitar reprocesar duplicados.
6. **Datos**: Supabase (Postgres + Storage + Realtime) como fuente de verdad
   compartida. SQLite local como réplica completa del catálogo; la
   proyección solo lee datos y archivos locales. Sincronización incremental
   (pull al inicio y por Realtime, push en cola), borrado lógico,
   conflictos resueltos por el operador. Medios descargados a caché local
   por hash; un medio no descargado no puede ponerse en vivo.
7. **Acceso**: sin login por usuario. Un código de acceso único por iglesia,
   escrito una vez en el primer arranque y validado en las políticas de
   Supabase; sin él, la clave anónima no permite leer ni escribir.
   Cambiarlo en Supabase invalida todas las instalaciones.
8. **Secretos**: URL y clave anónima de Supabase inyectadas al compilar
   desde variables de entorno / secrets de CI; nunca en el repositorio.
   `.env.example` sin valores y chequeo en CI que falla si aparece una
   clave en el código.
9. **Biblias**: importador del formato Beblia XML
   (`<bible><testament><book number><chapter number><verse number>`),
   con tabla propia de nombres y abreviaturas en español (los libros van
   solo por número). Se importan una vez y se suben convertidas al Storage;
   el repositorio no contiene biblias.
10. **Editor LAN**: ASP.NET Minimal API en el mismo proceso de la app,
    sirviendo la misma UI web.
11. **Distribución**: repositorio público en GitHub. Velopack genera un
    instalador único self-contained ("siguiente, siguiente, listo") que
    incluye FFmpeg y el bootstrapper de WebView2. Auto-update desde GitHub
    Releases con paquetes delta, descargado en segundo plano y aplicado
    solo al reiniciar la app, nunca durante una sesión abierta.
12. **Verificación**: `dotnet build` / `dotnet test`, `vitest`, Playwright
    con screenshots sobre las páginas web, y un script de métricas sobre la
    app real (arranque < 3 s, 60 FPS estables en proyección con cruce de
    video, latencia operador → salida < 1 frame). Se ejecuta en cada etapa
    y queda registrado en `progress.md`.

## 2. Arquitectura — pendiente

## 3. Funcionamiento — pendiente

## 4. Interfaz — pendiente
