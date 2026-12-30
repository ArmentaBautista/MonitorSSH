param(
    [string]$Ejecutable
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Sockets

$raiz = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $Ejecutable) {
    $candidatos = @(
        (Join-Path $raiz 'dist\MonitorSSH\MonitorSSH.Cli.exe'),
        (Join-Path $raiz 'src\MonitorSSH.Cli\bin\Release\net10.0-windows\MonitorSSH.Cli.exe')
    )
    $Ejecutable = $candidatos | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $Ejecutable -or -not (Test-Path $Ejecutable)) { throw 'No se encontró MonitorSSH.Cli.exe. Ejecute scripts\publicar.ps1 o compile el proyecto en Release.' }
$Ejecutable = (Resolve-Path $Ejecutable).Path

$dir = Join-Path $raiz 'TestResults\integracion'
if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $dir | Out-Null

$puerto = 2222
$configPath = Join-Path $dir 'config.json'
$config = [ordered]@{
    directorioLogs = (Join-Path $dir 'logs')
    intervaloEscaneoMs = 300
    puertosSsh = @($puerto)
    usarRegistroEventosPowerShell = $true
    incluirLoopback = $true
    alertarConsolasPowerShell = $false
    diasRetencion = 30
    notificacionesEscritorio = $false
    sonidoAlertas = $false
    segundosEntreNotificaciones = 5
}
$config | ConvertTo-Json -Depth 5 | Set-Content -Path $configPath -Encoding UTF8

# Script simple: debe detectarse por proceso (espera activa para que el sondeo lo observe)
$scriptProceso = Join-Path $dir 'evento-proceso.ps1'
Set-Content -Path $scriptProceso -Value @"
Start-Sleep -Milliseconds 1500
Write-Output 'markerssh-proceso-ok'
"@ -Encoding UTF8

# Script con contenido que PowerShell registra como sospechoso y genera evento 4104
$script4104 = Join-Path $dir 'evento-4104.ps1'
@'
$codigo = 'Write-Output "markerssh-4104-ok"'
$codificado = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($codigo))
& pwsh -NoProfile -EncodedCommand $codificado
Start-Sleep -Milliseconds 1200
'@ | Set-Content -Path $script4104 -Encoding UTF8

$listenerPy = Join-Path $dir 'listener.py'
@'
import socket, threading, time, sys
def serve(port):
    s = socket.socket()
    s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    s.bind(("127.0.0.1", port))
    s.listen(5)
    s.settimeout(0.5)
    end = time.time() + 25
    while time.time() < end:
        try:
            c, _ = s.accept()
            time.sleep(2.5)
            c.close()
        except socket.timeout:
            pass
        except Exception:
            break
    s.close()
t = threading.Thread(target=serve, args=(int(sys.argv[1]),), daemon=True)
t.start()
t.join()
'@ | Set-Content -Path $listenerPy -Encoding UTF8

$listener = $null
$cli = $null
try {
    $listener = Start-Process -FilePath 'python' -ArgumentList @($listenerPy, "$puerto") -PassThru -WindowStyle Hidden
    Start-Sleep -Milliseconds 900

    $stdout = Join-Path $dir 'consola.out.txt'
    $stderr = Join-Path $dir 'consola.err.txt'
    $cli = Start-Process -FilePath $Ejecutable -ArgumentList @('--config', $configPath, '--duracion', '18', '--sin-color') -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru -WindowStyle Hidden
    Start-Sleep -Milliseconds 1800

    # 1) Ejecución de un script de PowerShell simple (detección por proceso)
    $null = & pwsh -NoProfile -File $scriptProceso 2>&1
    Start-Sleep -Milliseconds 400

    # 2) Ejecución de un script sospechoso (debe generar evento 4104)
    $null = & pwsh -NoProfile -File $script4104 2>&1
    Start-Sleep -Milliseconds 400

    # 3) Conexión TCP saliente al puerto SSH configurado, mantenida abierta durante 1,5 s
    $cliente = [System.Net.Sockets.TcpClient]::new()
    try {
        $tarea = $cliente.ConnectAsync('127.0.0.1', $puerto)
        if (-not $tarea.Wait(3000)) { throw 'No se pudo conectar al puerto de prueba.' }
        Start-Sleep -Milliseconds 1500
    } finally { $cliente.Dispose() }
    Start-Sleep -Milliseconds 400

    # 4) Cliente SSH real contra el listener de prueba (mantiene la conexión esperando banner)
    $ssh = Get-Command ssh.exe -ErrorAction SilentlyContinue
    if ($ssh) {
        $argsSsh = @('-o','BatchMode=yes','-o','StrictHostKeyChecking=no','-o','UserKnownHostsFile=NUL','-o','ConnectTimeout=2','-p',"$puerto",'127.0.0.1')
        $procesoSsh = Start-Process -FilePath $ssh.Source -ArgumentList $argsSsh -PassThru -WindowStyle Hidden
        $null = $procesoSsh.WaitForExit(5000)
        if (-not $procesoSsh.HasExited) { $procesoSsh.Kill() }
    } else {
        Write-Host '[aviso] ssh.exe no está disponible; se omite la prueba de cliente SSH.'
    }

    $null = $cli.WaitForExit(25000)
    if (-not $cli.HasExited) { $cli.Kill(); throw 'El monitor no terminó dentro del tiempo esperado.' }
}
finally {
    if ($cli -and -not $cli.HasExited) { $cli.Kill() }
    if ($listener -and -not $listener.HasExited) { $listener.Kill() }
}

Write-Host '--- Salida del monitor (extracto) ---'
Get-Content (Join-Path $dir 'consola.out.txt') -Encoding UTF8 | Select-Object -First 40
$erroresConsola = Get-Content (Join-Path $dir 'consola.err.txt') -Encoding UTF8 -ErrorAction SilentlyContinue
if ($erroresConsola) { Write-Host '--- stderr ---'; $erroresConsola }

$archivosEventos = Get-ChildItem (Join-Path $dir 'logs') -Filter 'eventos-*.jsonl' -ErrorAction SilentlyContinue
if (-not $archivosEventos) { throw 'No se generaron archivos de eventos.' }
$eventos = @($archivosEventos | ForEach-Object { Get-Content $_.FullName -Encoding UTF8 } | ForEach-Object { $_ | ConvertFrom-Json })

Write-Host ('Eventos registrados: ' + $eventos.Count)

$fallos = [System.Collections.Generic.List[string]]::new()

$nombreProceso = Split-Path $scriptProceso -Leaf
$nombre4104 = Split-Path $script4104 -Leaf

$evProcesoPs = @($eventos | Where-Object { $_.categoria -eq 'PowerShell' -and $_.origen -eq 'Proceso' -and $_.lineaComandos -like "*$nombreProceso*" })
if ($evProcesoPs.Count -eq 0) { $fallos.Add('No se detectó por proceso el script de PowerShell simple.') }

$ev4104 = @($eventos | Where-Object { $_.idEvento -eq 4104 -and (($_.rutaGuion -like "*$nombre4104*") -or ($_.guion -like '*markerssh-4104-ok*')) })
if ($ev4104.Count -eq 0) { $fallos.Add('No se detectó el evento 4104 del script sospechoso.') }

$evSshProceso = @($eventos | Where-Object { $_.categoria -eq 'Ssh' -and $_.origen -eq 'Proceso' -and $_.proceso -like 'ssh*' })
if ($evSshProceso.Count -eq 0) { $fallos.Add('No se detectó el proceso del cliente SSH.') }

$evSshConexion = @($eventos | Where-Object { $_.categoria -eq 'Ssh' -and $_.origen -eq 'ConexionTcp' -and $_.puertoRemoto -eq $puerto -and $_.proceso -like 'ssh*' })
if ($evSshConexion.Count -eq 0) { $fallos.Add('No se detectó la conexión SSH saliente asociada a ssh.exe.') }

$evPuerto = @($eventos | Where-Object { $_.categoria -eq 'Ssh' -and $_.origen -eq 'ConexionTcp' -and $_.puertoRemoto -eq $puerto -and $_.proceso -notlike 'ssh*' })
if ($evPuerto.Count -eq 0) { $fallos.Add('No se detectó la conexión saliente al puerto SSH configurado desde otro proceso.') }

$archivoAlertas = Get-ChildItem (Join-Path $dir 'logs') -Filter 'alertas-*.log' -ErrorAction SilentlyContinue
if (-not $archivoAlertas) { $fallos.Add('No se generó el archivo de alertas.') }

Write-Host '--- Eventos relevantes ---'
@($evProcesoPs + $ev4104 + $evSshProceso + $evSshConexion + $evPuerto) |
    Sort-Object marcaTiempo -Unique |
    Select-Object marcaTiempo, categoria, origen, nivel, titulo, proceso, puertoRemoto, estadoConexion |
    Format-Table -AutoSize | Out-String -Width 240 | Write-Host

Write-Host '--- monitor.log ---'
Get-Content (Join-Path $dir 'logs\monitor.log') -Encoding UTF8 -ErrorAction SilentlyContinue | Select-Object -First 20

if ($fallos.Count -gt 0) {
    Write-Host '--- FALLOS ---'
    $fallos | ForEach-Object { Write-Host (" - " + $_) }
    exit 1
}

Write-Host 'PRUEBA DE INTEGRACIÓN CORRECTA.'
