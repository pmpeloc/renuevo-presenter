# Single Projection Output Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Permitir abrir la salida pública, la salida de escenario o ambas, sin exigir dos pantallas externas conectadas.

**Architecture:** Centralizar la única regla de validez en `DisplaySelection.CanOpenOutputs`. `MainWindow` reutiliza esa regla tanto para habilitar el botón como para abrir independientemente cada salida seleccionada.

**Tech Stack:** C#, .NET 10, WPF, xUnit existente.

## Global Constraints

- No agregar dependencias, modos de interfaz ni configuración.
- No cerrar ni reiniciar una salida abierta porque la otra no esté disponible.
- Dos salidas seleccionadas deben usar dispositivos distintos.
- No hacer `push`.

---

### Task 1: Permitir aperturas independientes

**Files:**
- Modify: `src/Renuevo.Presenter/Displays/DisplaySelection.cs`
- Modify: `src/Renuevo.Presenter/MainWindow.xaml.cs`
- Test: `tests/Renuevo.Presenter.Tests/Displays/DisplaySelectionTests.cs`

**Interfaces:**
- Consumes: `DisplayDescriptor?` para las selecciones pública y de escenario.
- Produces: `DisplaySelection.CanOpenOutputs(DisplayDescriptor? publicDisplay, DisplayDescriptor? stageDisplay) : bool`.

- [ ] **Step 1: Escribir el test fallido de la regla completa**

Agregar un descriptor de escenario y este test:

```csharp
private static readonly DisplayDescriptor Stage =
    new("DISPLAY3", new Rectangle(3840, 0, 1920, 1080), false);

[Fact]
public void OutputsCanOpenIndependentlyButCannotShareDisplay()
{
    Assert.False(DisplaySelection.CanOpenOutputs(null, null));
    Assert.True(DisplaySelection.CanOpenOutputs(Public, null));
    Assert.True(DisplaySelection.CanOpenOutputs(null, Stage));
    Assert.True(DisplaySelection.CanOpenOutputs(Public, Stage));
    Assert.False(DisplaySelection.CanOpenOutputs(Public, Public));
}
```

- [ ] **Step 2: Ejecutar el test y verificar RED**

Run:

```powershell
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --filter FullyQualifiedName~OutputsCanOpenIndependentlyButCannotShareDisplay
```

Expected: error de compilación `CS0117` porque `CanOpenOutputs` todavía no existe.

- [ ] **Step 3: Implementar la regla mínima**

Agregar a `DisplaySelection`:

```csharp
public static bool CanOpenOutputs(
    DisplayDescriptor? publicDisplay,
    DisplayDescriptor? stageDisplay) =>
    (publicDisplay is not null || stageDisplay is not null) &&
    (publicDisplay is null ||
     stageDisplay is null ||
     !string.Equals(
         publicDisplay.DeviceName,
         stageDisplay.DeviceName,
         StringComparison.OrdinalIgnoreCase));
```

- [ ] **Step 4: Usar la regla en la interfaz y abrir sólo lo seleccionado**

Reemplazar la condición de `UpdateOpenOutputsButton` por:

```csharp
OpenOutputsButton.IsEnabled = DisplaySelection.CanOpenOutputs(
    PublicDisplayCombo.SelectedItem as DisplayDescriptor,
    StageDisplayCombo.SelectedItem as DisplayDescriptor);
```

En `OnOpenOutputs`, validar con `CanOpenOutputs` y abrir cada salida de manera condicional:

```csharp
if (!DisplaySelection.CanOpenOutputs(publicDisplay, stageDisplay))
{
    RefreshDisplays();
    FocusOperatorSurface();
    return;
}

if (publicDisplay is not null)
{
    OpenPublicOutput(publicDisplay);
}

if (stageDisplay is not null)
{
    OpenStageOutput(stageDisplay);
}
```

- [ ] **Step 5: Verificar GREEN y la suite Release**

Run:

```powershell
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --filter FullyQualifiedName~OutputsCanOpenIndependentlyButCannotShareDisplay
dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
git diff --check
```

Expected: test focal aprobado, build sin errores ni advertencias, suite `23/23` y diff limpio.

- [ ] **Step 6: Commit local**

```powershell
git add src/Renuevo.Presenter/Displays/DisplaySelection.cs src/Renuevo.Presenter/MainWindow.xaml.cs tests/Renuevo.Presenter.Tests/Displays/DisplaySelectionTests.cs docs/superpowers/plans/2026-07-21-single-output.md
git commit -m "fix: allow a single projection output"
```
