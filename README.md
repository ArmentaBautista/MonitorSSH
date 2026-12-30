# MonitorSSH

**MonitorSSH** es una aplicación para Windows que vigila el equipo donde se ejecuta y alerta cuando detecta ejecución de scripts de PowerShell y tráfico saliente SSH. Registra todos los eventos en disco y ofrece un panel de escritorio con icono en la bandeja del sistema, además de un modo consola para automatización.

![Panel principal de MonitorSSH](docs/captura-monitor.png)

## Características

- **Detección de PowerShell**
  - Sondeo de procesos `powershell.exe`, `pwsh.exe` y `powershell_ise.exe` con su línea de comandos (PID, proceso padre y argumentos).
  - Clasificación de scripts: `-File`, `-Command`, `-EncodedCommand` (con decodificación Base64), rutas `.ps1` y PowerShell ISE.
  - Lectura incremental del evento **4104 (Script Block Logging)** en los canales `Microsoft-Windows-PowerShell/Operational` (Windows PowerShell 5.1) y `PowerShellCore/Operational` (PowerShell 7+).
- **Detección de tráfico SSH saliente**
  - Lee la tabla TCP del sistema (IPv4 e IPv6) mediante `GetExtendedTcpTable` de `iphlpapi.dll`, sin ejecutar procesos externos.
  - Clasifica por proceso cliente SSH (`ssh.exe`, `plink.exe`, `putty.exe`, `winscp.exe`, `scp.exe`, `sftp.exe`) o por puerto remoto SSH (`22` y `2222` por defecto).
  - También alerta cuando se inicia un cliente SSH, aunque la conexión sea demasiado breve para el sondeo TCP.
- **Alertas**
  - Globo de notificación y sonido desde la bandeja del sistema.
  - Agrupación automática de alertas cuando se producen varias en pocos segundos.
  - Botón/opción para pausar y reanudar el monitoreo.
- **Registro de eventos**
  - Eventos diarios en JSONL (`eventos-AAAAMMDD.jsonl`).
  - Alertas en texto plano (`alertas-AAAAMMDD.log`).
  - Diagnósticos operativos en `monitor.log`.
  - Retención configurable (30 días por defecto).
- **Panel de escritorio**: eventos en vivo, contadores, filtros por categoría/alertas, detalle completo del evento seleccionado.
- **Modo consola**: útil para terminales, tareas programadas o pruebas.
- **Bajo privilegio**: no requiere administrador. No usa la red ni ejecuta PowerShell para monitorear, por lo que no se auto-detecta.

## Contenido del repositorio

```text
MonitorSSH/
├─ dist/MonitorSSH/              Ejecutables publicados (autocontenidos, win-x64)
│  ├─ MonitorSSH.exe             Aplicación de escritorio con bandeja
│  └─ MonitorSSH.Cli.exe         Monitor en modo consola
├─ src/
│  ├─ MonitorSSH.Core/           Sensores, modelos, configuración y logs
│  ├─ MonitorSSH.App/            Interfaz WinForms + icono de bandeja
│  └─ MonitorSSH.Cli/            Interfaz de consola
├─ tests/MonitorSSH.Tests/       Pruebas unitarias (xUnit)
├─ scripts/
│  ├─ publicar.ps1               Pruebas + publicación autocontenida
│  ├─ prueba-integracion.ps1     Prueba de extremo a extremo con eventos reales
│  ├─ activar-registro-4104.ps1  Habilita Script Block Logging (requiere admin)
│  └─ capturar-ventana.py        Utilidad para la captura de documentación
├─ docs/
│  ├─ DISENO.md                  Decisiones, arquitectura y seguridad
│  └─ captura-monitor.png        Captura del panel
├─ MonitorSSH.sln
└─ README.md
```

## Requisitos

- **Para ejecutar los binarios de `dist`**: Windows 10/11 (x64). Los ejecutables son autocontenidos; no hace falta instalar .NET.
- **Para compilar**: SDK de .NET 10.
- **Para las pruebas de integración**: Python 3 (para un listener TCP local) y, opcionalmente, `ssh.exe` (OpenSSH para Windows). Codificación UTF-8.

## Inicio rápido

1. Ejecuta `dist\MonitorSSH\MonitorSSH.exe`.
2. El panel muestra los eventos en vivo. Al cerrar la ventana, la aplicación se minimiza a la bandeja del sistema; para salir realmente: clic derecho en el icono de la bandeja → **Salir**.
3. En el primer inicio se crea `%LOCALAPPDATA%\MonitorSSH\config.json` y los logs se guardan en `%LOCALAPPDATA%\MonitorSSH\logs`.
4. Clic derecho en el icono de la bandeja: **Abrir panel**, **Pausar/Reanudar monitoreo**, **Abrir carpeta de logs**, **Abrir configuración** y **Salir**.

Modo consola:

```powershell
dist\MonitorSSH\MonitorSSH.Cli.exe
dist\MonitorSSH\MonitorSSH.Cli.exe --config C:\ruta\config.json --duracion 60 --sin-color
```

Opciones: `--config <ruta>`, `--duracion <segundos>`, `--sin-color`, `--ayuda`. Sin `--duracion`, se detiene con `Ctrl+C`.

La aplicación de escritorio también acepta `--config <ruta>`. Los cambios en la configuración se aplican al reiniciar el monitor.

## Qué detecta y cómo

| Actividad | Fuente | Condición | Resultado |
|---|---|---|---|
| Script de PowerShell | Proceso | Nuevo `powershell.exe`/`pwsh.exe`/`powershell_ise.exe` con argumentos de script (`-File`, `-Command`, `-EncodedCommand`, `.ps1`, ISE) | **Alerta** «Script de PowerShell ejecutado» |
| Consola interactiva de PowerShell | Proceso | Nuevo proceso sin argumentos de script | Evento informativo por defecto; alerta si `alertarConsolasPowerShell` es `true` |
| PowerShell sin línea de comandos accesible | Proceso | No se pudo leer la línea de comandos del proceso | **Alerta conservadora** «Proceso de PowerShell detectado (sin línea de comandos)» |
| Bloque de script de PowerShell | Registro de eventos 4104 | Nuevo evento 4104 en los canales de PowerShell | **Alerta** por el primer fragmento; los fragmentos adicionales se registran como informativos |
| Cliente SSH iniciado | Proceso | Nuevo `ssh.exe`, `plink.exe`, etc. | **Alerta** «Cliente SSH ejecutado» |
| Conexión SSH saliente | Tabla TCP | Conexión `ESTABLISHED`/`SYN_SENT` a una dirección no loopback, con proceso cliente SSH o puerto remoto SSH | **Alerta** «Conexión SSH saliente detectada» |

Notas de detección:

- **Línea base**: al iniciar se registran los procesos y conexiones existentes sin alertar; solo los nuevos generan eventos.
- Los eventos 4104 se leen con `EventLogReader` mediante consultas incrementales por `EventRecordID`. Se usa sondeo en lugar de `EventLogWatcher` porque la suscripción de `EventLogWatcher` no entrega eventos en todos los equipos sin privilegios elevados.
- El sondeo de procesos y conexiones usa `intervaloEscaneoMs` (500 ms por defecto). Procesos o conexiones que existan menos que ese intervalo pueden escapar al sondeo, salvo que estén cubiertos por el evento 4104 o por el inicio del proceso SSH.
- Por defecto se excluyen las conexiones a loopback (`127.0.0.0/8` y `::1`). Se pueden incluir con `incluirLoopback: true`.

### Activar el registro completo de PowerShell (opcional pero recomendado)

El evento 4104 solo se genera si **Script Block Logging** está habilitado. En algunos equipos PowerShell 7 puede registrar únicamente bloques marcados como sospechosos. Para habilitarlo en ambos PowerShell, ejecuta como administrador:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\activar-registro-4104.ps1
```

El script crea/actualiza las claves:

- `HKLM\SOFTWARE\Policies\Microsoft\Windows\PowerShell\ScriptBlockLogging` → `EnableScriptBlockLogging` (DWORD `1`) para Windows PowerShell 5.1.
- `HKLM\SOFTWARE\Policies\Microsoft\PowerShellCore\ScriptBlockLogging` → `EnableScriptBlockLogging` (DWORD `1`) para PowerShell 7+.

Cierra y vuelve a abrir las sesiones de PowerShell para que el cambio surta efecto. Sin este registro, MonitorSSH sigue detectando procesos de PowerShell mediante sondeo.

## Alertas y bandeja

- Cada alerta se escribe siempre en el log antes de notificarse.
- La notificación de escritorio se muestra como globo en la bandeja con sonido (`SystemSounds.Exclamation`).
- Si llegan más alertas dentro de `segundosEntreNotificaciones`, no se muestran globos individuales: se agrupan y se muestra un resumen cuando termina la ventana.
- Con `notificacionesEscritorio: false` no se muestran globos ni se reproduce sonido; los eventos siguen registrándose y apareciendo en el panel.
- La ventana se minimiza a la bandeja al cerrarla; la aplicación sigue monitoreando.

## Configuración

Archivo: `%LOCALAPPDATA%\MonitorSSH\config.json` (o la ruta indicada con `--config`).

```json
{
  "directorioLogs": "C:\\Users\\TuUsuario\\AppData\\Local\\MonitorSSH\\logs",
  "intervaloEscaneoMs": 500,
  "puertosSsh": [22, 2222],
  "clientesSsh": ["plink.exe", "putty.exe", "scp.exe", "sftp.exe", "ssh.exe", "winscp.exe"],
  "procesosPowerShell": ["powershell.exe", "powershell_ise.exe", "pwsh.exe"],
  "alertarConsolasPowerShell": false,
  "usarRegistroEventosPowerShell": true,
  "incluirLoopback": false,
  "diasRetencion": 30,
  "notificacionesEscritorio": true,
  "sonidoAlertas": true,
  "segundosEntreNotificaciones": 5
}
```

| Campo | Valor por defecto | Descripción |
|---|---|---|
| `directorioLogs` | `%LOCALAPPDATA%\MonitorSSH\logs` | Carpeta de logs. Si es relativa se resuelve respecto al archivo de configuración. |
| `intervaloEscaneoMs` | `500` | Intervalo de sondeo de procesos, conexiones y eventos 4104 (200–60000 ms). |
| `puertosSsh` | `[22, 2222]` | Puertos remotos que delatan tráfico SSH cuando el proceso no es un cliente conocido. |
| `clientesSsh` | `ssh.exe`, `plink.exe`, `putty.exe`, `winscp.exe`, `scp.exe`, `sftp.exe` | Nombres de proceso de clientes SSH. |
| `procesosPowerShell` | `powershell.exe`, `pwsh.exe`, `powershell_ise.exe` | Procesos de PowerShell vigilados. |
| `alertarConsolasPowerShell` | `false` | Si es `true`, también alerta al abrir una consola interactiva. |
| `usarRegistroEventosPowerShell` | `true` | Activa la lectura de eventos 4104. |
| `incluirLoopback` | `false` | Si es `true`, considera conexiones a `127.0.0.0/8` y `::1`. |
| `diasRetencion` | `30` | Días que se conservan `eventos-*.jsonl` y `alertas-*.log` (1–3650). |
| `notificacionesEscritorio` | `true` | Globos y sonido en la bandeja. |
| `sonidoAlertas` | `true` | Sonido al notificar. |
| `segundosEntreNotificaciones` | `5` | Ventana mínima entre globos individuales; el resto se agrupa. |

- Los valores fuera de rango se normalizan (`intervaloEscaneoMs` mínimo 200, `diasRetencion` mínimo 1, puertos fuera de 1–65535 se descartan).
- Las listas vacías de procesos, clientes SSH o puertos se sustituyen por los valores por defecto.
- Si el JSON es inválido, se guarda una copia como `config.invalido-AAAAMMDD-HHmmss.json` y se usan valores por defecto (se avisa en el panel y en `monitor.log`).

## Logs

| Archivo | Contenido |
|---|---|
| `eventos-AAAAMMDD.jsonl` | Una línea JSON por evento detectado (alertas e informativos). |
| `alertas-AAAAMMDD.log` | Solo alertas, en texto legible con fecha, categoría, origen, nivel, título y descripción. |
| `monitor.log` | Diagnósticos del monitor: inicio, detención, pausas, errores de sensores o de configuración. No se elimina por retención. |

Ejemplo de línea JSONL:

```json
{"marcaTiempo":"2026-12-30T00:20:19.1234567-06:00","equipo":"MI-PC","categoria":"Ssh","origen":"ConexionTcp","nivel":"Advertencia","titulo":"Conexión SSH saliente detectada","descripcion":"Conexión saliente SSH detectada: ssh.exe (PID 33608) desde 192.168.1.10:59316 hacia 203.0.113.10:22. Estado: ESTABLISHED. Clasificada por proceso cliente SSH.","esAlerta":true,"proceso":"ssh.exe","procesoId":33608,"direccionLocal":"192.168.1.10","puertoLocal":59316,"direccionRemota":"203.0.113.10","puertoRemoto":22,"estadoConexion":"ESTABLISHED"}
```

Ejemplo de línea de alertas:

```text
2026-12-30 00:20:19 -06:00 [ALERTA] [Ssh/ConexionTcp] [Advertencia] Conexión SSH saliente detectada :: Conexión saliente SSH detectada: ssh.exe (PID 33608) desde 192.168.1.10:59316 hacia 203.0.113.10:22. Estado: ESTABLISHED. Clasificada por proceso cliente SSH.
```

Campos del JSONL (`equipo` se incluye siempre; los campos sin valor se omiten):

| Campo | Descripción |
|---|---|
| `marcaTiempo` | Fecha y hora ISO 8601 con desfase horario. |
| `equipo` | Nombre del equipo. |
| `categoria` | `PowerShell`, `Ssh` o `Sistema`. |
| `origen` | `Proceso`, `ConexionTcp`, `RegistroEventosWindows` o `Sistema`. |
| `nivel` | `Informacion`, `Advertencia` o `Critico`. |
| `titulo` / `descripcion` | Resumen legible del evento. |
| `esAlerta` | `true` si el evento dispara alerta. |
| `proceso` / `procesoId` / `procesoPadreId` | Proceso implicado. |
| `lineaComandos` | Línea de comandos capturada (máximo 8000 caracteres; puede contener datos sensibles). |
| `usuario` | Usuario resuelto desde el SID del evento 4104, si está disponible. |
| `direccionLocal` / `puertoLocal` / `direccionRemota` / `puertoRemoto` / `estadoConexion` | Datos de la conexión TCP. |
| `idEvento` | Identificador del evento de Windows (4104). |
| `guion` | Texto del bloque de script (4104, máximo 16000 caracteres) o comando decodificado. |
| `rutaGuion` | Ruta del archivo `.ps1` cuando se pudo determinar. |

Los archivos son UTF-8 sin BOM y se abren/comparten para escritura en modo append. La retención se aplica al iniciar el monitor; `monitor.log` no rota.

> **Privacidad**: las líneas de comandos y los bloques de script pueden contener contraseñas, tokens o rutas internas. Los logs se guardan bajo el perfil del usuario; protégelos y aplícales la retención/control de acceso de tu organización.

## Compilar, probar y publicar

```powershell
# Compilar
dotnet build MonitorSSH.sln -c Release

# Pruebas unitarias
dotnet test tests\MonitorSSH.Tests\MonitorSSH.Tests.csproj -c Release

# Publicar ejecutables autocontenidos (ejecuta antes las pruebas)
powershell -ExecutionPolicy Bypass -File scripts\publicar.ps1

# Prueba de integración de extremo a extremo
powershell -ExecutionPolicy Bypass -File scripts\prueba-integracion.ps1
```

La prueba de integración crea un listener TCP local en `127.0.0.1:2222`, lanza el monitor con una configuración temporal, ejecuta scripts de PowerShell y conexiones SSH de prueba, y comprueba que se detecten los eventos y se escriban los logs. Genera todo bajo `TestResults\integracion` y no toca la configuración ni los logs reales. Requiere el puerto 2222 libre, Python 3 y (opcionalmente) `ssh.exe`. Se le puede indicar el ejecutable con `-Ejecutable <ruta>`.

## Autoarranque (opcional)

- **Aplicación de escritorio**: crea un acceso directo a `MonitorSSH.exe` en `shell:startup` (Win+R → `shell:startup`). La ventana se abre al iniciar sesión y puedes minimizarla a la bandeja.
- **Consola / tarea programada**: crea una tarea en el Programador de tareas que ejecute `MonitorSSH.Cli.exe` con las opciones deseadas (por ejemplo `--config C:\ruta\config.json`). El proceso debe ejecutarse en la sesión del usuario cuyos eventos/red se quieren vigilar.

## Limitaciones y consideraciones

- Detección basada en **metadatos** (procesos, tabla TCP y eventos de Windows); no inspecciona el contenido de los paquetes ni descifra SSH.
- El sondeo por intervalos puede no ver procesos/conexiones extremadamente breves. Para SSH breve se compensa con la alerta de inicio del proceso; para PowerShell con el evento 4104 si el registro está activado.
- La línea de comandos de procesos de otros usuarios o de vida muy corta puede no estar disponible; en ese caso el proceso de PowerShell se alerta de forma conservadora.
- El evento 4104 depende de la política de registro de cada equipo. Windows PowerShell 5.1 y PowerShell 7+ usan canales distintos; ambos son vigilados.
- Los logs son archivos locales de solo adición, útiles para auditoría, pero no están firmados ni son inmutables frente a un atacante con control del equipo.
- Esta herramienta es un monitor de apoyo; no sustituye a un EDR, SIEM ni a las políticas de auditoría del sistema.

## Seguridad y diseño

Consulta [docs/DISENO.md](docs/DISENO.md) para ver alternativas evaluadas, arquitectura, modelo de amenazas y correspondencia con controles NIST SP 800-53 (AU/SI/CM/AC).
