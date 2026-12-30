using MonitorSSH.Core.Configuracion;
using MonitorSSH.Core.Deteccion;
using MonitorSSH.Core.Modelos;
using Xunit;

namespace MonitorSSH.Tests;

public class DetectorProcesosTests
{
    private sealed class ProveedorFalso : IProveedorProcesos
    {
        public List<ProcesoInfo> Procesos { get; } = new();

        public IReadOnlyList<ProcesoInfo> ObtenerProcesos(IReadOnlyCollection<string> nombresProceso) =>
            Procesos.Where(proceso => nombresProceso.Contains(proceso.Nombre, StringComparer.OrdinalIgnoreCase)).ToList();
    }

    private static ConfiguracionMonitor Configuracion()
    {
        var configuracion = new ConfiguracionMonitor();
        configuracion.Normalizar();
        return configuracion;
    }

    [Fact]
    public void PrimeraLlamada_EsLineaBase_SinEventos()
    {
        var proveedor = new ProveedorFalso();
        proveedor.Procesos.Add(new ProcesoInfo(10, 1, "pwsh.exe", "pwsh.exe -File C:\\viejo.ps1"));
        var detector = new DetectorProcesos(proveedor, Configuracion());

        Assert.Empty(detector.Escanear());

        proveedor.Procesos.Add(new ProcesoInfo(11, 10, "pwsh.exe", "pwsh.exe -File C:\\nuevo.ps1"));
        var eventos = detector.Escanear();

        Assert.Single(eventos);
        Assert.Equal(11, eventos[0].ProcesoId);
    }

    [Fact]
    public void GuionPowerShell_GeneraAlertaCompleta()
    {
        var proveedor = new ProveedorFalso();
        var detector = new DetectorProcesos(proveedor, Configuracion());
        detector.Escanear();

        proveedor.Procesos.Add(new ProcesoInfo(100, 50, "pwsh.exe", "pwsh.exe -NoProfile -File C:\\x\\script.ps1"));
        EventoMonitor evento = Assert.Single(detector.Escanear());

        Assert.Equal(CategoriaEvento.PowerShell, evento.Categoria);
        Assert.Equal(OrigenEvento.Proceso, evento.Origen);
        Assert.Equal(NivelEvento.Advertencia, evento.Nivel);
        Assert.True(evento.EsAlerta);
        Assert.Equal("Script de PowerShell ejecutado", evento.Titulo);
        Assert.Equal("pwsh.exe", evento.Proceso);
        Assert.Equal(100, evento.ProcesoId);
        Assert.Equal(50, evento.ProcesoPadreId);
        Assert.Contains("-File", evento.LineaComandos);
        Assert.Equal("C:\\x\\script.ps1", evento.RutaGuion);
    }

    [Fact]
    public void ConsolaInteractiva_NoGeneraAlertaPorDefecto()
    {
        var proveedor = new ProveedorFalso();
        var detector = new DetectorProcesos(proveedor, Configuracion());
        detector.Escanear();

        proveedor.Procesos.Add(new ProcesoInfo(101, 1, "powershell.exe", "powershell.exe -NoLogo"));
        EventoMonitor evento = Assert.Single(detector.Escanear());

        Assert.False(evento.EsAlerta);
        Assert.Equal(NivelEvento.Informacion, evento.Nivel);
        Assert.Equal("Consola interactiva de PowerShell iniciada", evento.Titulo);
    }

    [Fact]
    public void ConsolaInteractiva_AlertaSiEstaConfigurado()
    {
        var configuracion = Configuracion();
        configuracion.AlertarConsolasPowerShell = true;
        var proveedor = new ProveedorFalso();
        var detector = new DetectorProcesos(proveedor, configuracion);
        detector.Escanear();

        proveedor.Procesos.Add(new ProcesoInfo(102, 1, "powershell.exe", "powershell.exe"));
        EventoMonitor evento = Assert.Single(detector.Escanear());

        Assert.True(evento.EsAlerta);
        Assert.Equal(NivelEvento.Advertencia, evento.Nivel);
    }

    [Fact]
    public void SinLineaComandos_GeneraAlertaConservadora()
    {
        var proveedor = new ProveedorFalso();
        var detector = new DetectorProcesos(proveedor, Configuracion());
        detector.Escanear();

        proveedor.Procesos.Add(new ProcesoInfo(103, null, "pwsh.exe", null));
        EventoMonitor evento = Assert.Single(detector.Escanear());

        Assert.True(evento.EsAlerta);
        Assert.Contains("sin línea de comandos", evento.Titulo);
        Assert.Null(evento.LineaComandos);
    }

    [Fact]
    public void ClienteSsh_GeneraAlerta()
    {
        var proveedor = new ProveedorFalso();
        var detector = new DetectorProcesos(proveedor, Configuracion());
        detector.Escanear();

        proveedor.Procesos.Add(new ProcesoInfo(104, 1, "ssh.exe", "ssh.exe usuario@servidor.example"));
        EventoMonitor evento = Assert.Single(detector.Escanear());

        Assert.Equal(CategoriaEvento.Ssh, evento.Categoria);
        Assert.Equal(OrigenEvento.Proceso, evento.Origen);
        Assert.True(evento.EsAlerta);
        Assert.Equal("Cliente SSH ejecutado", evento.Titulo);
    }

    [Fact]
    public void ProcesoQueDesapareceYVuelve_SeDetectaDeNuevo()
    {
        var proveedor = new ProveedorFalso();
        var detector = new DetectorProcesos(proveedor, Configuracion());
        detector.Escanear();

        proveedor.Procesos.Add(new ProcesoInfo(200, 1, "pwsh.exe", "pwsh.exe -File C:\\a.ps1"));
        Assert.Single(detector.Escanear());

        proveedor.Procesos.Clear();
        Assert.Empty(detector.Escanear());

        proveedor.Procesos.Add(new ProcesoInfo(200, 1, "pwsh.exe", "pwsh.exe -File C:\\b.ps1"));
        EventoMonitor evento = Assert.Single(detector.Escanear());
        Assert.Equal("C:\\b.ps1", evento.RutaGuion);
    }

    [Fact]
    public void ProcesoNoVigilado_SeIgnora()
    {
        var proveedor = new ProveedorFalso();
        var detector = new DetectorProcesos(proveedor, Configuracion());
        detector.Escanear();

        proveedor.Procesos.Add(new ProcesoInfo(300, 1, "notepad.exe", "notepad.exe"));
        Assert.Empty(detector.Escanear());
    }
}
