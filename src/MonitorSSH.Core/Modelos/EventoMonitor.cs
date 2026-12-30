using System.Text.Json.Serialization;

namespace MonitorSSH.Core.Modelos;

/// <summary>
/// Evento de seguridad detectado por alguno de los sensores del monitor.
/// Se serializa como una línea JSON (JSONL) en el archivo de eventos.
/// </summary>
public sealed class EventoMonitor
{
    [JsonPropertyName("marcaTiempo")]
    public DateTimeOffset MarcaTiempo { get; init; } = DateTimeOffset.Now;

    [JsonPropertyName("equipo")]
    public string Equipo { get; init; } = Environment.MachineName;

    [JsonPropertyName("categoria")]
    public CategoriaEvento Categoria { get; init; }

    [JsonPropertyName("origen")]
    public OrigenEvento Origen { get; init; }

    [JsonPropertyName("nivel")]
    public NivelEvento Nivel { get; init; }

    [JsonPropertyName("titulo")]
    public string Titulo { get; init; } = string.Empty;

    [JsonPropertyName("descripcion")]
    public string Descripcion { get; init; } = string.Empty;

    [JsonPropertyName("esAlerta")]
    public bool EsAlerta { get; init; }

    [JsonPropertyName("proceso")]
    public string? Proceso { get; init; }

    [JsonPropertyName("procesoId")]
    public int? ProcesoId { get; init; }

    [JsonPropertyName("procesoPadreId")]
    public int? ProcesoPadreId { get; init; }

    [JsonPropertyName("lineaComandos")]
    public string? LineaComandos { get; init; }

    [JsonPropertyName("usuario")]
    public string? Usuario { get; init; }

    [JsonPropertyName("direccionLocal")]
    public string? DireccionLocal { get; init; }

    [JsonPropertyName("puertoLocal")]
    public int? PuertoLocal { get; init; }

    [JsonPropertyName("direccionRemota")]
    public string? DireccionRemota { get; init; }

    [JsonPropertyName("puertoRemoto")]
    public int? PuertoRemoto { get; init; }

    [JsonPropertyName("estadoConexion")]
    public string? EstadoConexion { get; init; }

    [JsonPropertyName("idEvento")]
    public int? IdEvento { get; init; }

    /// <summary>Texto del bloque de script (evento 4104) o comando decodificado.</summary>
    [JsonPropertyName("guion")]
    public string? Guion { get; init; }

    [JsonPropertyName("rutaGuion")]
    public string? RutaGuion { get; init; }
}
