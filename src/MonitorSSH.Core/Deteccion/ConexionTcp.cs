namespace MonitorSSH.Core.Deteccion;

public enum EstadoConexionTcp
{
    SynSent,
    Established,
    Otro
}

public sealed record ConexionTcp(
    string DireccionLocal,
    int PuertoLocal,
    string DireccionRemota,
    int PuertoRemoto,
    int ProcesoId,
    string? NombreProceso,
    EstadoConexionTcp Estado);

public interface IProveedorConexionesTcp
{
    IReadOnlyList<ConexionTcp> ObtenerConexiones();
}
