# Lee lo que midió el monitor de recursos en cada compu y muestra qué anduvo lento.
# Uso: powershell -ExecutionPolicy Bypass -File scripts\telemetria.ps1 [-Sesiones 3] [-Json salida.json]
# Usa la conexión guardada en los ajustes de la app instalada; no muestra ninguna clave. Solo lee.
param([int]$Sesiones = 3, [string]$Json)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$config = [IO.File]::ReadAllText("$env:APPDATA\RenuevoPresenter\config.json") | ConvertFrom-Json
if (-not $config.SupabaseUrl) { throw 'Esta compu no tiene la nube configurada en Ajustes.' }

$request = [Net.WebRequest]::Create("$($config.SupabaseUrl)/rest/v1/app_settings?key=like.telemetry_*&select=key,value,updated_at")
$request.Headers.Add('apikey', $config.SupabaseAnonKey)
$request.Headers.Add('Authorization', "Bearer $($config.SupabaseAnonKey)")
$request.Headers.Add('x-church-code', $config.ChurchCode)
$response = $request.GetResponse()
$reader = New-Object IO.StreamReader($response.GetResponseStream(), [Text.Encoding]::UTF8)
$text = $reader.ReadToEnd()
$response.Close()
if ($Json) { [IO.File]::WriteAllText([IO.Path]::GetFullPath($Json), $text) }

$rows = $text | ConvertFrom-Json
if (@($rows).Count -eq 0) { 'Todavía no subió nada ninguna compu.'; return }
foreach ($row in $rows) {
    "`n=== $($row.value.computer) (subido $($row.updated_at))"
    foreach ($s in @($row.value.sessions) | Select-Object -Last $Sesiones) {
        $m = @($s.minutes)
        $frames = ($m | Measure-Object frames -Sum).Sum
        $dropped = ($m | Measure-Object dropped -Sum).Sum
        $lost = if ($frames) { '{0:0.0} %' -f (100 * $dropped / $frames) } else { 'sin video' }
        "`n-- $($s.start) a $($s.end) | v$($s.version) | $($s.cores) núcleos, $($s.totalMb) MB$(if (-not $s.closed) { ' | NO cerró bien (corte de luz o cierre forzado)' })"
        '   procesador: promedio {0:0} %, pico {1:0} % | memoria libre mínima: {2} MB | cuadros perdidos: {3}' -f `
            ($m | Measure-Object cpu -Average).Average, ($m | Measure-Object cpuMax -Maximum).Maximum,
            ($m | Where-Object freeMbMin -gt 0 | Measure-Object freeMbMin -Minimum).Minimum, $lost
        if ($s.sync) { "   sincronización: $($s.sync)" }
        "   frenos: $($s.stallCount)"
        @($s.stalls) | Where-Object { $_ } | Group-Object kind | ForEach-Object {
            '     {0}: {1} veces, el peor {2:0.0} s' -f $_.Name, $_.Count, (($_.Group | Measure-Object ms -Maximum).Maximum / 1000)
        }
        @($s.stalls) | Where-Object { $_ } | Sort-Object ms -Descending | Select-Object -First 10 | ForEach-Object {
            '     {0:0.0} s  {1}  {2}  {3}' -f ($_.ms / 1000), $_.at, $_.kind, $_.context
        }
    }
}
