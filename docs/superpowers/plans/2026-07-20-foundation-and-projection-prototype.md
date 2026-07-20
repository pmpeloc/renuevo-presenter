# Renuevo Presenter: base y prototipo de proyección — plan de implementación

> **Para trabajadores agénticos:** SUB-SKILL OBLIGATORIA: usar `superpowers:executing-plans` para ejecutar este plan tarea por tarea. Aplicar `superpowers:test-driven-development` en cada cambio de comportamiento y `superpowers:verification-before-completion` antes de declarar terminada la etapa.

**Goal:** Dejar un repositorio reproducible y un prototipo WPF medible que controle operador, público y escenario, reproduzca un video H.264 720p continuo y permita validar blackout y ambos fundidos en el equipo mínimo.

**Architecture:** Un único ejecutable WPF comparte una `PresentationSession` inmutable entre tres ventanas. El dominio y la selección de pantallas permanecen como clases C# simples y testeables; la integración WPF y multimedia queda en adaptadores concretos dentro del mismo proyecto. No se crean capas, proyectos o interfaces anticipadas. Esta etapa no incluye SQLite, FFmpeg, editor LAN ni Supabase.

**Tech Stack:** C# 14, .NET 10.0.302 LTS, WPF/XAML, `MediaPlayer` + `VideoDrawing`, xUnit 2.9.3, GitHub Actions sobre Windows.

**Global Constraints:** Windows 11; equipo de aceptación Intel Celeron N3060 con 4 GB; salida pública 1920×1080 por HDMI integrado; escenario por USB-HDMI; perfil compatible con un solo decodificador; ningún `git push`; archivos y comandos en UTF-8; paquetes NuGet centralizados y bloqueados; no agregar MVVM frameworks, DI containers, logging frameworks, bases de datos ni dependencias web en esta etapa.

---

## Límite de esta etapa

Este plan entrega el paso 1 del orden de entrega de la especificación aprobada. Los siguientes subsistemas tendrán planes separados después de aprobar la prueba física del prototipo:

1. Persistencia SQLite, canciones, listas e importadores FreeShow/XML.
2. Conversión FFmpeg, biblioteca multimedia y perfiles finales.
3. Editor LAN embebido.
4. Supabase, editor remoto y sincronización.
5. Recuperación, empaquetado e instalador.

## Mapa de archivos

```text
renuevo-presenter/
├── .editorconfig
├── .github/
│   └── workflows/
│       └── desktop-ci.yml
├── .gitignore
├── .vsconfig
├── Directory.Build.props
├── Directory.Packages.props
├── global.json
├── RenuevoPresenter.slnx
├── README.md
├── docs/
│   ├── development/
│   │   └── setup-windows.md
│   └── testing/
│       └── n3060-prototype-acceptance.md
├── scripts/
│   └── verify-env.ps1
├── src/
│   └── Renuevo.Presenter/
│       ├── App.xaml
│       ├── App.xaml.cs
│       ├── MainWindow.xaml
│       ├── MainWindow.xaml.cs
│       ├── Diagnostics/
│       │   └── ProjectionMetrics.cs
│       ├── Displays/
│       │   ├── DisplayDescriptor.cs
│       │   ├── DisplaySelection.cs
│       │   └── MonitorService.cs
│       ├── Media/
│       │   ├── BackgroundPlayer.cs
│       │   ├── BackgroundSlot.cs
│       │   ├── BackgroundTransitionMode.cs
│       │   └── TransitionFrame.cs
│       ├── Presentation/
│       │   ├── PresentationItemSnapshot.cs
│       │   ├── PresentationSession.cs
│       │   └── SlideSnapshot.cs
│       ├── Outputs/
│       │   ├── PublicOutputWindow.xaml
│       │   ├── PublicOutputWindow.xaml.cs
│       │   ├── StageOutputWindow.xaml
│       │   └── StageOutputWindow.xaml.cs
│       └── Renuevo.Presenter.csproj
└── tests/
    └── Renuevo.Presenter.Tests/
        ├── Displays/
        │   └── DisplaySelectionTests.cs
        ├── Media/
        │   └── TransitionFrameTests.cs
        ├── Presentation/
        │   └── PresentationSessionTests.cs
        └── Renuevo.Presenter.Tests.csproj
```

No se crea `Core`, `Application`, `Infrastructure` ni un proyecto por capa. Si una frontera real aparece en las siguientes etapas, se extrae entonces con evidencia.

## Tarea 1: fijar herramientas y convenciones reproducibles

**Archivos:**

- Crear: `global.json`
- Crear: `.vsconfig`
- Crear: `.editorconfig`
- Crear: `Directory.Build.props`
- Crear: `Directory.Packages.props`
- Modificar: `.gitignore`
- Crear: `scripts/verify-env.ps1`
- Crear: `docs/development/setup-windows.md`

- [ ] **Paso 1: crear `global.json`**

```json
{
  "sdk": {
    "version": "10.0.302",
    "rollForward": "latestPatch",
    "allowPrerelease": false
  }
}
```

Esto es el equivalente de `.nvmrc` para .NET: el CLI y Visual Studio resuelven el SDK desde el directorio del repositorio. Se conserva la banda de características 10.0.3xx y se aceptan sus parches de seguridad posteriores.

- [ ] **Paso 2: declarar la carga mínima de Visual Studio**

`.vsconfig`:

```json
{
  "version": "1.0",
  "components": [
    "Microsoft.VisualStudio.Workload.ManagedDesktop",
    "Microsoft.NetCore.Component.SDK"
  ]
}
```

- [ ] **Paso 3: centralizar reglas de compilación**

`Directory.Build.props`:

```xml
<Project>
  <PropertyGroup>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <LangVersion>14.0</LangVersion>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <Deterministic>true</Deterministic>
    <RestorePackagesWithLockFile>true</RestorePackagesWithLockFile>
    <ContinuousIntegrationBuild Condition="'$(CI)' == 'true'">true</ContinuousIntegrationBuild>
  </PropertyGroup>
</Project>
```

`Directory.Packages.props`:

```xml
<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
  </PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="Microsoft.NET.Test.Sdk" Version="18.8.1" />
    <PackageVersion Include="xunit" Version="2.9.3" />
    <PackageVersion Include="xunit.runner.visualstudio" Version="3.1.5" />
    <PackageVersion Include="coverlet.collector" Version="10.0.1" />
  </ItemGroup>
</Project>
```

- [ ] **Paso 4: crear reglas de edición y exclusiones**

`.editorconfig` debe declarar `root = true`, UTF-8, fin de línea CRLF para `*.cs`, LF para JSON/YAML/Markdown, indentación de cuatro espacios en C#/XML y dos en JSON/YAML. Mantener únicamente reglas de formato; no copiar un catálogo enorme de analizadores.

Agregar a `.gitignore`:

```gitignore
.vs/
bin/
obj/
TestResults/
artifacts/
*.user
*.suo
```

- [ ] **Paso 5: crear el verificador de entorno**

`scripts/verify-env.ps1`:

```powershell
$ErrorActionPreference = 'Stop'

$requiredFeatureBand = '10.0.3'
$actualSdk = (& dotnet --version).Trim()

if (-not $actualSdk.StartsWith($requiredFeatureBand, [StringComparison]::Ordinal)) {
    throw "SDK incorrecto. Esperada banda: ${requiredFeatureBand}xx. Detectado: $actualSdk"
}

$gitVersion = (& git --version).Trim()

Write-Host "OK .NET SDK $actualSdk"
Write-Host "OK $gitVersion"
Write-Host 'Entorno mínimo listo.'
```

- [ ] **Paso 6: documentar instalación local exacta**

`docs/development/setup-windows.md` debe incluir:

1. Windows 11 actualizado y drivers Intel/DisplayLink instalados desde el fabricante del equipo/adaptador.
2. .NET SDK 10.0.302 x64 desde Microsoft.
3. Visual Studio Community 2026 18.8 o superior compatible con .NET 10, abriendo `.vsconfig` para instalar “Desarrollo de escritorio de .NET”.
4. Git; Node no es requisito para esta etapa. Cuando comience el editor web se fijará Node con NVM y `.nvmrc`.
5. Clonar, ejecutar `powershell -ExecutionPolicy Bypass -File .\scripts\verify-env.ps1`, `dotnet restore --locked-mode`, `dotnet build --no-restore` y `dotnet test --no-build`.
6. Explicar que SDKs .NET conviven lado a lado y `global.json` elige el correcto, por lo que no hay que desinstalar .NET 8.
7. Aclarar que FFmpeg se distribuirá con la aplicación en una etapa posterior; no se instala globalmente.

- [ ] **Paso 7: verificar el entorno**

Ejecutar:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\verify-env.ps1
```

Esperado:

```text
OK .NET SDK 10.0.302
OK git version ...
Entorno mínimo listo.
```

Si el SDK todavía no está instalado, este paso debe fallar con un mensaje explícito; instalarlo es una precondición, no se omite `global.json` para usar accidentalmente .NET 8.

- [ ] **Paso 8: commit local**

```powershell
git add global.json .vsconfig .editorconfig Directory.Build.props Directory.Packages.props .gitignore scripts/verify-env.ps1 docs/development/setup-windows.md
git commit -m "build: pin Windows development environment"
```

## Tarea 2: crear la solución WPF mínima y su test de humo

**Archivos:**

- Crear: `RenuevoPresenter.slnx`
- Crear: `src/Renuevo.Presenter/Renuevo.Presenter.csproj`
- Crear: `src/Renuevo.Presenter/App.xaml`
- Crear: `src/Renuevo.Presenter/App.xaml.cs`
- Crear: `src/Renuevo.Presenter/MainWindow.xaml`
- Crear: `src/Renuevo.Presenter/MainWindow.xaml.cs`
- Crear: `tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj`
- Crear: `tests/Renuevo.Presenter.Tests/SmokeTests.cs`
- Eliminar: `tests/Renuevo.Presenter.Tests/UnitTest1.cs`

- [ ] **Paso 1: generar proyectos sin soluciones por capas**

```powershell
dotnet new sln -n RenuevoPresenter --format slnx
dotnet new wpf -n Renuevo.Presenter -o src/Renuevo.Presenter -f net10.0
dotnet new xunit -n Renuevo.Presenter.Tests -o tests/Renuevo.Presenter.Tests -f net10.0
dotnet sln RenuevoPresenter.slnx add src/Renuevo.Presenter/Renuevo.Presenter.csproj tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj
dotnet add tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj reference src/Renuevo.Presenter/Renuevo.Presenter.csproj
```

- [ ] **Paso 2: reemplazar los archivos de proyecto por configuraciones explícitas**

`src/Renuevo.Presenter/Renuevo.Presenter.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net10.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>
    <UseWindowsForms>true</UseWindowsForms>
  </PropertyGroup>
</Project>
```

`tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0-windows</TargetFramework>
    <IsPackable>false</IsPackable>
    <IsTestProject>true</IsTestProject>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="coverlet.collector" PrivateAssets="all" />
    <PackageReference Include="Microsoft.NET.Test.Sdk" />
    <PackageReference Include="xunit" />
    <PackageReference Include="xunit.runner.visualstudio" PrivateAssets="all" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\..\src\Renuevo.Presenter\Renuevo.Presenter.csproj" />
  </ItemGroup>
</Project>
```

- [ ] **Paso 3: escribir primero un test de humo que falle**

`tests/Renuevo.Presenter.Tests/SmokeTests.cs`:

```csharp
namespace Renuevo.Presenter.Tests;

public sealed class SmokeTests
{
    [Fact]
    public void ApplicationAssemblyHasExpectedName()
    {
        Assert.Equal("Renuevo.Presenter", typeof(App).Assembly.GetName().Name);
    }
}
```

Ejecutar antes de agregar el `using` global o namespace correcto:

```powershell
dotnet test tests/Renuevo.Presenter.Tests --no-restore
```

Esperado: fallo de compilación porque `App` todavía no se resuelve desde el test.

- [ ] **Paso 4: dejar explícito el namespace y hacer pasar el test**

Usar `namespace Renuevo.Presenter;` en `App.xaml.cs` y agregar `using Renuevo.Presenter;` al test.

```powershell
dotnet restore --use-lock-file
dotnet build --no-restore
dotnet test --no-build
```

Esperado: compilación sin warnings y `1` test aprobado. Confirmar que se crearon y versionar ambos `packages.lock.json`.

- [ ] **Paso 5: agregar README operativo mínimo**

`README.md` debe contener: objetivo en una frase; estado “prototipo de rendimiento”; requisitos; comandos `restore/build/test/run`; enlace a la especificación aprobada, este plan y la guía de entorno; política “el agente no hace push”.

- [ ] **Paso 6: commit local**

```powershell
git add RenuevoPresenter.slnx README.md src tests
git commit -m "build: create minimal WPF solution"
```

## Tarea 3: implementar la sesión inmutable de presentación

**Archivos:**

- Crear: `src/Renuevo.Presenter/Presentation/SlideSnapshot.cs`
- Crear: `src/Renuevo.Presenter/Presentation/PresentationItemSnapshot.cs`
- Crear: `src/Renuevo.Presenter/Presentation/PresentationSession.cs`
- Crear: `tests/Renuevo.Presenter.Tests/Presentation/PresentationSessionTests.cs`
- Eliminar: `tests/Renuevo.Presenter.Tests/SmokeTests.cs`

- [ ] **Paso 1: escribir pruebas para carga, navegación, final y blackout**

```csharp
using Renuevo.Presenter.Presentation;

namespace Renuevo.Presenter.Tests.Presentation;

public sealed class PresentationSessionTests
{
    private static PresentationItemSnapshot Item(int revision = 1) => new(
        Guid.Parse("b113dd18-0500-4699-b4fd-d0a9c774d45e"),
        revision,
        [new("1", "Actual"), new("2", "Siguiente")]);

    [Fact]
    public void LoadPublishesFirstAndSecondSlides()
    {
        var session = new PresentationSession();

        session.Load(Item());

        Assert.Equal("Actual", session.Current?.Text);
        Assert.Equal("Siguiente", session.Next?.Text);
    }

    [Fact]
    public void LastSlideHasNoNextSlide()
    {
        var session = new PresentationSession();
        session.Load(Item());

        Assert.True(session.MoveNext());

        Assert.Equal("Siguiente", session.Current?.Text);
        Assert.Null(session.Next);
        Assert.False(session.MoveNext());
    }

    [Fact]
    public void BlackoutChangesOnlyPublicVisibilityState()
    {
        var session = new PresentationSession();
        session.Load(Item());

        session.SetPublicBlackout(true);

        Assert.True(session.IsPublicBlackout);
        Assert.Equal("Actual", session.Current?.Text);
    }

    [Fact]
    public void ReloadReplacesSnapshotRevision()
    {
        var session = new PresentationSession();
        session.Load(Item());

        session.Load(Item(revision: 2));

        Assert.Equal(2, session.ActiveItem?.Revision);
    }
}
```

Ejecutar:

```powershell
dotnet test --no-restore --filter FullyQualifiedName~PresentationSessionTests
```

Esperado: fallo porque los tipos aún no existen.

- [ ] **Paso 2: crear records inmutables**

```csharp
namespace Renuevo.Presenter.Presentation;

public sealed record SlideSnapshot(string Id, string Text);
```

```csharp
namespace Renuevo.Presenter.Presentation;

public sealed record PresentationItemSnapshot(
    Guid Id,
    int Revision,
    IReadOnlyList<SlideSnapshot> Slides);
```

- [ ] **Paso 3: implementar una única fuente de verdad observable**

```csharp
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Renuevo.Presenter.Presentation;

public sealed class PresentationSession : INotifyPropertyChanged
{
    private int _slideIndex = -1;

    public PresentationItemSnapshot? ActiveItem { get; private set; }
    public bool IsPublicBlackout { get; private set; }
    public SlideSnapshot? Current => SlideAt(_slideIndex);
    public SlideSnapshot? Next => SlideAt(_slideIndex + 1);

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Load(PresentationItemSnapshot item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ActiveItem = item;
        _slideIndex = item.Slides.Count == 0 ? -1 : 0;
        NotifyAll();
    }

    public bool MoveNext()
    {
        if (ActiveItem is null || _slideIndex + 1 >= ActiveItem.Slides.Count)
        {
            return false;
        }

        _slideIndex++;
        NotifySlides();
        return true;
    }

    public bool MovePrevious()
    {
        if (_slideIndex <= 0)
        {
            return false;
        }

        _slideIndex--;
        NotifySlides();
        return true;
    }

    public void SetPublicBlackout(bool enabled)
    {
        if (IsPublicBlackout == enabled)
        {
            return;
        }

        IsPublicBlackout = enabled;
        OnPropertyChanged(nameof(IsPublicBlackout));
    }

    private SlideSnapshot? SlideAt(int index) =>
        ActiveItem is not null && index >= 0 && index < ActiveItem.Slides.Count
            ? ActiveItem.Slides[index]
            : null;

    private void NotifyAll()
    {
        OnPropertyChanged(nameof(ActiveItem));
        NotifySlides();
    }

    private void NotifySlides()
    {
        OnPropertyChanged(nameof(Current));
        OnPropertyChanged(nameof(Next));
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
```

- [ ] **Paso 4: ejecutar pruebas y commit**

```powershell
dotnet test --no-restore --filter FullyQualifiedName~PresentationSessionTests
git add src/Renuevo.Presenter/Presentation tests/Renuevo.Presenter.Tests/Presentation tests/Renuevo.Presenter.Tests/SmokeTests.cs
git commit -m "feat: add immutable presentation session"
```

Esperado: `4` pruebas aprobadas.

## Tarea 4: enumerar y asignar pantallas sin caer en la pantalla del operador

**Archivos:**

- Crear: `src/Renuevo.Presenter/Displays/DisplayDescriptor.cs`
- Crear: `src/Renuevo.Presenter/Displays/DisplaySelection.cs`
- Crear: `src/Renuevo.Presenter/Displays/MonitorService.cs`
- Crear: `tests/Renuevo.Presenter.Tests/Displays/DisplaySelectionTests.cs`

- [ ] **Paso 1: probar selección explícita y ausencia segura**

```csharp
using System.Drawing;
using Renuevo.Presenter.Displays;

namespace Renuevo.Presenter.Tests.Displays;

public sealed class DisplaySelectionTests
{
    private static readonly DisplayDescriptor Primary =
        new("DISPLAY1", new Rectangle(0, 0, 1920, 1080), true);
    private static readonly DisplayDescriptor Public =
        new("DISPLAY2", new Rectangle(1920, 0, 1920, 1080), false);

    [Fact]
    public void FindsConfiguredExternalDisplay()
    {
        var result = DisplaySelection.Find([Primary, Public], "DISPLAY2");

        Assert.Equal(Public, result);
    }

    [Fact]
    public void MissingDisplayDoesNotFallBackToPrimary()
    {
        var result = DisplaySelection.Find([Primary, Public], "MISSING");

        Assert.Null(result);
    }

    [Fact]
    public void PrimaryDisplayCannotBeUsedAsOutput()
    {
        var result = DisplaySelection.Find([Primary, Public], "DISPLAY1");

        Assert.Null(result);
    }
}
```

Ejecutar y observar fallo por tipos faltantes.

- [ ] **Paso 2: implementar el modelo y la selección pura**

```csharp
using System.Drawing;

namespace Renuevo.Presenter.Displays;

public sealed record DisplayDescriptor(string DeviceName, Rectangle Bounds, bool IsPrimary);
```

```csharp
namespace Renuevo.Presenter.Displays;

public static class DisplaySelection
{
    public static DisplayDescriptor? Find(
        IEnumerable<DisplayDescriptor> displays,
        string? deviceName) =>
        displays.FirstOrDefault(display =>
            !display.IsPrimary &&
            string.Equals(display.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));
}
```

- [ ] **Paso 3: integrar Windows Forms `Screen` únicamente en el borde WPF**

`MonitorService` debe:

1. Convertir `Screen.AllScreens` a `DisplayDescriptor`.
2. Exponer `Place(Window window, DisplayDescriptor display)`.
3. Cambiar primero `WindowState = Normal`.
4. Aplicar `WindowStyle = None`, `ResizeMode = NoResize`, `Left`, `Top`, `Width` y `Height` usando `PresentationSource.FromVisual`/DPI para convertir píxeles a unidades WPF.
5. Nunca seleccionar o mover una salida a un monitor alternativo por cuenta propia.

Mantener esta integración sin interfaz: la selección testeable ya está separada.

- [ ] **Paso 4: verificar y commit**

```powershell
dotnet test --no-restore --filter FullyQualifiedName~DisplaySelectionTests
git add src/Renuevo.Presenter/Displays tests/Renuevo.Presenter.Tests/Displays
git commit -m "feat: add safe external display selection"
```

Esperado: `3` pruebas aprobadas.

## Tarea 5: construir las tres ventanas y el flujo actual/siguiente/blackout

**Archivos:**

- Modificar: `src/Renuevo.Presenter/App.xaml`
- Modificar: `src/Renuevo.Presenter/App.xaml.cs`
- Modificar: `src/Renuevo.Presenter/MainWindow.xaml`
- Modificar: `src/Renuevo.Presenter/MainWindow.xaml.cs`
- Crear: `src/Renuevo.Presenter/Outputs/PublicOutputWindow.xaml`
- Crear: `src/Renuevo.Presenter/Outputs/PublicOutputWindow.xaml.cs`
- Crear: `src/Renuevo.Presenter/Outputs/StageOutputWindow.xaml`
- Crear: `src/Renuevo.Presenter/Outputs/StageOutputWindow.xaml.cs`

- [ ] **Paso 1: crear una sesión de demo una sola vez en `App`**

```csharp
using System.Windows;
using Renuevo.Presenter.Presentation;

namespace Renuevo.Presenter;

public partial class App : Application
{
    public PresentationSession Session { get; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Session.Load(new PresentationItemSnapshot(
            Guid.NewGuid(),
            1,
            [
                new("v1-1", "Santo, santo, santo"),
                new("v1-2", "Dios omnipotente"),
                new("c-1", "Tu gloria llena este lugar")
            ]));
    }
}
```

- [ ] **Paso 2: construir escenario exactamente con el diseño aprobado**

`StageOutputWindow.xaml` debe tener fondo negro, margen seguro, tres filas y alto contraste:

```xml
<Grid Background="Black" Margin="64">
  <Grid.RowDefinitions>
    <RowDefinition Height="5*" />
    <RowDefinition Height="3*" />
    <RowDefinition Height="Auto" />
  </Grid.RowDefinitions>
  <TextBlock Text="{Binding Current.Text}" FontSize="72" FontWeight="SemiBold"
             Foreground="White" TextWrapping="Wrap" VerticalAlignment="Center" />
  <TextBlock Grid.Row="1" Text="{Binding Next.Text}" FontSize="40"
             Foreground="#B3FFFFFF" TextWrapping="Wrap" VerticalAlignment="Center" />
  <TextBlock x:Name="ClockText" Grid.Row="2" FontSize="34" Foreground="White"
             HorizontalAlignment="Center" Margin="0,32,0,0" />
</Grid>
```

El code-behind recibe `PresentationSession`, asigna `DataContext` y usa un único `DispatcherTimer` que actualiza `ClockText` cada segundo con `DateTime.Now.ToString("HH:mm")`. Al cerrar, detener el timer. `Next` ya queda vacío al final porque la sesión devuelve `null`.

- [ ] **Paso 3: construir público por capas**

`PublicOutputWindow.xaml` debe usar resolución lógica escalable y estas capas en orden:

1. Fondo negro.
2. Dos `Rectangle` llamadas `VideoLayerA` y `VideoLayerB`, con `Stretch=UniformToFill` en sus brushes.
3. Capa de texto vinculada a `Current.Text`, área segura de 8 %, centrada, máximo cuatro líneas para el fixture.
4. `Border` negro llamado `BlackoutLayer`, inicialmente colapsado.

El code-behind debe observar `PresentationSession.PropertyChanged`; solamente alternar `BlackoutLayer.Visibility` al cambiar `IsPublicBlackout`. No tocar las capas de video cuando cambia `Current`.

- [ ] **Paso 4: construir consola mínima del operador**

`MainWindow` debe contener, sin estilos finales:

- Combos para elegir pantalla pública y escenario entre monitores externos.
- Botón `Abrir salidas`, deshabilitado hasta seleccionar dos monitores distintos.
- Botones `Anterior`, `Siguiente`, `Blackout`.
- Vista textual actual/siguiente.
- Eventos de teclado `Left`, `Right`, `Space` y `B`.
- Estado visible de cada pantalla; si una desaparece, cerrar solo esa salida y mostrar “Pantalla desconectada”.

No persistir asignaciones todavía. La prueba de prototipo debe permitir elegirlas en cada inicio.

- [ ] **Paso 5: prueba manual funcional**

```powershell
dotnet run --project src/Renuevo.Presenter
```

Comprobar:

1. Operador permanece en pantalla primaria.
2. Público y escenario abren únicamente en los externos elegidos.
3. `Siguiente` actualiza ambas salidas sin recrear ventanas.
4. En la última diapositiva, siguiente está vacío en escenario.
5. `B` oculta solamente público.

- [ ] **Paso 6: commit local**

```powershell
git add src/Renuevo.Presenter
git commit -m "feat: add operator public and stage windows"
```

## Tarea 6: reproducir video continuo y ambos fundidos nativos

**Archivos:**

- Crear: `src/Renuevo.Presenter/Media/BackgroundTransitionMode.cs`
- Crear: `src/Renuevo.Presenter/Media/TransitionFrame.cs`
- Crear: `src/Renuevo.Presenter/Media/BackgroundSlot.cs`
- Crear: `src/Renuevo.Presenter/Media/BackgroundPlayer.cs`
- Crear: `tests/Renuevo.Presenter.Tests/Media/TransitionFrameTests.cs`
- Modificar: `src/Renuevo.Presenter/Outputs/PublicOutputWindow.xaml.cs`
- Modificar: `src/Renuevo.Presenter/MainWindow.xaml`
- Modificar: `src/Renuevo.Presenter/MainWindow.xaml.cs`

- [ ] **Paso 1: probar la matemática de opacidad y volumen**

```csharp
using Renuevo.Presenter.Media;

namespace Renuevo.Presenter.Tests.Media;

public sealed class TransitionFrameTests
{
    [Theory]
    [InlineData(-1, 0, 1, 1, 0)]
    [InlineData(0, 0, 1, 1, 0)]
    [InlineData(0.5, 0.5, 0.5, 0.5, 0.5)]
    [InlineData(1, 1, 0, 0, 1)]
    [InlineData(2, 1, 0, 0, 1)]
    public void SmoothClampsAndCrossfades(
        double progress,
        double nextOpacity,
        double currentOpacity,
        double currentVolumeFactor,
        double nextVolumeFactor)
    {
        var frame = TransitionFrame.Smooth(progress);

        Assert.Equal(nextOpacity, frame.NextOpacity, 3);
        Assert.Equal(currentOpacity, frame.CurrentOpacity, 3);
        Assert.Equal(currentVolumeFactor, frame.CurrentVolumeFactor, 3);
        Assert.Equal(nextVolumeFactor, frame.NextVolumeFactor, 3);
    }
}
```

Ejecutar y observar fallo por tipo faltante.

- [ ] **Paso 2: implementar los valores puros de transición**

```csharp
namespace Renuevo.Presenter.Media;

public enum BackgroundTransitionMode
{
    Compatible,
    Smooth
}
```

```csharp
namespace Renuevo.Presenter.Media;

public readonly record struct TransitionFrame(
    double NextOpacity,
    double CurrentOpacity,
    double CurrentVolumeFactor,
    double NextVolumeFactor)
{
    public static TransitionFrame Smooth(double progress)
    {
        var value = Math.Clamp(progress, 0, 1);
        return new(value, 1 - value, 1 - value, value);
    }
}
```

- [ ] **Paso 3: encapsular cada reproductor reutilizable**

`BackgroundSlot` debe crear exactamente una vez:

```csharp
Player = new MediaPlayer();
Drawing = new VideoDrawing { Player = Player, Rect = new Rect(0, 0, 1920, 1080) };
Brush = new DrawingBrush(Drawing) { Stretch = Stretch.UniformToFill };
Player.MediaEnded += OnMediaEnded;
```

`OnMediaEnded` debe volver a `TimeSpan.Zero` y llamar `Play()`. La clase debe exponer `OpenAsync(Uri, CancellationToken)`, resolviendo solamente al evento `MediaOpened`, propagando `MediaFailed`, y `Dispose()` para desuscribir `OnMediaEnded`, detener, cerrar y liberar el reproductor. No crear un reproductor por transición.

- [ ] **Paso 4: implementar `BackgroundPlayer` con dos slots**

El constructor recibe `Rectangle layerA`, `Rectangle layerB`; asigna los brushes y conserva un slot activo y otro inactivo. API pública exacta:

```csharp
public double Volume { get; set; }
public bool IsMuted { get; set; }
public bool IsPlaying { get; }
public Task PlayAsync(Uri source, CancellationToken cancellationToken = default);
public Task TransitionToAsync(
    Uri source,
    BackgroundTransitionMode mode,
    TimeSpan duration,
    CancellationToken cancellationToken = default);
public void Pause();
public void Resume();
public void Dispose();
```

Reglas de implementación:

- `PlayAsync`: abre en el slot activo, opacidad `1`, aplica volumen `0` si está silenciado y reproduce.
- `Compatible`: durante la primera mitad lleva el activo a negro y su volumen a cero; lo detiene y cierra; abre el siguiente recién entonces; durante la segunda mitad sube la nueva capa y su volumen. Nunca hay dos decodificadores reproduciendo simultáneamente.
- `Smooth`: abre el inactivo, reproduce ambos durante 400 ms y aplica `TransitionFrame.Smooth`; después detiene/cierra el anterior e intercambia slots.
- Un loop asíncrono de transición usa `Stopwatch`, `CompositionTarget.Rendering` o espera máxima de 16 ms; nunca `Thread.Sleep` ni bloqueo del dispatcher.
- Al cancelar, dejar exactamente un slot activo y otro detenido.
- `Pause` guarda si estaba reproduciendo, pausa el video y pone volumen efectivo en cero.
- `Resume` continúa desde la posición actual y restaura volumen/mute.

- [ ] **Paso 5: conectar video y controles sin reiniciarlo por diapositiva**

`PublicOutputWindow` crea un único `BackgroundPlayer` al cargar y lo dispone al cerrar. Solo los comandos explícitos de elegir/cambiar fondo llaman `PlayAsync`/`TransitionToAsync`; los eventos `Current` no lo hacen.

Agregar al operador:

- Selector de archivo MP4 de prueba.
- Switch `Compatible`/`Suave`, default compatible.
- Switch mute, default activado.
- Volumen 0–100.
- Al activar blackout: llamar primero `BackgroundPlayer.Pause()` y mostrar negro.
- Al desactivar: ocultar negro y llamar `Resume()`.

- [ ] **Paso 6: pruebas automatizadas y manuales**

```powershell
dotnet test --no-restore --filter FullyQualifiedName~TransitionFrameTests
dotnet test --no-restore
dotnet run --project src/Renuevo.Presenter
```

Con un MP4 ya normalizado H.264 1280×720/30:

1. Reproducir cinco minutos y cambiar letras repetidamente: la posición del video no vuelve a cero.
2. Blackout durante diez segundos: al volver, continúa aproximadamente desde la posición pausada.
3. Compatible: verificar en Administrador de tareas que no se solapen dos reproducciones.
4. Suave: verificar cruce de 400 ms y audio acompañando si se desmutea.

- [ ] **Paso 7: commit local**

```powershell
git add src/Renuevo.Presenter/Media src/Renuevo.Presenter/Outputs src/Renuevo.Presenter/MainWindow.* tests/Renuevo.Presenter.Tests/Media
git commit -m "feat: add native looping background playback"
```

## Tarea 7: instrumentar rendimiento sin dependencias externas

**Archivos:**

- Crear: `src/Renuevo.Presenter/Diagnostics/ProjectionMetrics.cs`
- Modificar: `src/Renuevo.Presenter/MainWindow.xaml`
- Modificar: `src/Renuevo.Presenter/MainWindow.xaml.cs`
- Crear: `docs/testing/n3060-prototype-acceptance.md`

- [ ] **Paso 1: crear métricas simples del proceso**

`ProjectionMetrics` debe usar solamente BCL/WPF:

- `Process.GetCurrentProcess().WorkingSet64` cada segundo.
- Conteo de `CompositionTarget.Rendering` para FPS aproximado de la UI.
- `Stopwatch` alrededor del comando de cambio; registrar tiempo hasta el siguiente `Rendering` de cada salida.
- Máximo retraso del dispatcher respecto de un `DispatcherTimer` de 100 ms.
- `IDisposable` para desuscribir todo.

No escribir cada frame en disco. Exponer un snapshot por segundo para la consola del operador y un botón que copie el resumen al portapapeles.

- [ ] **Paso 2: mostrar datos útiles, no un dashboard completo**

Agregar una sola línea en operador:

```text
RAM 184 MB | UI 59 fps | cambio público 18 ms | escenario 11 ms | pausa UI máx. 22 ms
```

Registrar también inicio con `Stopwatch` desde `App.OnStartup` hasta que `MainWindow.ContentRendered` ocurra.

- [ ] **Paso 3: crear el protocolo físico reproducible**

`docs/testing/n3060-prototype-acceptance.md` debe tener:

- Identificación de CPU, RAM, versión Windows, GPU/driver, modelo USB-HDMI y archivo de video.
- Pasos para configurar escritorio extendido y asignar público/escenario.
- Prueba inicial de 15 minutos para iteración.
- Prueba final de dos horas.
- Acciones cada cinco minutos: avanzar/retroceder, blackout, volumen y un cambio compatible de fondo.
- Cambio suave como prueba separada y opcional.
- Registro al minuto 0/15/30/60/90/120 de RAM, CPU, FPS y retraso máximo.
- Criterios: inicio <5 s; cambios <100 ms; proceso <350 MB; sin crecimiento continuo; sin congelamiento; sin FFmpeg; público 720p/30 estable; reconectar escenario no afecta público.
- Campo explícito `APROBADO/RECHAZADO` para modo compatible y otro para modo suave.

- [ ] **Paso 4: ejecutar pruebas de escritorio y commit**

```powershell
dotnet build --no-restore
dotnet test --no-build
git add src/Renuevo.Presenter/Diagnostics src/Renuevo.Presenter/MainWindow.* docs/testing/n3060-prototype-acceptance.md
git commit -m "feat: add projection performance diagnostics"
```

## Tarea 8: automatizar verificación y cerrar el prototipo

**Archivos:**

- Crear: `.github/workflows/desktop-ci.yml`
- Modificar: `README.md`
- Modificar: `docs/testing/n3060-prototype-acceptance.md` después de la prueba física

- [ ] **Paso 1: crear CI para Windows**

```yaml
name: desktop-ci

on:
  pull_request:
  push:
    branches: [main]

jobs:
  build-and-test:
    runs-on: windows-latest
    steps:
      - uses: actions/checkout@v4
      - uses: actions/setup-dotnet@v4
        with:
          global-json-file: global.json
          cache: true
          cache-dependency-path: '**/packages.lock.json'
      - run: dotnet restore --locked-mode
      - run: dotnet build --configuration Release --no-restore
      - run: dotnet test --configuration Release --no-build --logger trx
```

El workflow queda versionado; el agente no hace `push`, por lo que GitHub lo ejecutará recién cuando el usuario publique los commits.

- [ ] **Paso 2: verificación completa local**

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\verify-env.ps1
dotnet restore --locked-mode
dotnet build --configuration Release --no-restore
dotnet test --configuration Release --no-build
git diff --check
git status --short
```

Esperado:

- SDK exacto detectado.
- Build con `0 Warning(s)` y `0 Error(s)`.
- Todas las pruebas aprobadas.
- `git diff --check` sin salida.
- Solo archivos deliberadamente pendientes antes del commit.

- [ ] **Paso 3: ejecutar la prueba física de dos horas**

Usar `docs/testing/n3060-prototype-acceptance.md`. No declarar aprobada esta etapa con una prueba en una PC más potente. Completar el resultado real, incluyendo fallos.

- [ ] **Paso 4: decidir con evidencia**

- Si compatible aprueba: conservar WPF/MediaPlayer y habilitar el siguiente plan.
- Si compatible falla por decodificación: medir primero codec/driver/archivo; probar el mismo 720p con Media Foundation antes de cambiar arquitectura.
- Si el adaptador USB-HDMI degrada video: confirmar que público esté realmente en HDMI integrado y escenario sea la salida estática.
- Si solo suave falla: mantenerlo disponible pero deshabilitado por defecto en perfil bajo consumo.

- [ ] **Paso 5: commit local final**

```powershell
git add .github/workflows/desktop-ci.yml README.md docs/testing/n3060-prototype-acceptance.md
git commit -m "ci: verify Windows projection prototype"
git status --short
```

Esperado: árbol de trabajo limpio. No ejecutar `git push`.

## Revisión obligatoria antes de ejecutar

- [ ] Confirmar que todo requisito de esta etapa está trazado a la especificación aprobada.
- [ ] Buscar y eliminar marcadores de trabajo pendiente o implementaciones vacías del plan y del código de la etapa.
- [ ] Confirmar namespaces `Renuevo.Presenter.*` y target `net10.0-windows` en todos los proyectos.
- [ ] Confirmar que `Directory.Packages.props` es el único lugar con versiones NuGet.
- [ ] Confirmar que no se agregó ningún paquete de producción.
- [ ] Confirmar que ninguna salida puede caer automáticamente en la pantalla primaria.
- [ ] Confirmar que el cambio de diapositiva no llama a ninguna operación de video.
- [ ] Confirmar con test que `Next` es `null` en la última diapositiva.
- [ ] Confirmar que compatible no reproduce dos videos simultáneamente.
- [ ] Confirmar que blackout pausa video, silencia audio y no cambia escenario.
- [ ] Confirmar que todos los commits son locales y no hubo `push`.
