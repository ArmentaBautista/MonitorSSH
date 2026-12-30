#Requires -RunAsAdministrator
<#
    Habilita el registro de bloques de script de PowerShell (evento 4104) para
    Windows PowerShell 5.1 y PowerShell 7+. Debe ejecutarse como administrador.
    Sin esto, MonitorSSH sigue detectando procesos de PowerShell mediante sondeo,
    pero el registro de eventos puede contener solo bloques marcados como sospechosos.
#>
$ErrorActionPreference = 'Stop'

$destinos = @(
    @{ Ruta = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\PowerShell\ScriptBlockLogging'; Nombre = 'Windows PowerShell 5.1' },
    @{ Ruta = 'HKLM:\SOFTWARE\Policies\Microsoft\PowerShellCore\ScriptBlockLogging'; Nombre = 'PowerShell 7+' }
)

foreach ($destino in $destinos) {
    if (-not (Test-Path $destino.Ruta)) { New-Item -Path $destino.Ruta -Force | Out-Null }
    New-ItemProperty -Path $destino.Ruta -Name 'EnableScriptBlockLogging' -Value 1 -PropertyType DWord -Force | Out-Null
    Write-Host ("Registro de bloques de script habilitado para " + $destino.Nombre)
}

Write-Host 'Cierre y vuelva a abrir las sesiones de PowerShell para que el cambio surta efecto.'
