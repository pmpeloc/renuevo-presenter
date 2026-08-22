# Cómo publicar una versión nueva

## Generar el instalador

```powershell
powershell -ExecutionPolicy Bypass -File scripts\release.ps1 -Version 0.1.2
```

Deja en `releases\`: `RenuevoPresenter-win-Setup.exe` (instalador completo,
"siguiente, siguiente, listo"), el paquete full, el **delta** (chiquito, es lo
que baja la app instalada) y los manifiestos.

## Cómo se actualizan las instalaciones

La app instalada chequea al arrancar y cada hora, descarga en segundo plano
y aplica **solo al reiniciar la app** (nunca corta una sesión en vivo). En
Ajustes se ve la versión actual y si hay una actualización esperando.

La fuente de actualizaciones es, en este orden:

1. `UpdateUrl` en `%APPDATA%\RenuevoPresenter\config.json` (hoy apunta a la
   carpeta `releases\` de este repo: cada vez que corras `release.ps1`, la
   app instalada en esta máquina se actualiza sola al reiniciar).
2. Sin `UpdateUrl`: **GitHub Releases** de `pmpeloc/renuevo-presenter`.

## Publicar en GitHub Releases (para actualizar otras máquinas)

Cuando haya una segunda computadora, publicá el release para que se
actualice por internet:

```powershell
vpk upload github --repoUrl https://github.com/pmpeloc/renuevo-presenter `
    --publish --releaseName "v0.1.2" --tag v0.1.2 --token <TOKEN_GITHUB> `
    --outputDir releases
```

(o crear el release a mano en GitHub y adjuntar TODOS los archivos de
`releases\`). En las otras máquinas, borrar `UpdateUrl` del config para que
usen GitHub. Requiere que el repositorio esté pusheado y sea accesible.

## Instalar en una máquina nueva

Copiar `RenuevoPresenter-win-Setup.exe` (pendrive o descarga del release) y
ejecutarlo. Incluye todo: .NET, la UI, FFmpeg. PowerPoint (para pptx) y la
extensión HEVC se instalan aparte si hacen falta. Si el remoto desde el
celular no conecta, permitir la app en el Firewall de Windows (o
`netsh advfirewall firewall add rule name="Renuevo" dir=in action=allow
protocol=TCP localport=7777` como administrador).
