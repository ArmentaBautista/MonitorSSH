using System.Text.Json;
using MonitorSSH.Core.Configuracion;
using Xunit;

namespace MonitorSSH.Tests;

public sealed class CargadorConfiguracionTests : IDisposable
{
    private readonly string _directorio = Path.Combine(Path.GetTempPath(), "MonitorSSH.Tests", Guid.NewGuid().ToString("N"));

    public CargadorConfiguracionTests()
    {
        Directory.CreateDirectory(_directorio);
    }

    public void Dispose()
    {
        try { Directory.Delete(_directorio, recursive: true); } catch { }
    }

    private string Ruta(string nombre = "config.json") => Path.Combine(_directorio, nombre);

    [Fact]
    public void SinArchivo_CreaConfiguracionPorDefecto()
    {
        string ruta = Ruta();

        ResultadoCargaConfiguracion resultado = CargadorConfiguracion.Cargar(ruta);

        Assert.Null(resultado.Advertencia);
        Assert.True(File.Exists(ruta));
        Assert.Equal(ConfiguracionMonitor.IntervaloPorDefectoMs, resultado.Configuracion.IntervaloEscaneoMs);
        Assert.Contains(22, resultado.Configuracion.PuertosSsh);
        Assert.NotEmpty(resultado.Configuracion.ClientesSsh);
        Assert.NotEmpty(resultado.Configuracion.ProcesosPowerShell);
        using JsonDocument documento = JsonDocument.Parse(File.ReadAllText(ruta));
        Assert.Equal(JsonValueKind.Object, documento.RootElement.ValueKind);
    }

    [Fact]
    public void ValoresInvalidos_SeNormalizan()
    {
        string ruta = Ruta();
        File.WriteAllText(ruta, """
            {
              "intervaloEscaneoMs": 10,
              "diasRetencion": 0,
              "puertosSsh": [0, 70000, 22, 22],
              "clientesSsh": ["Plink"],
              "procesosPowerShell": []
            }
            """);

        ResultadoCargaConfiguracion resultado = CargadorConfiguracion.Cargar(ruta);

        Assert.Null(resultado.Advertencia);
        Assert.Equal(ConfiguracionMonitor.IntervaloMinimoMs, resultado.Configuracion.IntervaloEscaneoMs);
        Assert.Equal(1, resultado.Configuracion.DiasRetencion);
        Assert.Equal([22], resultado.Configuracion.PuertosSsh);
        Assert.Equal(["plink.exe"], resultado.Configuracion.ClientesSsh);
        Assert.Equal(ConfiguracionMonitor.ProcesosPowerShellPorDefecto.Length, resultado.Configuracion.ProcesosPowerShell.Length);
    }

    [Fact]
    public void JsonInvalido_UsaValoresPorDefectoYConservaCopia()
    {
        string ruta = Ruta();
        File.WriteAllText(ruta, "esto no es json");

        ResultadoCargaConfiguracion resultado = CargadorConfiguracion.Cargar(ruta);

        Assert.NotNull(resultado.Advertencia);
        Assert.Contains("No se pudo leer la configuración", resultado.Advertencia);
        Assert.Equal(ConfiguracionMonitor.IntervaloPorDefectoMs, resultado.Configuracion.IntervaloEscaneoMs);
        Assert.Single(Directory.GetFiles(_directorio, "config.invalido-*.json"));
        Assert.True(File.Exists(ruta));
        using JsonDocument documento = JsonDocument.Parse(File.ReadAllText(ruta));
        Assert.Equal(JsonValueKind.Object, documento.RootElement.ValueKind);
    }

    [Fact]
    public void DirectorioLogsRelativo_SeResuelveRespectoAlArchivoDeConfiguracion()
    {
        string ruta = Ruta();
        File.WriteAllText(ruta, """{ "directorioLogs": "logs-relativos" }""");

        ResultadoCargaConfiguracion resultado = CargadorConfiguracion.Cargar(ruta);

        Assert.True(Path.IsPathRooted(resultado.Configuracion.DirectorioLogs));
        Assert.Equal(Path.Combine(_directorio, "logs-relativos"), resultado.Configuracion.DirectorioLogs);
    }

    [Fact]
    public void GuardarYCargar_ConservaValoresPersonalizados()
    {
        string ruta = Ruta("personalizada.json");
        var configuracion = new ConfiguracionMonitor
        {
            DirectorioLogs = Path.Combine(_directorio, "mis-logs"),
            IntervaloEscaneoMs = 750,
            PuertosSsh = [2200, 22],
            ClientesSsh = ["ssh.exe", "plink.exe"],
            AlertarConsolasPowerShell = true,
            IncluirLoopback = true,
            DiasRetencion = 15,
            NotificacionesEscritorio = false,
            SonidoAlertas = false,
            SegundosEntreNotificaciones = 9
        };
        configuracion.Normalizar();

        CargadorConfiguracion.Guardar(ruta, configuracion);
        ResultadoCargaConfiguracion resultado = CargadorConfiguracion.Cargar(ruta);

        Assert.Equal(750, resultado.Configuracion.IntervaloEscaneoMs);
        Assert.Equal([22, 2200], resultado.Configuracion.PuertosSsh);
        Assert.True(resultado.Configuracion.AlertarConsolasPowerShell);
        Assert.True(resultado.Configuracion.IncluirLoopback);
        Assert.Equal(15, resultado.Configuracion.DiasRetencion);
        Assert.False(resultado.Configuracion.NotificacionesEscritorio);
        Assert.False(resultado.Configuracion.SonidoAlertas);
        Assert.Equal(9, resultado.Configuracion.SegundosEntreNotificaciones);
        Assert.Equal(Path.Combine(_directorio, "mis-logs"), resultado.Configuracion.DirectorioLogs);
    }
}
