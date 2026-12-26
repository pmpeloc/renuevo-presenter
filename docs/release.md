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

Con `gh` (usado de la v0.1.47 en adelante). Primero como borrador, para que nadie
baje una versión a medias:

1. Preparar aparte `releases.win.json` y `RELEASES` **solo con la versión nueva**:
   en el primero, las entradas Full y Delta; en el segundo, la línea del `-full`,
   en UTF-8 con BOM. Los de `releases\` traen todo el historial.
2. Crear el borrador con esos dos y el `-delta`:
   `gh release create vX.Y.Z --target main --draft --title vX.Y.Z --notes "…" <archivos>`
3. Subir con `gh release upload vX.Y.Z <archivo>` el `-full.nupkg`,
   `RenuevoPresenter-win-Setup.exe` y `RenuevoPresenter-win-Portable.zip`.
   Son unos 145 MB cada uno: el `-full` de la v0.1.49 tardó 8,6 min. Se pueden subir los
   tres a la vez: en la v0.1.52 y la v0.1.53 tardaron unos 4 min en total.
4. Comparar las huellas de los 6 archivos: `gh release view vX.Y.Z --json assets`
   (campo `digest`) contra `sha256sum` de los locales.
5. Recién ahí: `gh release edit vX.Y.Z --draft=false --latest`.

Antes de `release.ps1`, copiar `releases.win.json`, `RELEASES` y `assets.win.json` a
`releases\indices-<versión anterior>\`: hacen falta para volver atrás en esta compu
(pasos en `progress.md`, «Cómo volver a la 0.1.51»).

No correr `release.ps1` durante una subida: reescribe `releases\`. En las otras
máquinas, `UpdateUrl` vacío en el config para que usen GitHub.

## Instalar en una máquina nueva

Copiar `RenuevoPresenter-win-Setup.exe` (pendrive o descarga del release) y
ejecutarlo. Incluye todo: .NET, la UI, FFmpeg. PowerPoint (para pptx) y la
extensión HEVC se instalan aparte si hacen falta. Si el remoto desde el
celular no conecta, permitir la app en el Firewall de Windows (o
`netsh advfirewall firewall add rule name="Renuevo" dir=in action=allow
protocol=TCP localport=7777` como administrador).
