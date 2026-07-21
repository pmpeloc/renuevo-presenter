# Renuevo Presenter

Prototipo WPF para validar el rendimiento de la proyección de Renuevo Presenter.

Estado: cierre técnico listo; aceptación física N3060 pendiente.

Requisitos: Windows, .NET SDK 10.0.302 y tres pantallas totales: operador más dos salidas externas distintas para público y escenario.

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\verify-env.ps1
dotnet restore RenuevoPresenter.slnx --locked-mode
dotnet build RenuevoPresenter.slnx --configuration Release --no-restore
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore
dotnet run --project src/Renuevo.Presenter --configuration Release --no-restore
```

La aceptación requiere ejecutar el [protocolo físico N3060](docs/testing/n3060-prototype-acceptance.md), incluida la prueba compatible de dos horas; este entorno no la reemplaza.

Ver la [especificación aprobada](docs/superpowers/specs/2026-07-20-renuevo-presenter-design.md), [este plan](docs/superpowers/plans/2026-07-20-foundation-and-projection-prototype.md) y la [guía de entorno](docs/development/setup-windows.md).

Política: el agente no hace push.
