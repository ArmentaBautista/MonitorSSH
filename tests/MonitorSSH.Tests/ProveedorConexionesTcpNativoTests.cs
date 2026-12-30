using MonitorSSH.Core.Deteccion;
using Xunit;

namespace MonitorSSH.Tests;

public class ProveedorConexionesTcpNativoTests
{
    [Fact]
    public void ObtenerConexiones_NoLanzaYDevuelveDatosValidos()
    {
        var proveedor = new ProveedorConexionesTcpNativo();

        IReadOnlyList<ConexionTcp> conexiones = proveedor.ObtenerConexiones();

        Assert.NotNull(conexiones);
        Assert.All(conexiones, conexion =>
        {
            Assert.False(string.IsNullOrWhiteSpace(conexion.DireccionLocal));
            Assert.False(string.IsNullOrWhiteSpace(conexion.DireccionRemota));
            Assert.InRange(conexion.PuertoLocal, 0, 65535);
            Assert.InRange(conexion.PuertoRemoto, 0, 65535);
            Assert.True(conexion.Estado == EstadoConexionTcp.SynSent || conexion.Estado == EstadoConexionTcp.Established);
        });
    }
}
