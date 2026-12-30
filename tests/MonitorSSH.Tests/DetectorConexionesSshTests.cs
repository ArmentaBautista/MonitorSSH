using MonitorSSH.Core.Configuracion;
using MonitorSSH.Core.Deteccion;
using MonitorSSH.Core.Modelos;
using Xunit;

namespace MonitorSSH.Tests;

public class DetectorConexionesSshTests
{
    private sealed class ProveedorFalso : IProveedorConexionesTcp
    {
        public List<ConexionTcp> Conexiones { get; } = new();

        public IReadOnlyList<ConexionTcp> ObtenerConexiones() => Conexiones.ToList();
    }

    private static ConfiguracionMonitor Configuracion()
    {
        var configuracion = new ConfiguracionMonitor();
        configuracion.Normalizar();
        return configuracion;
    }

    private static ConexionTcp Conexion(
        string? proceso,
        int puertoRemoto,
        int idProceso = 1234,
        int puertoLocal = 50000,
        string direccionLocal = "192.168.1.20",
        string direccionRemota = "203.0.113.10",
        EstadoConexionTcp estado = EstadoConexionTcp.Established) =>
        new(direccionLocal, puertoLocal, direccionRemota, puertoRemoto, idProceso, proceso, estado);

    [Fact]
    public void ConexionSshPorProceso_SeDetectaYSeEvitaDuplicado()
    {
        var proveedor = new ProveedorFalso();
        var detector = new DetectorConexionesSsh(proveedor, Configuracion());

        Assert.Empty(detector.Escanear());

        proveedor.Conexiones.Add(Conexion("ssh.exe", 22, idProceso: 4321, puertoLocal: 51234));
        EventoMonitor evento = Assert.Single(detector.Escanear());

        Assert.Equal(CategoriaEvento.Ssh, evento.Categoria);
        Assert.Equal(OrigenEvento.ConexionTcp, evento.Origen);
        Assert.Equal(NivelEvento.Advertencia, evento.Nivel);
        Assert.True(evento.EsAlerta);
        Assert.Equal("Conexión SSH saliente detectada", evento.Titulo);
        Assert.Equal("ssh.exe", evento.Proceso);
        Assert.Equal(4321, evento.ProcesoId);
        Assert.Equal("203.0.113.10", evento.DireccionRemota);
        Assert.Equal(22, evento.PuertoRemoto);
        Assert.Equal(51234, evento.PuertoLocal);
        Assert.Equal("ESTABLISHED", evento.EstadoConexion);

        Assert.Empty(detector.Escanear());

        proveedor.Conexiones.Clear();
        Assert.Empty(detector.Escanear());
        proveedor.Conexiones.Add(Conexion("ssh.exe", 22, idProceso: 4321, puertoLocal: 51234));
        Assert.Single(detector.Escanear());
    }

    [Fact]
    public void ConexionPorPuertoSsh_SeDetectaAunqueElProcesoNoSeaClienteSsh()
    {
        var proveedor = new ProveedorFalso();
        var detector = new DetectorConexionesSsh(proveedor, Configuracion());
        detector.Escanear();

        proveedor.Conexiones.Add(Conexion("python.exe", 22));
        EventoMonitor evento = Assert.Single(detector.Escanear());

        Assert.True(evento.EsAlerta);
        Assert.Contains("puerto remoto SSH", evento.Descripcion);
    }

    [Fact]
    public void ClienteSshHaciaPuertoNoEstandar_SeDetectaPorProceso()
    {
        var proveedor = new ProveedorFalso();
        var detector = new DetectorConexionesSsh(proveedor, Configuracion());
        detector.Escanear();

        proveedor.Conexiones.Add(Conexion("ssh.exe", 443));
        EventoMonitor evento = Assert.Single(detector.Escanear());

        Assert.True(evento.EsAlerta);
        Assert.Contains("proceso cliente SSH", evento.Descripcion);
    }

    [Fact]
    public void PuertoNoSshYProcesoNormal_SeIgnora()
    {
        var proveedor = new ProveedorFalso();
        var detector = new DetectorConexionesSsh(proveedor, Configuracion());
        detector.Escanear();

        proveedor.Conexiones.Add(Conexion("chrome.exe", 443));
        Assert.Empty(detector.Escanear());
    }

    [Fact]
    public void Loopback_SeIgnoraPorDefecto()
    {
        var proveedor = new ProveedorFalso();
        var detector = new DetectorConexionesSsh(proveedor, Configuracion());
        detector.Escanear();

        proveedor.Conexiones.Add(Conexion("ssh.exe", 22, direccionLocal: "127.0.0.1", direccionRemota: "127.0.0.1"));
        Assert.Empty(detector.Escanear());
    }

    [Fact]
    public void Loopback_SeDetectaSiSeHabilitaEnLaConfiguracion()
    {
        var configuracion = Configuracion();
        configuracion.IncluirLoopback = true;
        var proveedor = new ProveedorFalso();
        var detector = new DetectorConexionesSsh(proveedor, configuracion);
        detector.Escanear();

        proveedor.Conexiones.Add(Conexion("ssh.exe", 22, direccionLocal: "127.0.0.1", direccionRemota: "127.0.0.1"));
        Assert.Single(detector.Escanear());
    }

    [Fact]
    public void ConexionEntranteDeServidorSsh_SeIgnora()
    {
        var proveedor = new ProveedorFalso();
        var detector = new DetectorConexionesSsh(proveedor, Configuracion());
        detector.Escanear();

        proveedor.Conexiones.Add(Conexion("sshd.exe", 55000, puertoLocal: 22, direccionRemota: "198.51.100.7"));
        Assert.Empty(detector.Escanear());

        proveedor.Conexiones.Add(Conexion("sshd.exe", 22, puertoLocal: 22, direccionRemota: "198.51.100.8"));
        Assert.Empty(detector.Escanear());
    }

    [Fact]
    public void PuertoLocalSshYRemotoSsh_NoSeClasificaPorPuerto()
    {
        var proveedor = new ProveedorFalso();
        var detector = new DetectorConexionesSsh(proveedor, Configuracion());
        detector.Escanear();

        proveedor.Conexiones.Add(Conexion("pwsh.exe", 22, puertoLocal: 22));
        Assert.Empty(detector.Escanear());
    }

    [Fact]
    public void PuertoSshPersonalizado_SeRespeta()
    {
        var configuracion = Configuracion();
        configuracion.PuertosSsh = [2200];
        configuracion.Normalizar();
        var proveedor = new ProveedorFalso();
        var detector = new DetectorConexionesSsh(proveedor, configuracion);
        detector.Escanear();

        proveedor.Conexiones.Add(Conexion("python.exe", 22));
        Assert.Empty(detector.Escanear());

        proveedor.Conexiones.Add(Conexion("python.exe", 2200, puertoLocal: 50001));
        Assert.Single(detector.Escanear());
    }

    [Fact]
    public void EstadoSynSent_SeDetectaYEstadoOtroSeIgnora()
    {
        var proveedor = new ProveedorFalso();
        var detector = new DetectorConexionesSsh(proveedor, Configuracion());
        detector.Escanear();

        proveedor.Conexiones.Add(Conexion("ssh.exe", 22, puertoLocal: 50002, estado: EstadoConexionTcp.Otro));
        Assert.Empty(detector.Escanear());

        proveedor.Conexiones.Add(Conexion("ssh.exe", 22, puertoLocal: 50003, estado: EstadoConexionTcp.SynSent));
        EventoMonitor evento = Assert.Single(detector.Escanear());
        Assert.Equal("SYN_SENT", evento.EstadoConexion);
    }

    [Fact]
    public void ConexionExistenteAlIniciar_EsLineaBase()
    {
        var proveedor = new ProveedorFalso();
        proveedor.Conexiones.Add(Conexion("ssh.exe", 22, puertoLocal: 50010));
        var detector = new DetectorConexionesSsh(proveedor, Configuracion());

        Assert.Empty(detector.Escanear());

        proveedor.Conexiones.Add(Conexion("ssh.exe", 22, puertoLocal: 50011));
        Assert.Single(detector.Escanear());
    }
}
