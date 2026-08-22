# Progreso — Renuevo Presenter v2

Registro por etapa (ver `docs/plan.md`). Cada cierre incluye la evidencia
de verificación ejecutada en la sesión.

## 2026-08-22 — Arranque de implementación

- Fase de diseño cerrada (`docs/decisions.md`, tópicos 1-4).
- `docs/plan.md` creado con etapas 0-9 y criterios de verificación.

## Etapa 0 — Esqueleto y toolchain — CERRADA (2026-08-22)

- `src/host` (WinForms net10.0-windows), `tests/host` (xUnit,
  net10.0-windows con referencia al host), `RenuevoPresenter.slnx`,
  `global.json` (SDK 10, rollForward latestFeature), `.editorconfig`,
  `.gitignore`.
- `src/ui`: SolidJS + TS + Vite + vitest (entorno node explícito porque
  vite-plugin-solid fuerza jsdom, que no está instalado ni hace falta aún).
- Verificación ejecutada: `dotnet build` 0 errores; `dotnet test` 1/1;
  `npm run build` OK (dist generado); `vitest run` 1/1; `git diff --check`
  limpio.
