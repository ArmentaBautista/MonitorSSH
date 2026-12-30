using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace MonitorSSH.Core.Configuracion;

public sealed record ResultadoCargaConfiguracion(ConfiguracionMonitor Configuracion, string RutaConfiguracion, string? Advertencia);

/// <summary>Carga, valida y crea la configuración del monitor.</summary>
public static class CargadorConfiguracion
{
    private static readonly JsonSerializerOptions OpcionesLectura = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly JsonSerializerOptions OpcionesEscritura = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string RutaPorDefecto =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MonitorSSH", "config.json");

    public static ResultadoCargaConfiguracion Cargar(string? ruta = null)
    {
        string rutaFinal = Path.GetFullPath(string.IsNullOrWhiteSpace(ruta) ? RutaPorDefecto : ruta);
        string? directorio = Path.GetDirectoryName(rutaFinal);
        if (!string.IsNullOrEmpty(directorio)) Directory.CreateDirectory(directorio);

        if (!File.Exists(rutaFinal))
        {
            var predeterminada = new ConfiguracionMonitor();
            predeterminada.Normalizar();
            Guardar(rutaFinal, predeterminada);
            return new ResultadoCargaConfiguracion(predeterminada, rutaFinal, null);
        }

        try
        {
            string json = File.ReadAllText(rutaFinal);
            var configuracion = JsonSerializer.Deserialize<ConfiguracionMonitor>(json, OpcionesLectura) ?? new ConfiguracionMonitor();
            configuracion.Normalizar();
            if (!Path.IsPathRooted(configuracion.DirectorioLogs) && !string.IsNullOrEmpty(directorio))
            {
                configuracion.DirectorioLogs = Path.GetFullPath(Path.Combine(directorio, configuracion.DirectorioLogs));
            }
            return new ResultadoCargaConfiguracion(configuracion, rutaFinal, null);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            string? copia = null;
            try
            {
                copia = Path.Combine(directorio ?? ".", $"config.invalido-{DateTime.Now:yyyyMMdd-HHmmss}.json");
                File.Copy(rutaFinal, copia, overwrite: true);
            }
            catch
            {
                copia = null;
            }

            var predeterminada = new ConfiguracionMonitor();
            predeterminada.Normalizar();
            try { Guardar(rutaFinal, predeterminada); } catch { /* la advertencia ya se reporta al llamador */ }

            string advertencia = $"No se pudo leer la configuración ({ex.Message}). Se usaron los valores predeterminados." +
                                 (copia is null ? string.Empty : $" Copia del archivo original: {copia}");
            return new ResultadoCargaConfiguracion(predeterminada, rutaFinal, advertencia);
        }
    }

    public static void Guardar(string ruta, ConfiguracionMonitor configuracion)
    {
        string rutaFinal = Path.GetFullPath(ruta);
        string? directorio = Path.GetDirectoryName(rutaFinal);
        if (!string.IsNullOrEmpty(directorio)) Directory.CreateDirectory(directorio);
        string json = JsonSerializer.Serialize(configuracion, OpcionesEscritura);
        File.WriteAllText(rutaFinal, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}
