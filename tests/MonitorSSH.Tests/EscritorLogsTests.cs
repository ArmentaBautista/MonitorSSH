using System.Text.Json;
using MonitorSSH.Core.Modelos;
using MonitorSSH.Core.Registro;
using Xunit;

namespace MonitorSSH.Tests;

public sealed class EscritorLogsTests : IDisposable
{
    private readonly string _directorio = Path.Combine(Path.GetTempPath(), "MonitorSSH.Tests", Guid.NewGuid().ToString("N"));
    private readonly DateTimeOffset _reloj = new DateTimeOffset(new DateTime(2026, 3, 15, 10, 30, 0, DateTimeKind.Local));

    public void Dispose()
    {
        try { if (Directory.Exists(_directorio)) Directory.Delete(_directorio, recursive: true); } catch { }
    }

    private EventoMonitor Evento(bool esAlerta, string titulo = "Título de prueba", CategoriaEvento categoria = CategoriaEvento.PowerShell, OrigenEvento origen = OrigenEvento.Proceso, string? descripcion = null) => new()
    {
        MarcaTiempo = _reloj,
        Categoria = categoria,
        Origen = origen,
        Nivel = esAlerta ? NivelEvento.Advertencia : NivelEvento.Informacion,
        Titulo = titulo,
        Descripcion = descripcion ?? "Descripción de prueba.",
        EsAlerta = esAlerta,
        ProcesoId = 123
    };

    [Fact]
    public void EscribeEventosEnJsonlYAlertasEnTextoPlano()
    {
        var escritor = new EscritorLogs(_directorio, 30, () => _reloj);
        escritor.EscribirEvento(Evento(true, "Guion detectado"));
        escritor.EscribirEvento(Evento(false, "Evento informativo", CategoriaEvento.Sistema, OrigenEvento.Sistema));

        string rutaEventos = Path.Combine(_directorio, "eventos-20260315.jsonl");
        Assert.True(File.Exists(rutaEventos));
        string[] lineas = File.ReadAllLines(rutaEventos);
        Assert.Equal(2, lineas.Length);

        using JsonDocument documento = JsonDocument.Parse(lineas[0]);
        JsonElement raiz = documento.RootElement;
        Assert.Equal("PowerShell", raiz.GetProperty("categoria").GetString());
        Assert.Equal("Proceso", raiz.GetProperty("origen").GetString());
        Assert.Equal("Advertencia", raiz.GetProperty("nivel").GetString());
        Assert.True(raiz.GetProperty("esAlerta").GetBoolean());
        Assert.Equal("Guion detectado", raiz.GetProperty("titulo").GetString());
        Assert.False(raiz.TryGetProperty("lineaComandos", out _));

        string rutaAlertas = Path.Combine(_directorio, "alertas-20260315.log");
        Assert.True(File.Exists(rutaAlertas));
        string alertas = File.ReadAllText(rutaAlertas);
        Assert.Contains("Guion detectado", alertas);
        Assert.DoesNotContain("Evento informativo", alertas);
        Assert.Contains("[ALERTA]", alertas);
    }

    [Fact]
    public void EscribeDiagnosticoEnUnaLinea()
    {
        var escritor = new EscritorLogs(_directorio, 30, () => _reloj);
        escritor.EscribirDiagnostico("ERROR", "linea uno" + Environment.NewLine + "linea dos");

        string ruta = Path.Combine(_directorio, "monitor.log");
        string[] lineas = File.ReadAllLines(ruta);
        Assert.Single(lineas);
        Assert.Contains("[ERROR]", lineas[0]);
        Assert.Contains("linea uno linea dos", lineas[0]);
    }

    [Fact]
    public void LimpiarAntiguos_EliminaEventosYAlertasVencidosPeroNoElDiagnostico()
    {
        Directory.CreateDirectory(_directorio);
        var escritor = new EscritorLogs(_directorio, 30, () => _reloj);

        string eventosViejos = Path.Combine(_directorio, "eventos-20200101.jsonl");
        string alertasViejas = Path.Combine(_directorio, "alertas-20200101.log");
        string eventosReciente = Path.Combine(_directorio, "eventos-20260314.jsonl");
        string diagnostico = Path.Combine(_directorio, "monitor.log");
        foreach (string ruta in new[] { eventosViejos, alertasViejas, eventosReciente, diagnostico })
            File.WriteAllText(ruta, "contenido");

        DateTime antiguo = _reloj.UtcDateTime.AddDays(-60);
        File.SetLastWriteTimeUtc(eventosViejos, antiguo);
        File.SetLastWriteTimeUtc(alertasViejas, antiguo);
        File.SetLastWriteTimeUtc(diagnostico, antiguo);
        File.SetLastWriteTimeUtc(eventosReciente, _reloj.UtcDateTime);

        escritor.LimpiarAntiguos();

        Assert.False(File.Exists(eventosViejos));
        Assert.False(File.Exists(alertasViejas));
        Assert.True(File.Exists(eventosReciente));
        Assert.True(File.Exists(diagnostico));
    }

    [Fact]
    public void EscribirEvento_CreaElDirectorioSiNoExiste()
    {
        string subdirectorio = Path.Combine(_directorio, "sub", "logs");
        var escritor = new EscritorLogs(subdirectorio, 7, () => _reloj);

        escritor.EscribirEvento(Evento(true));

        Assert.True(Directory.Exists(subdirectorio));
        Assert.NotEmpty(Directory.GetFiles(subdirectorio));
    }
}
