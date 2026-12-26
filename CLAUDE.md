# Renuevo Presenter v2 — instrucciones para agentes

App de proyección para iglesia. Host .NET 10 (WinForms + ASP.NET Minimal
API in-process + WebView2) con UI SolidJS + TypeScript + Vite. Fuente de
verdad de diseño: `docs/decisions.md` (no reabrir decisiones sin pedido
expreso del dueño). Plan de etapas: `docs/plan.md`. Estado real:
`progress.md`.

## Reglas

- Comunicarse en español; código, tipos y APIs en inglés.
- Nunca `git push`. Commits locales al cerrar tareas verificadas.
- No usar agentes externos pagos; si hace falta uno, solo Codex, nunca
  Qwen. Nada que gaste dinero sin aprobación explícita del dueño.
- No reescribir ni revertir cambios del usuario; nada de `reset --hard`.
- Sin dependencias nuevas salvo necesidad demostrada; preferir BCL/WPF/
  plataforma web nativa. Sin capas, DI, factories ni frameworks MVVM.
- TDD para comportamiento nuevo y bugfixes; nada se declara terminado sin
  build + tests ejecutados en la sesión con resultado exacto.
- Los bugs se corrigen en la causa raíz, revisando todos los callers.
- Seguridad: XML sin DTD/entidades externas, FFmpeg con argumentos
  separados, validación en los bordes de confianza.
- No incluir biblias, canciones ni medios del usuario en el repositorio.
  El catálogo FreeShow real y los XML de biblias se leen de sus rutas
  originales, jamás se modifican.
- Lo proyectado es un snapshot tomado al poner en vivo. Única excepción,
  decidida por el dueño (2026-11-17): al guardar una edición de la canción
  que está en vivo, la proyección toma la letra nueva sola, en la misma
  diapositiva. Ningún conflicto de sync se resuelve sobrescribiendo sin
  confirmación del operador.
- Lo que llega solo (prédicas de elrenuevo.ar, lista de Renuevo Music, videos de
  Renuevo Media) nunca se proyecta solo ni toca lo que está al aire. Las rutas
  que lee son contratos con compus ya instaladas: ver `docs/decisions.md`.
- Al cerrar cada etapa: actualizar `progress.md` y commitear.

## Verificación

```powershell
dotnet build RenuevoPresenter.slnx
dotnet test RenuevoPresenter.slnx
npm --prefix src/ui run build
npm --prefix src/ui run test
git diff --check
```
