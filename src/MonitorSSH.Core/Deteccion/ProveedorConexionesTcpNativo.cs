using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;

namespace MonitorSSH.Core.Deteccion;

/// <summary>
/// Lee la tabla TCP del sistema (IPv4 e IPv6) mediante GetExtendedTcpTable de iphlpapi.dll.
/// No requiere privilegios de administrador y no ejecuta procesos externos.
/// </summary>
public sealed class ProveedorConexionesTcpNativo : IProveedorConexionesTcp
{
    private const int AfInet = 2;
    private const int AfInet6 = 23;
    private const uint ErrorInsufficientBuffer = 122;
    private const uint TablaPropietarioPidTodos = 5;
    private const uint EstadoSynSentNativo = 3;
    private const uint EstadoEstablishedNativo = 5;

    private readonly Dictionary<int, string> _cacheNombres = new();

    public IReadOnlyList<ConexionTcp> ObtenerConexiones()
    {
        var filas = new List<FilaTcp>();
        LeerTabla(AfInet, filas);
        LeerTabla(AfInet6, filas);

        var pids = new HashSet<int>(filas.Select(fila => fila.ProcesoId));
        foreach (int pid in pids)
        {
            if (!_cacheNombres.ContainsKey(pid)) _cacheNombres[pid] = ResolverNombre(pid);
        }
        foreach (int pid in _cacheNombres.Keys.Where(pid => !pids.Contains(pid)).ToList())
        {
            _cacheNombres.Remove(pid);
        }

        return filas.Select(fila => new ConexionTcp(
            fila.DireccionLocal,
            fila.PuertoLocal,
            fila.DireccionRemota,
            fila.PuertoRemoto,
            fila.ProcesoId,
            _cacheNombres.GetValueOrDefault(fila.ProcesoId),
            fila.Estado)).ToList();
    }

    private static void LeerTabla(int familia, List<FilaTcp> filas)
    {
        for (int intento = 0; intento < 3; intento++)
        {
            int tamano = 0;
            uint resultado = GetExtendedTcpTable(IntPtr.Zero, ref tamano, false, familia, TablaPropietarioPidTodos, 0);
            if (resultado == 0) return;
            if (resultado != ErrorInsufficientBuffer || tamano <= 0) return;

            IntPtr buffer = Marshal.AllocHGlobal(tamano);
            try
            {
                resultado = GetExtendedTcpTable(buffer, ref tamano, false, familia, TablaPropietarioPidTodos, 0);
                if (resultado == ErrorInsufficientBuffer) continue;
                if (resultado != 0) return;

                int cantidad = Marshal.ReadInt32(buffer);
                IntPtr cursor = IntPtr.Add(buffer, sizeof(int));

                for (int i = 0; i < cantidad; i++)
                {
                    if (familia == AfInet)
                    {
                        var fila = Marshal.PtrToStructure<FilaTcpV4>(cursor);
                        cursor = IntPtr.Add(cursor, Marshal.SizeOf<FilaTcpV4>());
                        string direccionLocal = new IPAddress(BitConverter.GetBytes(fila.DireccionLocal)).ToString();
                        string direccionRemota = new IPAddress(BitConverter.GetBytes(fila.DireccionRemota)).ToString();
                        AgregarFila(filas, fila.Estado, direccionLocal, fila.PuertoLocal, direccionRemota, fila.PuertoRemoto, fila.ProcesoId);
                    }
                    else
                    {
                        var fila = Marshal.PtrToStructure<FilaTcpV6>(cursor);
                        cursor = IntPtr.Add(cursor, Marshal.SizeOf<FilaTcpV6>());
                        byte[] bytesLocal = fila.DireccionLocal ?? new byte[16];
                        byte[] bytesRemota = fila.DireccionRemota ?? new byte[16];
                        string direccionLocal = new IPAddress(bytesLocal).ToString();
                        string direccionRemota = new IPAddress(bytesRemota).ToString();
                        AgregarFila(filas, fila.Estado, direccionLocal, fila.PuertoLocal, direccionRemota, fila.PuertoRemoto, fila.ProcesoId);
                    }
                }

                return;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    private static void AgregarFila(
        List<FilaTcp> filas,
        uint estadoNativo,
        string direccionLocal,
        uint puertoLocal,
        string direccionRemota,
        uint puertoRemoto,
        uint procesoId)
    {
        EstadoConexionTcp estado;
        if (estadoNativo == EstadoSynSentNativo) estado = EstadoConexionTcp.SynSent;
        else if (estadoNativo == EstadoEstablishedNativo) estado = EstadoConexionTcp.Established;
        else return;

        filas.Add(new FilaTcp(
            direccionLocal,
            ConvertirPuerto(puertoLocal),
            direccionRemota,
            ConvertirPuerto(puertoRemoto),
            unchecked((int)procesoId),
            estado));
    }

    private static int ConvertirPuerto(uint puerto) =>
        (ushort)IPAddress.NetworkToHostOrder((short)puerto);

    private static string ResolverNombre(int pid)
    {
        if (pid <= 0) return "System Idle";
        if (pid == 4) return "System";
        try
        {
            using Process proceso = Process.GetProcessById(pid);
            return proceso.ProcessName + ".exe";
        }
        catch
        {
            return "desconocido";
        }
    }

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(
        IntPtr pTcpTable,
        ref int pdwSize,
        bool bOrder,
        int ulAf,
        uint tableClass,
        uint reserved);

    [StructLayout(LayoutKind.Sequential)]
    private struct FilaTcpV4
    {
        public uint Estado;
        public uint DireccionLocal;
        public uint PuertoLocal;
        public uint DireccionRemota;
        public uint PuertoRemoto;
        public uint ProcesoId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FilaTcpV6
    {
        public uint Estado;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public byte[]? DireccionLocal;

        public uint AmbitoLocal;
        public uint PuertoLocal;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public byte[]? DireccionRemota;

        public uint AmbitoRemoto;
        public uint PuertoRemoto;
        public uint ProcesoId;
    }

    private sealed record FilaTcp(
        string DireccionLocal,
        int PuertoLocal,
        string DireccionRemota,
        int PuertoRemoto,
        int ProcesoId,
        EstadoConexionTcp Estado);
}
