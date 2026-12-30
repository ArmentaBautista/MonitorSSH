# Diseño de MonitorSSH

- **Estado**: implementado y verificado (pruebas unitarias + integración real).
- **Plataforma**: Windows 10/11 x64.
- **Stack**: .NET 10, WinForms, C#.
- **Alcance**: monitoreo local de ejecución de PowerShell y tráfico SSH saliente, con alertas y registro de eventos.

## 1. Objetivo

Construir una aplicación que se ejecute en el mismo equipo que vigila, detecte:

1. ejecución de scripts/procesos de PowerShell;
2. conexiones salientes SSH (y inicio de clientes SSH);

y que ante esos eventos **alerte al usuario** y **registre evidencia** en archivos locales, sin requerir infraestructura externa ni privilegios de administrador.

## 2. Requisitos

### Funcionales

| ID | Requisito |
|---|---|
| RF-01 | Detectar la ejecución de scripts de PowerShell en el equipo local. |
| RF-02 | Detectar tráfico saliente SSH en el equipo local. |
| RF-03 | Emitir una alerta visible (bandeja/escritorio y consola) cuando se detecte RF-01 o RF-02. |
| RF-04 | Registrar todos los eventos detectados con fecha, categoría, origen, nivel, título y detalle. |
| RF-05 | Mantener logs diarios con retención configurable. |
| RF-06 | Permitir configurar intervalos, puertos SSH, procesos vigilados, retención y notificaciones. |
| RF-07 | Ofrecer una interfaz gráfica con historial, filtros y detalle, y una interfaz de consola. |
| RF-08 | Permitir pausar/reanudar el monitoreo y minimizar la aplicación a la bandeja. |

### No funcionales

| ID | Requisito |
|---|---|
| RNF-01 | Ejecutarse con privilegios de usuario estándar (sin administrador). |
| RNF-02 | No requerir conexión a Internet ni servicios externos. |
| RNF-03 | Consumo de CPU moderado y estable (sondeo configurable, WMI solo para procesos nuevos). |
| RNF-04 | Tolerancia a fallos: un sensor o archivo de log inaccesible no debe detener el resto del monitoreo. |
| RNF-05 | Configuración validada y con valores seguros por defecto. |
| RNF-06 | Código mantenible, con el dominio y la interfaz en español. |
| RNF-07 | Registro fail-safe: el evento se escribe en disco antes de notificarse a la interfaz. |

## 3. Alternativas evaluadas

| Criterio | A. .NET 10 + WinForms + sensores nativos (elegida) | B. Python + psutil/pywin32 + Tkinter/pystray | C. Servicio Windows + panel web (ASP.NET/Blazor) |
|---|---|---|---|
| Privilegios | Usuario estándar; APIs de lectura | Usuario estándar (algunas APIs WMI/Event Log requieren configuración) | Servicio requiere administrador para instalar/operar |
| Dependencias en ejecución | Autocontenida (publicación self-contained) | Requiere Python y paquetes; empaquetado pesado | Runtime ASP.NET + servicio + navegador |
| Integración con Windows | Directa: P/Invoke `iphlpapi`, WMI, EventLogReader, WinForms/bandeja | Buena con pywin32/WMI, pero más frágil y heterogénea | Nativa en .NET, pero más piezas |
| UI y alertas | WinForms + NotifyIcon, globos y sonido sin dependencias | Tkinter/pystray, apariencia más limitada | Panel web completo; notificaciones requieren mecanismo extra |
| Rendimiento | Muy bueno; sin arranques de intérpretes | Adecuado; mayor huella | Bueno, pero mayor complejidad operativa |
| Esfuerzo / mantenibilidad | Medio; código tipado y pruebas xUnit | Bajo/medio; menor tipado, más dependencias | Alto; multi-servicio y despliegue |
| Ajuste al requisito | **Alto**: app local, alertas de escritorio, bajo privilegio | Medio | Bajo/medio: sobredimensionado para un solo equipo |

**Decisión**: alternativa A. Aporta interfaz nativa, alertas de bandeja, ejecutable autocontenido y acceso directo a las fuentes de telemetría de Windows sin añadir un servicio ni un runtime interpretado.

## 4. Arquitectura

Arquitectura en capas (interfaces → fachada → servicio/detección → fuentes de Windows):

Diagrama de componentes (Mermaid):

```mermaid
flowchart LR
  UI["MonitorSSH.exe (WinForms + bandeja)"] --> MM["MotorMonitor"]
  CLI["MonitorSSH.Cli.exe (consola)"] --> MM
  MM --> SM["ServicioMonitor"]
  MM --> LOG["EscritorLogs"]
  SM --> DP["DetectorProcesos"]
  SM --> DC["DetectorConexionesSsh"]
  SM --> DE["DetectorEventosPowerShell"]
  DP --> SRC1["System.Diagnostics + WMI Win32_Process"]
  DC --> SRC2["GetExtendedTcpTable (iphlpapi.dll)"]
  DE --> SRC3["EventLogReader (eventos 4104)"]
```

### Flujo de un evento

1. Un detector devuelve uno o más `EventoMonitor` (modelo inmutable).
2. `ServicioMonitor` aplica línea base, deduplicación y pausa; luego llama a `EventoDetectado`.
3. `MotorMonitor` escribe el evento en `eventos-AAAAMMDD.jsonl` y, si `esAlerta`, en `alertas-AAAAMMDD.log`. Solo después notifica a la interfaz/consola.
4. La interfaz WinForms marshalea la actualización al hilo de UI con `BeginInvoke`; la consola imprime la línea.
5. Las notificaciones de escritorio se agrupan con una ventana mínima (`segundosEntreNotificaciones`) para evitar saturar de globos.

### Hilos y concurrencia

- Tres bucles independientes con `PeriodicTimer`: procesos, conexiones TCP y lectura de eventos 4104.
- El detector de eventos 4104 **consume** eventos durante la pausa para no acumular backlog, pero no los notifica; procesos y conexiones simplemente no se sondean mientras está pausado.
- `ServicioMonitor` protege su estado con `lock`, usa campos `volatile` para `Activo`/`Pausado` y limita la frecuencia de diagnósticos de error repetidos (60 s).
- `EscritorLogs` serializa las escrituras con un `lock` y abre cada archivo en modo append.
- Los proveedores WMI/TCP solo son usados por el bucle correspondiente; el icono de bandeja y los controles se manipulan únicamente en el hilo de UI.

### Estructura de proyectos

| Proyecto | Responsabilidad |
|---|---|
| `MonitorSSH.Core` | Modelos, configuración, clasificadores, sensores, servicio, fachada y logs. Sin dependencia de WinForms. |
| `MonitorSSH.App` | WinForms, panel principal, bandeja, notificaciones, icono. |
| `MonitorSSH.Cli` | Entrada de consola, argumentos `--config`, `--duracion`, `--sin-color`. |
| `MonitorSSH.Tests` | Pruebas unitarias xUnit de clasificadores, detectores, parser 4104, logs y configuración. |

## 5. Decisiones de detección

### ADR-01. Procesos de PowerShell

- **Decisión**: enumerar con `Process.GetProcessesByName` en cada ciclo; para PIDs nuevos consultar WMI (`Win32_Process`) una sola vez y cachear línea de comandos/PID padre; clasificar con `ClasificadorPowerShell`.
- **Motivo**: `Process` es rápido y no requiere privilegios; WMI aporta la línea de comandos. Consultar WMI solo para procesos nuevos evita saturarlo y reduce el costo por ciclo.
- **Fallback**: si WMI falla, el proceso se sigue detectando por nombre y se alerta de forma conservadora si es PowerShell sin línea de comandos. Se reintenta WMI tras 30 s.
- **Alternativas descartadas**: `Win32_ProcessStartTrace` y ETW de procesos requieren privilegios/registro adicionales y no funcionaron sin elevación en las pruebas; invocar `Get-CimInstance` desde un subproceso PowerShell generaría actividad de PowerShell auto-monitoreada.

### ADR-02. Tráfico SSH saliente

- **Decisión**: leer la tabla TCP con `GetExtendedTcpTable(TCP_TABLE_OWNER_PID_ALL)` para IPv4 e IPv6, incluir solo estados `SYN_SENT`/`ESTABLISHED`, resolver el nombre del proceso dueño y clasificar si:
  - el proceso dueño es un cliente SSH configurado (`ssh.exe`, `plink.exe`, …), o
  - el puerto remoto está en `puertosSsh` y el puerto local no es SSH (evita sesiones entrantes de un servidor SSH local) y el proceso no es `sshd.exe`.
- Se excluyen direcciones `0.0.0.0`/`::` y loopback por defecto (`incluirLoopback` lo permite).
- **Deduplicación**: clave `PID|local|puertoLocal|remoto|puertoRemoto`; las conexiones existentes al iniciar forman la línea base; al desaparecer una conexión se permite volver a alertar si reaparece.
- **Complemento**: el inicio de un proceso cliente SSH también genera alerta, cubriendo conexiones más breves que el intervalo de sondeo.

### ADR-03. Eventos 4104 de PowerShell

- **Decisión**: sondeo incremental con `EventLogReader` sobre `Microsoft-Windows-PowerShell/Operational` y `PowerShellCore/Operational`, con XPath `*[System[(EventID=4104) and (EventRecordID > último)]]`. Al iniciar se toma el máximo `EventRecordID` como línea base.
- **Motivo**: en pruebas reales `EventLogWatcher` se suscribía sin error pero no entregaba eventos con usuario estándar, mientras `EventLogReader` (EvtQuery) sí funciona con permisos de lectura. Además, el sondeo es determinista y usa el mismo `PeriodicTimer` que el resto.
- **Manejo de fragmentos**: los eventos 4104 pueden dividirse en varios registros con el mismo `ScriptBlockId`; el fragmento `MessageNumber == 1` alerta y los siguientes se registran como informativos.
- **Habilitación**: el 4104 depende de Script Block Logging del sistema; ver `scripts/activar-registro-4104.ps1` y el README. Si no está disponible, se registra un diagnóstico y el resto de sensores continúa.

### ADR-04. Registro y alertas

- **Decisión**: logs JSONL diarios + alertas en texto plano + `monitor.log`; notificaciones con `NotifyIcon` y sonido del sistema; agrupación por ventana configurable.
- **Escritura antes de notificar** para que una caída de la UI no pierda evidencia.
- **Retención**: borrado best-effort de `eventos-*` y `alertas-*` más antiguos que `diasRetencion` al iniciar; no se toca `monitor.log`.
- **Formato JSON**: `System.Text.Json` con enum como texto, omisión de nulos y escape relajado para UTF-8 legible; los saltos de línea de diagnósticos y alertas se colapsan.

## 6. Seguridad

### Modelo de amenazas y mitigaciones

| Amenaza | Impacto | Mitigación |
|---|---|---|
| Inyección de comandos a través de configuración | Ejecución arbitraria | El monitor no invoca shells ni interpreta nombres/argumentos; valida listas y rangos. No hay llamadas a `Process.Start` con datos de configuración salvo abrir la carpeta/archivo con `UseShellExecute` desde la UI. |
| Inyección en logs (saltos de línea, JSON inválido) | Falsificación de registros | Serialización JSON; las descripciones de alertas y diagnósticos colapsan saltos de línea; los textos se truncan. |
| Configuración maliciosa o corrupta | Denegación de servicio o vigilancia débil | Se normalizan rangos; puertos y listas vacías vuelven a valores seguros; JSON inválido se respalda y se restauran valores por defecto. |
| Ejecución con privilegios excesivos | Escalada si hay vulnerabilidad | Manifiesto `asInvoker`, sin UAC; no se necesita administrador. |
| Fuga de información sensible en logs | Exposición de secretos en líneas de comandos | Documentado; logs bajo el perfil del usuario; retención configurable; recomendación de proteger la carpeta. |
| Suplantación/alteración de logs | Pérdida de integridad de evidencia | Limitación conocida: JSONL local sin firma. Para producción, remitir a SIEM/WORM. |
| Saturación de notificaciones (flood) | Fatiga de alertas | Agrupación por ventana; los 4104 fragmentados no alertan más de una vez; alertas repetidas se registran pero se agrupan. |
| WMI/TCP no disponibles | Pérdida de visibilidad | Errores registrados y reintentados; PowerShell se alerta conservadoramente; la consola/UI muestra diagnósticos. |

### Correspondencia con NIST SP 800-53

| Control | Aplicación en MonitorSSH |
|---|---|
| AC-6 (mínimo privilegio) | `asInvoker`; solo lectura de procesos, tabla TCP y registros de eventos. |
| AU-2 / AU-3 (eventos auditados y contenido) | Se registran ejecución de PowerShell, clientes SSH y conexiones SSH salientes con fecha, equipo, categoría, origen, proceso, PID, línea de comandos/guion y dirección/puertos. |
| AU-9 (protección de información de auditoría) | Logs en el perfil del usuario, escritura append y retención; se documenta que no hay firma ni protección contra un atacante con control total. |
| AU-11 (retención) | `diasRetencion` configurable; limpieza al iniciar. |
| AU-12 (generación de registros) | Sensores integrados en un servicio único que registra todo evento detectado antes de notificar. |
| CM-2 / CM-6 (configuración) | `config.json` validado y normalizado; valores por defecto seguros (loopback excluido, alertar consolas en `false`). |
| SI-4 (monitoreo del sistema) | Es el propósito de la aplicación; cubre procesos, conexiones y eventos de Windows locales. |
| SI-11 (manejo de errores) | Excepciones de sensores capturadas, diagnósticos limitados y fallback de detección. |

**OWASP**: la aplicación no expone API web, por lo que OWASP API Security Top 10 no aplica directamente. Se aplican principios equivalentes: no hay ejecución de shell con entrada externa, se evita inyección de registros, se validan entradas de configuración y se gestiona el fallo seguro. OWASP ASVS L1 sería aplicable solo si en el futuro se añade un panel web/API, en cuyo caso se requerirían autenticación, autorización y transporte seguro.

## 7. Pruebas realizadas

- **Unitarias (xUnit, 42 pruebas)**:
  - `ClasificadorPowerShellTests`: `-File`, `-Command`, `-EncodedCommand`, consola interactiva, rutas `.ps1` con espacios, ISE, Base64 inválido.
  - `DetectorProcesosTests`: línea base, scripts, consolas, alerta conservadora, SSH, reaparición de PID, procesos ignorados.
  - `DetectorConexionesSshTests`: clasificación por proceso/puerto, loopback, entrantes, puertos personalizados, `SYN_SENT`, deduplicación y línea base.
  - `AnalizadorEventoPowerShellTests`: parseo XML 4104, fragmentos, evento ajeno, XML inválido.
  - `EscritorLogsTests`: JSONL, alertas en texto, diagnósticos, retención, creación de directorio.
  - `CargadorConfiguracionTests`: valores por defecto, normalización, JSON inválido con respaldo, rutas relativas, ida y vuelta.
  - `ProveedorConexionesTcpNativoTests`: lectura nativa de tabla TCP sin excepciones.
- **Integración** (`scripts/prueba-integracion.ps1`): monitor real + listener TCP local + script de PowerShell simple + script sospechoso que genera 4104 + conexión TCP al puerto SSH + `ssh.exe` real. Verifica logs JSONL, archivo de alertas y detección de todos los eventos. En la máquina de desarrollo (no administrador) detectó correctamente: proceso de script, evento 4104, proceso SSH, conexión SSH por proceso y conexión SSH por puerto.
- **Verificación de UI**: arranque del ejecutable WinForms, título de ventana, actualización de contadores/rejilla y captura del panel (`docs/captura-monitor.png`).

## 8. Operación, limitaciones y evolución

- **Configuración**: rutas y valores en el README; los cambios requieren reinicio.
- **Autoarranque**: acceso directo en `shell:startup` o tarea programada con `MonitorSSH.Cli.exe`.