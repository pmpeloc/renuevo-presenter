# Renuevo Presenter

Prototipo WPF para validar el rendimiento de la proyección de Renuevo Presenter.

Estado: prototipo de rendimiento.

Requisitos: Windows, .NET SDK 10.0.302 y una pantalla secundaria conectada.

```powershell
dotnet restore --use-lock-file
dotnet build --no-restore
dotnet test --no-build
dotnet run --project src/Renuevo.Presenter
```

Ver la [especificación aprobada](docs/superpowers/specs/2026-07-20-renuevo-presenter-design.md), [este plan](docs/superpowers/plans/2026-07-20-foundation-and-projection-prototype.md) y la [guía de entorno](docs/development/setup-windows.md).

Política: el agente no hace push.
