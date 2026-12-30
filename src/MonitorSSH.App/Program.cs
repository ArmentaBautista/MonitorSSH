using System.Text;
using MonitorSSH.Core.Configuracion;

namespace MonitorSSH.App;

internal static class Program
{
    private const string NombreMutex = "Local\\MonitorSSH.InstanciaUnica";

    [STAThread]
    private static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        string? rutaConfiguracion = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--config", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                rutaConfiguracion = args[++i];
        }

        using var mutex = new Mutex(initiallyOwned: true, NombreMutex, out bool creado);
        if (!creado)
        {
            MessageBox.Show(
                "Ya hay una instancia de MonitorSSH en ejecución en esta sesión. Revise el icono en la bandeja del sistema.",
                "MonitorSSH",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return 0;
        }

        ResultadoCargaConfiguracion resultado;
        try
        {
            resultado = CargadorConfiguracion.Cargar(rutaConfiguracion);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "No se pudo cargar la configuración de MonitorSSH:" + Environment.NewLine + Environment.NewLine + ex.Message,
                "MonitorSSH",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return 1;
        }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, evento) => MostrarErrorNoControlado(evento.Exception, resultado.Configuracion.DirectorioLogs);
        AppDomain.CurrentDomain.UnhandledException += (_, evento) =>
        {
            if (evento.ExceptionObject is Exception excepcion) RegistrarExcepcion(excepcion, resultado.Configuracion.DirectorioLogs);
        };

        try
        {
            using var panel = new PanelPrincipal(resultado);
            Application.Run(panel);
            return 0;
        }
        catch (Exception ex)
        {
            MostrarErrorNoControlado(ex, resultado.Configuracion.DirectorioLogs);
            return 1;
        }
    }

    private static void MostrarErrorNoControlado(Exception excepcion, string directorioLogs)
    {
        RegistrarExcepcion(excepcion, directorioLogs);
        MessageBox.Show(
            "Se produjo un error inesperado en MonitorSSH:" + Environment.NewLine + Environment.NewLine +
            excepcion.Message + Environment.NewLine + Environment.NewLine +
            "El detalle se registró en monitor.log.",
            "MonitorSSH",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }

    private static void RegistrarExcepcion(Exception excepcion, string directorioLogs)
    {
        try
        {
            Directory.CreateDirectory(directorioLogs);
            string linea = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} [ERROR] Excepción no controlada: {excepcion}";
            File.AppendAllText(Path.Combine(directorioLogs, "monitor.log"), linea + Environment.NewLine, new UTF8Encoding(false));
        }
        catch
        {
            // Último recurso: no se puede registrar el error.
        }
    }
}
