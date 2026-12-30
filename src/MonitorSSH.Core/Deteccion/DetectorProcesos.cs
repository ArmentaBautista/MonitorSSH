using System.Text;
using MonitorSSH.Core.Configuracion;
using MonitorSSH.Core.Modelos;
using MonitorSSH.Core.Utilidades;

namespace MonitorSSH.Core.Deteccion;

/// <summary>Detecta la aparición de procesos de PowerShell y de clientes SSH.</summary>
public sealed class DetectorProcesos
{
    private const int MaximoLineaComandos = 8000;

    private readonly IProveedorProcesos _proveedor;
    private readonly ConfiguracionMonitor _configuracion;
    private readonly HashSet<string> _nombresPowerShell;
    private readonly HashSet<string> _nombresSsh;
    private readonly HashSet<string> _nombresVigilados;
    private readonly HashSet<int> _vistos = new();
    private bool _inicializado;

    public DetectorProcesos(IProveedorProcesos proveedor, ConfiguracionMonitor configuracion)
    {
        _proveedor = proveedor;
        _configuracion = configuracion;
        _nombresPowerShell = TextoUtil.NormalizarNombresProcesos(configuracion.ProcesosPowerShell, ConfiguracionMonitor.ProcesosPowerShellPorDefecto);
        _nombresSsh = TextoUtil.NormalizarNombresProcesos(configuracion.ClientesSsh, ConfiguracionMonitor.ClientesSshPorDefecto);
        _nombresVigilados = new HashSet<string>(_nombresPowerShell, StringComparer.OrdinalIgnoreCase);
        _nombresVigilados.UnionWith(_nombresSsh);
    }

    /// <summary>
    /// Primera llamada: toma la línea base de procesos existentes sin generar eventos.
    /// Llamadas posteriores: devuelve un evento por cada proceso nuevo detectado.
    /// </summary>
    public IReadOnlyList<EventoMonitor> Escanear()
    {
        IReadOnlyList<ProcesoInfo> procesos = _proveedor.ObtenerProcesos(_nombresVigilados);
        var eventos = new List<EventoMonitor>();

        if (!_inicializado)
        {
            foreach (ProcesoInfo proceso in procesos) _vistos.Add(proceso.Id);
            _inicializado = true;
            return eventos;
        }

        var actuales = new HashSet<int>();
        foreach (ProcesoInfo proceso in procesos) actuales.Add(proceso.Id);
        _vistos.IntersectWith(actuales);

        foreach (ProcesoInfo proceso in procesos.OrderBy(p => p.Id))
        {
            if (!_vistos.Add(proceso.Id)) continue;
            EventoMonitor? evento = Clasificar(proceso);
            if (evento is not null) eventos.Add(evento);
        }

        return eventos;
    }

    private EventoMonitor? Clasificar(ProcesoInfo proceso)
    {
        string nombre = TextoUtil.NormalizarNombreProceso(proceso.Nombre);
        if (_nombresPowerShell.Contains(nombre)) return CrearEventoPowerShell(proceso);
        if (_nombresSsh.Contains(nombre)) return CrearEventoSsh(proceso);
        return null;
    }

    private EventoMonitor CrearEventoPowerShell(ProcesoInfo proceso)
    {
        string? linea = TextoUtil.Recortar(proceso.LineaComandos, MaximoLineaComandos);
        bool sinLinea = string.IsNullOrWhiteSpace(linea);
        string nombre = TextoUtil.NormalizarNombreProceso(proceso.Nombre);
        bool esIse = string.Equals(nombre, "powershell_ise.exe", StringComparison.OrdinalIgnoreCase);

        AnalisisPowerShell analisis = ClasificadorPowerShell.Analizar(linea, nombre);
        bool esGuion = sinLinea || esIse || analisis.EsEjecucionDeGuion;
        bool esAlerta = esGuion || _configuracion.AlertarConsolasPowerShell;

        string titulo;
        if (esGuion)
        {
            if (sinLinea) titulo = "Proceso de PowerShell detectado (sin línea de comandos)";
            else if (esIse) titulo = "PowerShell ISE ejecutado";
            else titulo = "Script de PowerShell ejecutado";
        }
        else
        {
            titulo = "Consola interactiva de PowerShell iniciada";
        }

        var descripcion = new StringBuilder();
        descripcion.Append($"Proceso {proceso.Nombre} (PID {proceso.Id}");
        if (proceso.IdPadre is int idPadre) descripcion.Append($", PID padre {idPadre}");
        descripcion.Append(").");

        if (sinLinea)
        {
            descripcion.Append(" No se pudo obtener la línea de comandos; el proceso se clasifica como ejecución de PowerShell por seguridad.");
        }
        else
        {
            descripcion.Append(" Línea de comandos: ").Append(TextoUtil.Resumen(linea, 400));
        }

        if (!string.IsNullOrWhiteSpace(analisis.ComandoDecodificado))
            descripcion.Append(" Comando decodificado: ").Append(TextoUtil.Resumen(analisis.ComandoDecodificado, 400));
        if (!string.IsNullOrWhiteSpace(analisis.RutaGuion))
            descripcion.Append(" Script: ").Append(analisis.RutaGuion);

        return new EventoMonitor
        {
            MarcaTiempo = DateTimeOffset.Now,
            Categoria = CategoriaEvento.PowerShell,
            Origen = OrigenEvento.Proceso,
            Nivel = esAlerta ? NivelEvento.Advertencia : NivelEvento.Informacion,
            Titulo = titulo,
            Descripcion = descripcion.ToString(),
            EsAlerta = esAlerta,
            Proceso = proceso.Nombre,
            ProcesoId = proceso.Id,
            ProcesoPadreId = proceso.IdPadre,
            LineaComandos = linea,
            RutaGuion = analisis.RutaGuion,
            Guion = analisis.ComandoDecodificado
        };
    }

    private static EventoMonitor CrearEventoSsh(ProcesoInfo proceso)
    {
        string? linea = TextoUtil.Recortar(proceso.LineaComandos, MaximoLineaComandos);
        var descripcion = new StringBuilder();
        descripcion.Append($"Cliente SSH ejecutado: {proceso.Nombre} (PID {proceso.Id}");
        if (proceso.IdPadre is int idPadre) descripcion.Append($", PID padre {idPadre}");
        descripcion.Append(").");
        descripcion.Append(string.IsNullOrWhiteSpace(linea)
            ? " No se pudo obtener la línea de comandos."
            : $" Línea de comandos: {TextoUtil.Resumen(linea, 400)}");

        return new EventoMonitor
        {
            MarcaTiempo = DateTimeOffset.Now,
            Categoria = CategoriaEvento.Ssh,
            Origen = OrigenEvento.Proceso,
            Nivel = NivelEvento.Advertencia,
            Titulo = "Cliente SSH ejecutado",
            Descripcion = descripcion.ToString(),
            EsAlerta = true,
            Proceso = proceso.Nombre,
            ProcesoId = proceso.Id,
            ProcesoPadreId = proceso.IdPadre,
            LineaComandos = linea
        };
    }
}
