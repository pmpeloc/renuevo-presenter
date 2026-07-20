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
