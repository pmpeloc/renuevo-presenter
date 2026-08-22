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

## Etapa 1 — Servidor embebido y ventanas — CERRADA (2026-08-22)

- `AppServer` (ASP.NET Minimal API in-process): estáticos de `src/ui/dist`,
  `/healthz`, fallback SPA a index.html, puerto fijo 7777 (efímero si está
  ocupado) para que la URL LAN sea estable.
- `MonitorAssignment.Plan`: lógica pura testeada — sin config usa los
  monitores no primarios (público primero, escenario segundo); un
  dispositivo configurado ausente se reporta como faltante, nunca se
  reasigna en silencio.
- `WebWindow` (WinForms + WebView2, entorno compartido): operador
  maximizado, salidas sin borde fullscreen en su monitor. `LocalConfig`
  JSON en %APPDATA%. Modo dev vía `RENUEVO_UI_DEV_URL`.
- TDD: RED registrado (CS0246/tipos inexistentes al compilar los tests
  nuevos), GREEN 9/9.
- Humo sobre la app real: exe lanzado, `/healthz` 200 "ok", `/operator`
  200; con el segundo monitor apagado el título mostró "sin monitor para:
  Public" (comportamiento esperado validado en vivo). Prueba con el
  segundo monitor encendido pendiente para cuando esté conectado.
- Suite completa: dotnet 9/9, vitest 1/1, `git diff --check` limpio.
