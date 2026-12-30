using System.Diagnostics.Eventing.Reader;
using MonitorSSH.Core.Configuracion;
using MonitorSSH.Core.Modelos;

namespace MonitorSSH.Core.Deteccion;

/// <summary>
/// Lee los eventos 4104 (Script Block Logging) de los canales "Microsoft-Windows-PowerShell/Operational"
/// (Windows PowerShell 5.1) y "PowerShellCore/Operational" (PowerShell 7+) mediante consultas incrementales
/// por EventRecordID. Se usa sondeo con EventLogReader (EvtQuery) en lugar de suscripciones, porque la
/// consulta funciona con los permisos de lectura del usuario sin requerir privilegios de administrador.
/// </summary>
public sealed class DetectorEventosPowerShell : IDisposable
{
    private static readonly string[] Canales =
    [
        "Microsoft-Windows-PowerShell/Operational",
        "PowerShellCore/Operational"
    ];

    private readonly bool _usarRegistroEventos;
    private readonly Dictionary<string, long> _ultimoRecordId = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _canalesActivos = new();
    private readonly List<string> _errores = new();
    private bool _activo;

    public bool Activo => _activo;
    public string Estado { get; private set; } = "Iniciando…";
    public string? MensajeError { get; private set; }

    /// <summary>Se invoca cuando falla la lectura de un canal o el procesamiento de un registro.</summary>
    public event Action<string>? Error;

    public DetectorEventosPowerShell(ConfiguracionMonitor configuracion)
    {
        _usarRegistroEventos = configuracion.UsarRegistroEventosPowerShell;
    }

    /// <summary>
    /// Comprueba el acceso a los canales y toma como línea base el último EventRecordID existente,
    /// de modo que al iniciar no se alerten scripts ejecutados antes de arrancar el monitor.
    /// </summary>
    public bool Iniciar()
    {
        if (!_usarRegistroEventos)
        {
            Estado = "Desactivado por configuración";
            _activo = false;
            return false;
        }

        _canalesActivos.Clear();
        _errores.Clear();
        _ultimoRecordId.Clear();

        foreach (string canal in Canales)
        {
            try
            {
                _ultimoRecordId[canal] = ObtenerUltimoRecordId(canal);
                _canalesActivos.Add(canal);
            }
            catch (Exception ex)
            {
                _errores.Add($"{canal}: {ex.Message}");
            }
        }

        if (_canalesActivos.Count > 0)
        {
            _activo = true;
            string nombres = string.Join(", ", _canalesActivos.Select(NombreCanal));
            MensajeError = _errores.Count > 0 ? string.Join("; ", _errores) : null;
            Estado = _canalesActivos.Count == Canales.Length
                ? $"Activo (4104: {nombres})"
                : $"Activo parcial (4104: {nombres})";
            return true;
        }

        _activo = false;
        MensajeError = _errores.Count > 0 ? string.Join("; ", _errores) : "canales no disponibles";
        Estado = $"No disponible: {MensajeError}";
        return false;
    }

    /// <summary>Devuelve los eventos 4104 nuevos desde el último escaneo, en orden cronológico.</summary>
    public IReadOnlyList<EventoMonitor> Escanear()
    {
        if (!_usarRegistroEventos || !_activo) return [];

        var detectados = new List<(long Id, EventoMonitor Evento)>();

        foreach (string canal in _canalesActivos)
        {
            try
            {
                long ultimo = _ultimoRecordId.TryGetValue(canal, out long actual) ? actual : 0;
                string xpath = $"*[System[(EventID=4104) and (EventRecordID > {ultimo})]]";
                var consulta = new EventLogQuery(canal, PathType.LogName, xpath);

                var registros = new List<EventRecord>();
                using (var lector = new EventLogReader(consulta))
                {
                    for (EventRecord? registro = lector.ReadEvent(); registro is not null; registro = lector.ReadEvent())
                        registros.Add(registro);
                }

                registros.Sort((a, b) => (a.RecordId ?? 0).CompareTo(b.RecordId ?? 0));
                foreach (EventRecord registro in registros)
                {
                    long id = registro.RecordId ?? 0;
                    try
                    {
                        if (id > ultimo)
                        {
                            string xml = registro.ToXml();
                            if (AnalizadorEventoPowerShell.TryParse(xml, out EventoMonitor? evento) && evento is not null)
                                detectados.Add((id, evento));
                        }
                    }
                    catch (Exception ex)
                    {
                        Error?.Invoke($"Error procesando un evento 4104 del canal '{canal}': {ex.Message}");
                    }
                    finally
                    {
                        registro.Dispose();
                    }

                    if (id > ultimo) ultimo = id;
                }

                _ultimoRecordId[canal] = ultimo;
            }
            catch (Exception ex)
            {
                Error?.Invoke($"No se pudieron leer eventos 4104 del canal '{canal}': {ex.Message}");
            }
        }

        return detectados
            .OrderBy(detalle => detalle.Id)
            .Select(detalle => detalle.Evento)
            .ToList();
    }

    private static long ObtenerUltimoRecordId(string canal)
    {
        var consulta = new EventLogQuery(canal, PathType.LogName, "*[System[EventID=4104]]");
        using var lector = new EventLogReader(consulta);
        long maximo = 0;
        for (EventRecord? registro = lector.ReadEvent(); registro is not null; registro = lector.ReadEvent())
        {
            try
            {
                long id = registro.RecordId ?? 0;
                if (id > maximo) maximo = id;
            }
            finally
            {
                registro.Dispose();
            }
        }
        return maximo;
    }

    private static string NombreCanal(string canal) =>
        canal.StartsWith("Microsoft-Windows-PowerShell", StringComparison.OrdinalIgnoreCase)
            ? "Windows PowerShell 5.1"
            : "PowerShell 7+";

    public void Dispose()
    {
        _activo = false;
    }
}
