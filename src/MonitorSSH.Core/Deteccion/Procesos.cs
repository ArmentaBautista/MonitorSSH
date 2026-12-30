namespace MonitorSSH.Core.Deteccion;

public sealed record ProcesoInfo(int Id, int? IdPadre, string Nombre, string? LineaComandos);

public interface IProveedorProcesos
{
    IReadOnlyList<ProcesoInfo> ObtenerProcesos(IReadOnlyCollection<string> nombresProceso);
}
