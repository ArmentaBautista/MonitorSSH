using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using MonitorSSH.Core.Modelos;
using MonitorSSH.Core.Utilidades;

namespace MonitorSSH.Core.Registro;

/// <summary>
/// Escribe los eventos en archivos JSONL diarios (eventos-AAAAMMDD.jsonl),
/// las alertas en texto plano (alertas-AAAAMMDD.log) y los diagnósticos en monitor.log.
/// </summary>
public sealed class EscritorLogs
{
    private static readonly UTF8Encoding Utf8SinBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions OpcionesJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object _candado = new();
    private readonly string _directorio;
    private readonly int _diasRetencion;
    private readonly Func<DateTimeOffset> _reloj;

    public string Directorio => _directorio;

    public EscritorLogs(string directorio, int diasRetencion, Func<DateTimeOffset>? reloj = null)
    {
        _directorio = Path.GetFullPath(directorio);
        _diasRetencion = Math.Clamp(diasRetencion, 1, 3650);
        _reloj = reloj ?? (() => DateTimeOffset.Now);
    }

    public void EscribirEvento(EventoMonitor evento)
    {
        lock (_candado)
        {
            Directory.CreateDirectory(_directorio);
            DateTimeOffset ahora = _reloj();
            string linea = JsonSerializer.Serialize(evento, OpcionesJson);
            File.AppendAllText(RutaEventos(ahora), linea + Environment.NewLine, Utf8SinBom);

            if (evento.EsAlerta)
            {
                File.AppendAllText(RutaAlertas(ahora), FormatearAlerta(evento) + Environment.NewLine, Utf8SinBom);
            }
        }
    }

    public void EscribirDiagnostico(string nivel, string mensaje)
    {
        lock (_candado)
        {
            Directory.CreateDirectory(_directorio);
            DateTimeOffset ahora = _reloj();
            string linea = $"{ahora.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)} [{nivel}] {mensaje.ReplaceLineEndings(" ")}";
            File.AppendAllText(Path.Combine(_directorio, "monitor.log"), linea + Environment.NewLine, Utf8SinBom);
        }
    }

    /// <summary>Elimina archivos de eventos y alertas más antiguos que el periodo de retención.</summary>
    public void LimpiarAntiguos()
    {
        lock (_candado)
        {
            if (!Directory.Exists(_directorio)) return;
            DateTime limiteUtc = _reloj().UtcDateTime.Date.AddDays(-_diasRetencion);
            foreach (string ruta in Directory.EnumerateFiles(_directorio))
            {
                string nombre = Path.GetFileName(ruta);
                bool esArchivoDeEventos = nombre.StartsWith("eventos-", StringComparison.OrdinalIgnoreCase) ||
                                          nombre.StartsWith("alertas-", StringComparison.OrdinalIgnoreCase);
                if (!esArchivoDeEventos) continue;
                try
                {
                    if (File.GetLastWriteTimeUtc(ruta) < limiteUtc) File.Delete(ruta);
                }
                catch
                {
                    // Un archivo bloqueado se reintentará en el siguiente inicio.
                }
            }
        }
    }

    private string RutaEventos(DateTimeOffset fecha) =>
        Path.Combine(_directorio, $"eventos-{fecha.LocalDateTime:yyyyMMdd}.jsonl");

    private string RutaAlertas(DateTimeOffset fecha) =>
        Path.Combine(_directorio, $"alertas-{fecha.LocalDateTime:yyyyMMdd}.log");

    private static string FormatearAlerta(EventoMonitor evento)
    {
        string descripcion = TextoUtil.Resumen(evento.Descripcion, 1500);
        return string.Create(CultureInfo.InvariantCulture,
            $"{evento.MarcaTiempo.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)} [ALERTA] [{evento.Categoria}/{evento.Origen}] [{evento.Nivel}] {evento.Titulo} :: {descripcion}");
    }
}
