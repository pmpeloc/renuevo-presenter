# Renuevo Presenter — instrucciones para agentes

Repositorio: aplicación WPF de escritorio (.NET 10 / C# 14) para proyección de iglesia. Ver `README.md` y `docs/superpowers/specs/2026-07-20-renuevo-presenter-design.md` para el diseño aprobado completo.

## Idioma

- Comunicate en español con el usuario.
- Código, nombres de tipos y APIs según las convenciones existentes del repo (namespaces `Renuevo.Presenter.*`, C# idiomático).
- Conservá UTF-8 y los finales de línea de `.editorconfig` (CRLF en `.cs`, LF en json/yml/md).

## Antes de tocar código

1. Leé `git log -8 --oneline --decorate`, `git status --short` y `git branch -vv` para confirmar el estado real.
2. Los checkboxes sin marcar en `docs/superpowers/plans/*.md` NO implican trabajo pendiente por sí solos: esos planes pueden haberse ejecutado sin actualizar las casillas. Verificá código, commits y `.superpowers/sdd/task-*-report.md` antes de asumir qué falta.
3. Para cualquier etapa nueva, el diseño y plan correspondientes deben existir y estar aprobados en `docs/superpowers/specs/` y `docs/superpowers/plans/` antes de escribir código. Si no existen o hay ambigüedad real, parar y preguntar en vez de decidir solo.

## Reglas de desarrollo

- No hacer `git push`. Los commits locales están permitidos cuando la tarea esté verificada con evidencia fresca.
- No reescribir ni revertir cambios del usuario. No usar `reset --hard` ni operaciones destructivas. Inspeccionar `git status` antes y después de cada tarea.
- No agregar dependencias sin necesidad demostrada; preferir BCL/WPF y capacidades nativas. Las versiones de paquetes NuGet se centralizan únicamente en `Directory.Packages.props`.
- Reutilizar patrones y tipos existentes antes de crear otros. Mantener la menor cantidad posible de archivos y código.
- No agregar capas, interfaces, factories, DI, MVVM frameworks, logging frameworks ni configuración "para después". No construir funcionalidad fuera del alcance de la tarea actual.
- Un bug se corrige en la causa raíz y en el punto compartido correcto; revisar todos los callers antes de tocar una función.
- Conservar validación, seguridad, accesibilidad y prevención de pérdida de datos (ver sección 16 de la especificación general: XML sin DTD/entidades externas, ZIP validado contra path traversal, FFmpeg con argumentos separados).
- Para comportamiento nuevo o bugfix, aplicar TDD estricto: (1) test que falle por la razón esperada, con el mensaje de error real registrado; (2) cambio mínimo; (3) test en verde; (4) suite completa. No modificar tests para ocultar una regresión.
- No declarar algo terminado sin verificación fresca (build + test + `git diff --check` ejecutados en esta sesión, con resultado exacto).
- No confundir la métrica "Cambio UI WPF" con latencia física individual de público o escenario (ver `docs/testing/n3060-prototype-acceptance.md`).
- No ejecutar FFmpeg mientras haya proyección activa (cuando ese subsistema exista).
- No incluir biblias protegidas ni medios del usuario en el repositorio.
- Todo conflicto de sincronización futuro requiere decisión explícita del operador; nunca sobrescribir silenciosamente. Una edición futura no debe mutar contenido ya cargado en vivo.

## Comandos de verificación

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\verify-env.ps1
dotnet restore RenuevoPresenter.slnx --locked-mode
dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
git diff --check
git status --short
```

Si `restore` falla, capturar la salida diagnóstica completa antes de cambiar código o lockfiles.

## Forma de trabajo

- Antes de editar, resumir: estado real encontrado, tarea inmediata, archivos que probablemente se van a tocar, riesgos o bloqueos.
- Para trabajo de varias etapas, escribir primero (o confirmar que ya existe) un plan concreto y verificable en `docs/superpowers/plans/`.
- Implementar de manera autónoma hasta el siguiente bloqueo real (ambigüedad de diseño no resuelta, prueba física pendiente, dependencia externa no aprobada).
- Al terminar una tarea o sesión, dejar un reporte en `.superpowers/sdd/task-N-report.md` (mismo formato que los existentes) con: cambios, evidencia TDD (RED/GREEN exactos), verificación de suite completa, concerns/pendientes, y confirmar que el commit es local (sin `push`).
- No hacer reestructuración general ni "limpieza" no solicitada.

## Orden de entrega del producto

1. Prototipo de rendimiento/proyección — implementado técnicamente; **aceptación física N3060 pendiente** (`docs/testing/n3060-prototype-acceptance.md`). No afirmar que está aprobado para uso en vivo sin esa prueba física ejecutada y documentada.
2. SQLite, biblioteca/CRUD de canciones, listas e importadores FreeShow/XML — diseño y plan aprobados en `docs/superpowers/specs/2026-07-21-song-library-design.md` y `docs/superpowers/plans/2026-07-21-song-library-and-import.md`.
3. Cola FFmpeg, biblioteca multimedia y perfiles finales.
4. Editor LAN embebido.
5. Supabase, usuarios, editor remoto y sincronización.
6. Recuperación, empaquetado, instalador y aceptación final.

No arrancar automáticamente una etapa completa sin plan aprobado. Si una tarea puntual del usuario tiene prioridad sobre este orden, esa tarea puntual manda.
