using System.Net;
using System.Text;
using MonitorSSH.Core.Configuracion;
using MonitorSSH.Core.Modelos;
using MonitorSSH.Core.Utilidades;

namespace MonitorSSH.Core.Deteccion;

/// <summary>
/// Detecta conexiones TCP salientes clasificadas como SSH por el proceso propietario
/// (ssh.exe, plink.exe, etc.) o por el puerto remoto configurado (22, 2222, ...).
/// </summary>
public sealed class DetectorConexionesSsh
{
    private readonly IProveedorConexionesTcp _proveedor;
    private readonly ConfiguracionMonitor _configuracion;
    private readonly HashSet<string> _clientesSsh;
    private readonly HashSet<int> _puertosSsh;
    private readonly HashSet<string> _vistas = new(StringComparer.Ordinal);
    private bool _inicializado;

    public DetectorConexionesSsh(IProveedorConexionesTcp proveedor, ConfiguracionMonitor configuracion)
    {
        _proveedor = proveedor;
        _configuracion = configuracion;
        _clientesSsh = TextoUtil.NormalizarNombresProcesos(configuracion.ClientesSsh, ConfiguracionMonitor.ClientesSshPorDefecto);
        _puertosSsh = (configuracion.PuertosSsh ?? []).Where(puerto => puerto is >= 1 and <= 65535).ToHashSet();
        if (_puertosSsh.Count == 0) _puertosSsh.UnionWith(ConfiguracionMonitor.PuertosSshPorDefecto);
    }

    /// <summary>
    /// Primera llamada: registra las conexiones existentes como línea base sin alertar.
    /// Llamadas posteriores: devuelve un evento por cada conexión SSH nueva.
    /// </summary>
    public IReadOnlyList<EventoMonitor> Escanear()
    {
        IReadOnlyList<ConexionTcp> conexiones = _proveedor.ObtenerConexiones();
        var actuales = new HashSet<string>(StringComparer.Ordinal);
        var eventos = new List<EventoMonitor>();

        foreach (ConexionTcp conexion in conexiones)
        {
            if (!EsSshSaliente(conexion, out bool porProceso)) continue;

            string clave = string.Join('|',
                conexion.ProcesoId.ToString(),
                conexion.DireccionLocal,
                conexion.PuertoLocal.ToString(),
                conexion.DireccionRemota,
                conexion.PuertoRemoto.ToString());
            actuales.Add(clave);

            if (!_inicializado) continue;
            if (_vistas.Add(clave)) eventos.Add(CrearEvento(conexion, porProceso));
        }

        if (!_inicializado)
        {
            _vistas.UnionWith(actuales);
            _inicializado = true;
            return eventos;
        }

        _vistas.IntersectWith(actuales);
        return eventos;
    }

    private bool EsSshSaliente(ConexionTcp conexion, out bool porProceso)
    {
        porProceso = false;
        if (conexion.Estado == EstadoConexionTcp.Otro) return false;
        if (conexion.PuertoRemoto <= 0 || string.IsNullOrWhiteSpace(conexion.DireccionRemota)) return false;
        if (!IPAddress.TryParse(conexion.DireccionRemota, out IPAddress? remota)) return false;
        if (EsDireccionNoSaliente(remota)) return false;
        if (!_configuracion.IncluirLoopback && EsLoopback(remota)) return false;

        string nombreProceso = TextoUtil.NormalizarNombreProceso(conexion.NombreProceso);
        bool esClienteSsh = nombreProceso.Length > 0 && _clientesSsh.Contains(nombreProceso);

        if (esClienteSsh)
        {
            porProceso = true;
            return true;
        }

        // Sesiones entrantes atendidas por un servidor SSH local: no son tráfico saliente.
        if (string.Equals(nombreProceso, "sshd.exe", StringComparison.OrdinalIgnoreCase)) return false;

        // Clasificación por puerto: evita marcar conexiones cuyo puerto local también es SSH
        // (típico de conexiones entrantes aceptadas en el puerto 22).
        if (!_puertosSsh.Contains(conexion.PuertoRemoto) || _puertosSsh.Contains(conexion.PuertoLocal)) return false;

        return true;
    }

    private static bool EsDireccionNoSaliente(IPAddress direccion) =>
        IPAddress.Any.Equals(direccion) || IPAddress.IPv6Any.Equals(direccion) || IPAddress.None.Equals(direccion);

    private static bool EsLoopback(IPAddress direccion)
    {
        if (IPAddress.IsLoopback(direccion)) return true;
        return direccion.IsIPv4MappedToIPv6 && IPAddress.IsLoopback(direccion.MapToIPv4());
    }

    private static EventoMonitor CrearEvento(ConexionTcp conexion, bool porProceso)
    {
        string estado = conexion.Estado == EstadoConexionTcp.SynSent ? "SYN_SENT" : "ESTABLISHED";
        string nombreProceso = string.IsNullOrWhiteSpace(conexion.NombreProceso) ? "desconocido" : conexion.NombreProceso;
        string criterio = porProceso ? "proceso cliente SSH" : "puerto remoto SSH";

        var descripcion = new StringBuilder();
        descripcion.Append($"Conexión saliente SSH detectada: {nombreProceso} (PID {conexion.ProcesoId}) ");
        descripcion.Append($"desde {conexion.DireccionLocal}:{conexion.PuertoLocal} hacia {conexion.DireccionRemota}:{conexion.PuertoRemoto}. ");
        descripcion.Append($"Estado: {estado}. Clasificada por {criterio}.");

        return new EventoMonitor
        {
            MarcaTiempo = DateTimeOffset.Now,
            Categoria = CategoriaEvento.Ssh,
            Origen = OrigenEvento.ConexionTcp,
            Nivel = NivelEvento.Advertencia,
            Titulo = "Conexión SSH saliente detectada",
            Descripcion = descripcion.ToString(),
            EsAlerta = true,
            Proceso = conexion.NombreProceso,
            ProcesoId = conexion.ProcesoId,
            DireccionLocal = conexion.DireccionLocal,
            PuertoLocal = conexion.PuertoLocal,
            DireccionRemota = conexion.DireccionRemota,
            PuertoRemoto = conexion.PuertoRemoto,
            EstadoConexion = estado
        };
    }
}
