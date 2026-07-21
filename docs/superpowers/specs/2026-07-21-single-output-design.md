# Apertura con una sola salida externa

Fecha: 2026-07-21

Estado: aprobado por el usuario

## Objetivo

Permitir proyectar cuando sólo esté conectada o seleccionada la pantalla pública o la pantalla de escenario, sin exigir ambas salidas externas.

## Comportamiento

- `Abrir salidas` se habilita cuando hay al menos una salida seleccionada.
- Si público y escenario están seleccionados, deben ser dispositivos distintos.
- Al pulsar el botón se abre únicamente cada salida seleccionada y disponible.
- Una salida ya abierta no se cierra ni reinicia porque la otra no esté seleccionada o conectada.
- Con ninguna salida seleccionada, o con el mismo dispositivo asignado a ambas, el botón permanece deshabilitado.
- La conexión posterior de la segunda pantalla permite abrirla sin interrumpir la primera.

## Implementación

La regla se centraliza en `DisplaySelection` y se reutiliza para habilitar el botón y validar la apertura. `MainWindow` conserva sus métodos independientes `OpenPublicOutput` y `OpenStageOutput`; no se agregan modos, opciones de configuración ni dependencias.

## Verificación

Un test unitario cubre ninguna salida, sólo público, sólo escenario, dos salidas distintas y el mismo dispositivo en ambas. La suite y la compilación Release deben continuar limpias.
