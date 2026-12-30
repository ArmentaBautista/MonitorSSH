using System.Diagnostics;
using System.Management;
using MonitorSSH.Core.Utilidades;

namespace MonitorSSH.Core.Deteccion;

/// <summary>
/// Enumera los procesos vigilados con System.Diagnostics (rápido y sin privilegios) y consulta
/// WMI (Win32_Process) únicamente para los PID nuevos, almacenando en caché su línea de comandos
/// y PID padre. Así se evita saturar WMI con consultas periódicas por todos los procesos.
/// Si WMI no está disponible se devuelven igualmente los procesos para no perder la detección
/// basada en el nombre del ejecutable (se aplica una espera de reintento de 30 segundos).
/// </summary>
public sealed class ProveedorProcesosWmi : IProveedorProcesos
{
    private readonly Dictionary<int, DatosWmi> _cache = new();
    private DateTimeOffset _reintentarWmiDespuesDe = DateTimeOffset.MinValue;

    public IReadOnlyList<ProcesoInfo> ObtenerProcesos(IReadOnlyCollection<string> nombresProceso)
    {
        var nombres = nombresProceso
            .Select(TextoUtil.NormalizarNombreProceso)
            .Where(nombre => nombre.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (nombres.Count == 0) return [];

        var encontrados = new Dictionary<int, string>();
        foreach (string nombre in nombres)
        {
            string sinExtension = Path.GetFileNameWithoutExtension(nombre);
            Process[] procesos;
            try
            {
                procesos = Process.GetProcessesByName(sinExtension);
            }
            catch
            {
                continue;
            }

            foreach (Process proceso in procesos)
            {
                try
                {
                    encontrados[proceso.Id] = proceso.ProcessName + ".exe";
                }
                catch
                {
                    // El proceso pudo terminar entre la enumeración y la lectura.
                }
                finally
                {
                    proceso.Dispose();
                }
            }
        }

        foreach (int pid in _cache.Keys.Where(pid => !encontrados.ContainsKey(pid)).ToList())
            _cache.Remove(pid);

        if (DateTimeOffset.Now >= _reintentarWmiDespuesDe)
        {
            List<int> nuevos = encontrados.Keys.Where(pid => !_cache.ContainsKey(pid)).ToList();
            if (nuevos.Count > 0) ConsultarWmi(nuevos);
        }

        var resultado = new List<ProcesoInfo>(encontrados.Count);
        foreach ((int pid, string nombreDiagnostico) in encontrados)
        {
            if (_cache.TryGetValue(pid, out DatosWmi? datos))
                resultado.Add(new ProcesoInfo(pid, datos.IdPadre, datos.Nombre ?? nombreDiagnostico, datos.LineaComandos));
            else
                resultado.Add(new ProcesoInfo(pid, null, nombreDiagnostico, null));
        }
        return resultado;
    }

    private void ConsultarWmi(IReadOnlyList<int> pids)
    {
        try
        {
            string filtro = string.Join(" OR ", pids.Select(pid => $"ProcessId = {pid}"));
            string consulta = $"SELECT ProcessId, ParentProcessId, Name, CommandLine FROM Win32_Process WHERE {filtro}";

            using var buscador = new ManagementObjectSearcher(consulta);
            buscador.Options.Timeout = TimeSpan.FromSeconds(3);
            using ManagementObjectCollection resultados = buscador.Get();

            var datos = new Dictionary<int, DatosWmi>();
            foreach (ManagementObject objeto in resultados)
            {
                using (objeto)
                {
                    try
                    {
                        int pid = Convert.ToInt32(objeto["ProcessId"]);
                        int? idPadre = objeto["ParentProcessId"] is { } padre ? Convert.ToInt32(padre) : null;
                        string? nombre = objeto["Name"] as string;
                        string? linea = objeto["CommandLine"] as string;
                        datos[pid] = new DatosWmi(idPadre, linea, nombre);
                    }
                    catch
                    {
                        // Fila WMI incompleta: se conserva la información del proceso obtenida por System.Diagnostics.
                    }
                }
            }

            foreach (int pid in pids)
                _cache[pid] = datos.TryGetValue(pid, out DatosWmi? encontrado)
                    ? encontrado
                    : new DatosWmi(null, null, null);
        }
        catch
        {
            // WMI no disponible o acceso denegado: se continúa con enumeración local y se reintenta más tarde.
            _reintentarWmiDespuesDe = DateTimeOffset.Now.AddSeconds(30);
        }
    }

    private sealed record DatosWmi(int? IdPadre, string? LineaComandos, string? Nombre);
}
