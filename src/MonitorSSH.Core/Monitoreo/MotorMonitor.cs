using MonitorSSH.Core.Configuracion;
using MonitorSSH.Core.Modelos;
using MonitorSSH.Core.Registro;

namespace MonitorSSH.Core.Monitoreo;

/// <summary>
/// Fachada que une el servicio de detección con el registro en disco.
/// Cada evento se escribe primero en el log y luego se notifica a la interfaz o consola.
/// </summary>
public sealed class MotorMonitor : IDisposable
{
    private readonly EscritorLogs _logs;
    private readonly ServicioMonitor _servicio;
    private bool _iniciado;

    public ConfiguracionMonitor Configuracion { get; }
    public EscritorLogs Logs => _logs;
    public ServicioMonitor Servicio => _servicio;
    public string EstadoRegistroEventos => _servicio.EstadoRegistroEventos;
    public bool Pausado => _servicio.Pausado;

    public event Action<EventoMonitor>? EventoProcesado;
    public event Action<MensajeDiagnostico>? Diagnostico;
    public event Action<string>? EstadoRegistroEventosCambiado;

    public MotorMonitor(ConfiguracionMonitor configuracion)
    {
        Configuracion = configuracion;
        _logs = new EscritorLogs(configuracion.DirectorioLogs, configuracion.DiasRetencion);
        _servicio = new ServicioMonitor(configuracion);
        _servicio.EventoDetectado += AlDetectarEvento;
        _servicio.Diagnostico += AlRecibirDiagnostico;
        _servicio.EstadoRegistroEventosCambiado += AlCambiarEstadoRegistroEventos;
    }

    public void Iniciar()
    {
        if (_iniciado) return;
        _iniciado = true;
        try
        {
            _logs.LimpiarAntiguos();
        }
        catch (Exception ex)
        {
            EscribirDiagnosticoSeguro($"No se pudo aplicar la retención de logs: {ex.Message}", esError: true);
        }

        EscribirDiagnosticoSeguro(
            $"MonitorSSH iniciado. Equipo={Environment.MachineName}; Usuario={Environment.UserName}; PID={Environment.ProcessId}; Logs={_logs.Directorio}",
            esError: false);
        _servicio.Iniciar();
    }

    public async Task DetenerAsync()
    {
        if (!_iniciado) return;
        _iniciado = false;
        await _servicio.DetenerAsync().ConfigureAwait(false);
        EscribirDiagnosticoSeguro("MonitorSSH detenido.", esError: false);
    }

    public void Pausar()
    {
        if (_servicio.Pausado) return;
        _servicio.Pausado = true;
        EscribirDiagnosticoSeguro("Monitoreo pausado por el usuario.", esError: false);
    }

    public void Reanudar()
    {
        if (!_servicio.Pausado) return;
        _servicio.Pausado = false;
        EscribirDiagnosticoSeguro("Monitoreo reanudado por el usuario.", esError: false);
    }

    public void RegistrarDiagnostico(string mensaje, bool esError = false) => EscribirDiagnosticoSeguro(mensaje, esError);

    private void AlDetectarEvento(EventoMonitor evento)
    {
        try
        {
            _logs.EscribirEvento(evento);
        }
        catch (Exception ex)
        {
            EscribirDiagnosticoSeguro($"No se pudo escribir un evento en el log: {ex.Message}", esError: true);
        }

        try
        {
            EventoProcesado?.Invoke(evento);
        }
        catch (Exception ex)
        {
            EscribirDiagnosticoSeguro($"Error notificando un evento a la interfaz: {ex.Message}", esError: true);
        }
    }

    private void AlRecibirDiagnostico(MensajeDiagnostico mensaje) =>
        EscribirDiagnosticoSeguro(mensaje.Mensaje, mensaje.Nivel == NivelDiagnostico.Error);

    private void AlCambiarEstadoRegistroEventos(string estado)
    {
        try
        {
            EstadoRegistroEventosCambiado?.Invoke(estado);
        }
        catch
        {
            // La interfaz no debe afectar al monitor.
        }
    }

    private void EscribirDiagnosticoSeguro(string mensaje, bool esError)
    {
        try
        {
            _logs.EscribirDiagnostico(esError ? "ERROR" : "INFO", mensaje);
        }
        catch
        {
            // Si tampoco se puede escribir el diagnóstico, se continúa monitoreando.
        }

        try
        {
            Diagnostico?.Invoke(new MensajeDiagnostico(
                DateTimeOffset.Now,
                esError ? NivelDiagnostico.Error : NivelDiagnostico.Informacion,
                mensaje));
        }
        catch
        {
            // El consumidor de diagnósticos no debe afectar al monitor.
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
            // Liberación best-effort.
        }
        _servicio.Dispose();
    }
}
