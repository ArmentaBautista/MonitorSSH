namespace MonitorSSH.Core.Modelos;

/// <summary>Tipo de actividad monitorizada.</summary>
public enum CategoriaEvento
{
    PowerShell,
    Ssh,
    Sistema
}

/// <summary>Fuente que produjo la detección.</summary>
public enum OrigenEvento
{
    Proceso,
    ConexionTcp,
    RegistroEventosWindows,
    Sistema
}

/// <summary>Nivel de severidad del evento registrado.</summary>
public enum NivelEvento
{
    Informacion,
    Advertencia,
    Critico
}

/// <summary>Severidad de los mensajes de diagnóstico del propio monitor.</summary>
public enum NivelDiagnostico
{
    Informacion,
    Error
}
