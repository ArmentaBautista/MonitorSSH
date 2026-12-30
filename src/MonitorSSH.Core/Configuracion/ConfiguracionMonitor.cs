using MonitorSSH.Core.Utilidades;

namespace MonitorSSH.Core.Configuracion;

/// <summary>Configuración persistente del monitor (config.json).</summary>
public sealed class ConfiguracionMonitor
{
    public const int IntervaloPorDefectoMs = 500;
    public const int IntervaloMinimoMs = 200;
    public const int IntervaloMaximoMs = 60000;
    public const int DiasRetencionMaximos = 3650;
    public const int SegundosNotificacionMaximos = 3600;

    public static readonly int[] PuertosSshPorDefecto = [22, 2222];
    public static readonly string[] ClientesSshPorDefecto = ["ssh.exe", "plink.exe", "putty.exe", "winscp.exe", "scp.exe", "sftp.exe"];
    public static readonly string[] ProcesosPowerShellPorDefecto = ["powershell.exe", "pwsh.exe", "powershell_ise.exe"];

    public static string DirectorioLogsPorDefecto =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MonitorSSH", "logs");

    public string DirectorioLogs { get; set; } = DirectorioLogsPorDefecto;

    /// <summary>Intervalo de sondeo de procesos y conexiones TCP, en milisegundos.</summary>
    public int IntervaloEscaneoMs { get; set; } = IntervaloPorDefectoMs;

    /// <summary>Puertos remotos considerados SSH cuando el proceso no es un cliente SSH conocido.</summary>
    public int[] PuertosSsh { get; set; } = [22, 2222];

    /// <summary>Nombres de proceso de clientes SSH.</summary>
    public string[] ClientesSsh { get; set; } = ["ssh.exe", "plink.exe", "putty.exe", "winscp.exe", "scp.exe", "sftp.exe"];

    /// <summary>Nombres de proceso de PowerShell que se vigilan.</summary>
    public string[] ProcesosPowerShell { get; set; } = ["powershell.exe", "pwsh.exe", "powershell_ise.exe"];

    /// <summary>Si es true, una consola interactiva de PowerShell también genera alerta.</summary>
    public bool AlertarConsolasPowerShell { get; set; }

    /// <summary>Si es true, se escucha el registro de eventos de PowerShell (evento 4104).</summary>
    public bool UsarRegistroEventosPowerShell { get; set; } = true;

    /// <summary>Si es false (valor seguro), las conexiones a loopback no se consideran tráfico saliente.</summary>
    public bool IncluirLoopback { get; set; }

    public int DiasRetencion { get; set; } = 30;

    public bool NotificacionesEscritorio { get; set; } = true;

    public bool SonidoAlertas { get; set; } = true;

    /// <summary>Ventana mínima, en segundos, entre notificaciones de escritorio no agrupadas.</summary>
    public int SegundosEntreNotificaciones { get; set; } = 5;

    /// <summary>Valida y normaliza los valores para evitar configuraciones inseguras o inválidas.</summary>
    public void Normalizar()
    {
        if (string.IsNullOrWhiteSpace(DirectorioLogs)) DirectorioLogs = DirectorioLogsPorDefecto;
        DirectorioLogs = Environment.ExpandEnvironmentVariables(DirectorioLogs.Trim());

        IntervaloEscaneoMs = Math.Clamp(IntervaloEscaneoMs, IntervaloMinimoMs, IntervaloMaximoMs);
        DiasRetencion = Math.Clamp(DiasRetencion, 1, DiasRetencionMaximos);
        SegundosEntreNotificaciones = Math.Clamp(SegundosEntreNotificaciones, 0, SegundosNotificacionMaximos);

        PuertosSsh = (PuertosSsh ?? [])
            .Where(puerto => puerto is >= 1 and <= 65535)
            .Distinct()
            .OrderBy(puerto => puerto)
            .ToArray();
        if (PuertosSsh.Length == 0) PuertosSsh = [.. PuertosSshPorDefecto];

        ClientesSsh = TextoUtil.NormalizarNombresProcesos(ClientesSsh, ClientesSshPorDefecto)
            .OrderBy(nombre => nombre, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        ProcesosPowerShell = TextoUtil.NormalizarNombresProcesos(ProcesosPowerShell, ProcesosPowerShellPorDefecto)
            .OrderBy(nombre => nombre, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
