# Ejecuta las pruebas y publica la aplicación y la consola como ejecutables autocontenidos.
$ErrorActionPreference = 'Stop'

$raiz = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$destino = Join-Path $raiz 'dist\MonitorSSH'
$runtime = 'win-x64'

Write-Host '== Ejecutando pruebas =='
dotnet test (Join-Path $raiz 'tests\MonitorSSH.Tests\MonitorSSH.Tests.csproj') -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'Las pruebas unitarias fallaron; no se publica.' }

if (Test-Path $destino) { Remove-Item $destino -Recurse -Force }
New-Item -ItemType Directory -Force -Path $destino | Out-Null

$argumentos = @(
    '-c', 'Release',
    '-r', $runtime,
    '--self-contained', 'true',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:DebugType=None',
    '-p:DebugSymbols=false',
    '-o', $destino,
    '--nologo'
)

Write-Host '== Publicando aplicación de escritorio =='
dotnet publish (Join-Path $raiz 'src\MonitorSSH.App\MonitorSSH.App.csproj') @argumentos
if ($LASTEXITCODE -ne 0) { throw 'Falló la publicación de MonitorSSH.exe.' }

Write-Host '== Publicando consola =='
dotnet publish (Join-Path $raiz 'src\MonitorSSH.Cli\MonitorSSH.Cli.csproj') @argumentos
if ($LASTEXITCODE -ne 0) { throw 'Falló la publicación de MonitorSSH.Cli.exe.' }

Write-Host '== Resultado =='
Get-ChildItem $destino | Sort-Object Name | Select-Object Name, @{n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } } | Format-Table -AutoSize
Write-Host "Publicación completada en $destino"
