namespace MonitorSSH.Core.Modelos;

/// <summary>Mensaje operativo del monitor (inicio, errores, estado de sensores).</summary>
public sealed record MensajeDiagnostico(DateTimeOffset MarcaTiempo, NivelDiagnostico Nivel, string Mensaje);
