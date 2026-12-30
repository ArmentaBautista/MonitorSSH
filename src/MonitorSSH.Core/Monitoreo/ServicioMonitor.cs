using MonitorSSH.Core.Configuracion;
using MonitorSSH.Core.Deteccion;
using MonitorSSH.Core.Modelos;

namespace MonitorSSH.Core.Monitoreo;

/// <summary>
/// Orquesta los sensores de procesos, conexiones TCP y eventos 4104 de PowerShell.
/// Expone los eventos detectados y los mensajes de diagnóstico.
/// </summary>
public sealed class ServicioMonitor : IDisposable
{
    private readonly ConfiguracionMonitor _configuracion;
    private readonly object _candado = new();
    private readonly object _candadoErrores = new();
    private readonly Dictionary<string, (DateTimeOffset Momento, string Mensaje)> _ultimosErrores = new(StringComparer.Ordinal);
    private readonly HashSet<string> _componentesConError = new(StringComparer.Ordinal);

    private CancellationTokenSource? _cts;
    private Task? _tareaProcesos;
    private Task? _tareaConexiones;
    private Task? _tareaEventos;
    private DetectorEventosPowerShell? _detectorEventos;
    private volatile bool _activo;
    private volatile bool _pausado;
    private string _estadoRegistroEventos = "Iniciando…";

    public event Action<EventoMonitor>? EventoDetectado;
    public event Action<MensajeDiagnostico>? Diagnostico;
    public event Action<string>? EstadoRegistroEventosCambiado;

    public bool Activo => _activo;
    public bool Pausado { get => _pausado; set => _pausado = value; }
    public string EstadoRegistroEventos => _estadoRegistroEventos;

    public ServicioMonitor(ConfiguracionMonitor configuracion)
    {
        _configuracion = configuracion;
    }

    public void Iniciar()
    {
        lock (_candado)
        {
            if (_activo) return;

            _cts = new CancellationTokenSource();
            var detectorProcesos = new DetectorProcesos(new ProveedorProcesosWmi(), _configuracion);
            var detectorConexiones = new DetectorConexionesSsh(new ProveedorConexionesTcpNativo(), _configuracion);

            // Línea base: lo que ya estaba en ejecución/conectado al iniciar no genera alertas.
            try { detectorProcesos.Escanear(); }
            catch (Exception ex) { ReportarError("Detección de procesos", ex); }
            try { detectorConexiones.Escanear(); }
            catch (Exception ex) { ReportarError("Detección de conexiones TCP", ex); }

            _activo = true;
            try
            {
                DetectorEventosPowerShell? detectorEventos = ConfigurarRegistroEventos();
                CancellationToken token = _cts.Token;
                _tareaProcesos = Task.Run(() => BucleEscaneoAsync(
                    "Detección de procesos", detectorProcesos.Escanear, token, procesarEnPausa: false));
                _tareaConexiones = Task.Run(() => BucleEscaneoAsync(
                    "Detección de conexiones TCP", detectorConexiones.Escanear, token, procesarEnPausa: false));
                if (detectorEventos is not null && detectorEventos.Activo)
                {
                    _tareaEventos = Task.Run(() => BucleEscaneoAsync(
                        "Lectura de eventos 4104 de PowerShell", detectorEventos.Escanear, token, procesarEnPausa: true));
                }
            }
            catch
            {
                _activo = false;
                _cts.Dispose();
                _cts = null;
                throw;
            }
        }
    }

    public async Task DetenerAsync()
    {
        CancellationTokenSource? cts;
        Task? tareaProcesos;
        Task? tareaConexiones;
        Task? tareaEventos;

        lock (_candado)
        {
            if (!_activo && _cts is null) return;
            _activo = false;
            cts = _cts;
            _cts = null;
            tareaProcesos = _tareaProcesos;
            _tareaProcesos = null;
            tareaConexiones = _tareaConexiones;
            _tareaConexiones = null;
            tareaEventos = _tareaEventos;
            _tareaEventos = null;
            _detectorEventos?.Dispose();
            _detectorEventos = null;
        }

        cts?.Cancel();
        try
        {
            var tareas = new List<Task>();
            if (tareaProcesos is not null) tareas.Add(tareaProcesos);
            if (tareaConexiones is not null) tareas.Add(tareaConexiones);
            if (tareaEventos is not null) tareas.Add(tareaEventos);
            if (tareas.Count > 0) await Task.WhenAll(tareas).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Detención esperada.
        }
        finally
        {
            cts?.Dispose();
        }

        ActualizarEstadoRegistroEventos("Detenido");
    }

    private DetectorEventosPowerShell? ConfigurarRegistroEventos()
    {
        if (!_configuracion.UsarRegistroEventosPowerShell)
        {
            ActualizarEstadoRegistroEventos("Desactivado por configuración");
            return null;
        }

        var detector = new DetectorEventosPowerShell(_configuracion);
        detector.Error += mensaje => ReportarDiagnostico(mensaje, esError: true);
        _detectorEventos = detector;

        bool iniciado = detector.Iniciar();
        ActualizarEstadoRegistroEventos(detector.Estado);
        if (!iniciado)
        {
            ReportarDiagnostico(
                $"No se pudo activar la lectura de eventos 4104 de PowerShell: {detector.MensajeError ?? "motivo desconocido"}. Se continuará detectando procesos de PowerShell mediante sondeo.",
                esError: true);
        }
        else if (!string.IsNullOrWhiteSpace(detector.MensajeError))
        {
            ReportarDiagnostico(
                $"Lectura parcial de eventos 4104 de PowerShell: {detector.MensajeError}",
                esError: true);
        }

        return iniciado ? detector : null;
    }

    private async Task BucleEscaneoAsync(
        string componente,
        Func<IReadOnlyList<EventoMonitor>> escanear,
        CancellationToken token,
        bool procesarEnPausa)
    {
        using var temporizador = new PeriodicTimer(TimeSpan.FromMilliseconds(_configuracion.IntervaloEscaneoMs));
        try
        {
            while (await temporizador.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                if (_pausado && !procesarEnPausa) continue;
                try
                {
                    IReadOnlyList<EventoMonitor> eventos = escanear();
                    MarcarExito(componente);
                    // Los eventos 4104 se consumen durante la pausa para no acumular un backlog,
                    // pero no se notifican hasta que el usuario reanude el monitoreo.
                    if (_pausado) continue;
                    foreach (EventoMonitor evento in eventos) EmitirEvento(evento);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    ReportarError(componente, ex);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Detención esperada.
        }
    }

    private void EmitirEvento(EventoMonitor evento)
    {
        try
        {
            EventoDetectado?.Invoke(evento);
        }
        catch (Exception ex)
        {
            ReportarError("Notificación de eventos", ex);
        }
    }

    private void ReportarError(string componente, Exception ex)
    {
        string mensaje = ex.Message;
        bool emitir;
        lock (_candadoErrores)
        {
            emitir = !_ultimosErrores.TryGetValue(componente, out var ultimo) ||
                     !string.Equals(ultimo.Mensaje, mensaje, StringComparison.Ordinal) ||
                     DateTimeOffset.Now - ultimo.Momento > TimeSpan.FromSeconds(60);
            if (emitir) _ultimosErrores[componente] = (DateTimeOffset.Now, mensaje);
            _componentesConError.Add(componente);
        }

        if (emitir) ReportarDiagnostico($"Error en {componente}: {mensaje}", esError: true);
    }

    private void MarcarExito(string componente)
    {
        bool recuperado;
        lock (_candadoErrores)
        {
            recuperado = _componentesConError.Remove(componente);
        }

        if (recuperado) ReportarDiagnostico($"{componente}: operación recuperada.", esError: false);
    }

    private void ReportarDiagnostico(string mensaje, bool esError)
    {
        try
        {
            Diagnostico?.Invoke(new MensajeDiagnostico(
                DateTimeOffset.Now,
                esError ? NivelDiagnostico.Error : NivelDiagnostico.Informacion,
                mensaje));
        }
        catch
        {
            // Un fallo del consumidor de diagnósticos no debe detener los sensores.
        }
    }

    private void ActualizarEstadoRegistroEventos(string estado)
    {
        _estadoRegistroEventos = estado;
        try
        {
            EstadoRegistroEventosCambiado?.Invoke(estado);
        }
        catch
        {
            // El consumidor de estado no debe afectar al monitor.
        }
    }

    public void Dispose()
    {
        try
        {
            DetenerAsync().GetAwaiter().GetResult();
        }
        catch
        {
            // La liberación de recursos no debe lanzar excepciones.
        }
    }
}
