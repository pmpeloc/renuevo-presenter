# Configuración de desarrollo en Windows

## Requisitos

1. Windows 11 actualizado y drivers Intel/DisplayLink instalados desde el fabricante del equipo o adaptador.
2. [.NET SDK 10.0.302 x64](https://dotnet.microsoft.com/download/dotnet/10.0).
3. Visual Studio Community 2026 18.8 o superior compatible con .NET 10. Abrir `.vsconfig` en Visual Studio Installer para instalar **Desarrollo de escritorio de .NET**.
4. Git. Node no es requisito en esta etapa; cuando comience el editor web se fijará con NVM y `.nvmrc`.

FFmpeg se distribuirá con la aplicación en una etapa posterior; no se instala globalmente.

## Inicio

```powershell
git clone <repositorio>
cd renuevo-presenter
powershell -ExecutionPolicy Bypass -File .\scripts\verify-env.ps1
dotnet restore --locked-mode
dotnet build --no-restore
dotnet test --no-build
```

Los SDK de .NET conviven lado a lado. `global.json` selecciona la banda requerida para este repositorio, por lo que no es necesario desinstalar .NET 8.
