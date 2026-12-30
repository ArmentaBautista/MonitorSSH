using System.Text;
using MonitorSSH.Core.Configuracion;
using MonitorSSH.Core.Modelos;
using MonitorSSH.Core.Monitoreo;
using MonitorSSH.Core.Utilidades;

namespace MonitorSSH.Cli;

internal static class Program
{
    private const string NombreMutex = "Local\\MonitorSSH.InstanciaUnica";

    private static async Task<int> Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch
        {
            // Sin consola interactiva no es posible cambiar la codificación.
        }

        OpcionesConsola opciones;
        try
        {
            opciones = OpcionesConsola.Parsear(args);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            MostrarAyuda();
            return 1;
        }

        if (opciones.MostrarAyuda)
        {
            MostrarAyuda();
            return 0;
        }

        using var mutex = new Mutex(initiallyOwned: true, NombreMutex, out bool creado);
        if (!creado)
        {
            Console.Error.WriteLine("Ya hay una instancia de MonitorSSH en ejecución en esta sesión.");
            return 2;
        }

        ResultadoCargaConfiguracion resultado;
        try
        {
            resultado = CargadorConfiguracion.Cargar(opciones.RutaConfiguracion);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"No se pudo cargar la configuración: {ex.Message}");
            return 1;
        }

        ConfiguracionMonitor configuracion = resultado.Configuracion;
        using var motor = new MotorMonitor(configuracion);
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, evento) =>
        {
            evento.Cancel = true;
            cts.Cancel();
        };

        motor.EventoProcesado += evento => ImprimirEvento(evento, opciones);
        motor.Diagnostico += ImprimirDiagnostico;
        motor.EstadoRegistroEventosCambiado += estado => Console.WriteLine($"[estado] Registro de eventos PowerShell: {estado}");

        Console.WriteLine("MonitorSSH — monitor de ejecución de PowerShell y tráfico SSH saliente");
        Console.WriteLine($"Configuración: {resultado.RutaConfiguracion}");
        Console.WriteLine($"Logs: {configuracion.DirectorioLogs}");
        Console.WriteLine($"Sondeo: {configuracion.IntervaloEscaneoMs} ms | Puertos SSH: {string.Join(", ", configuracion.PuertosSsh)} | Registro de eventos 4104: {(configuracion.UsarRegistroEventosPowerShell ? "activado" : "desactivado")}");

        if (resultado.Advertencia is not null)
        {
            Console.Error.WriteLine($"[advertencia] {resultado.Advertencia}");
            motor.RegistrarDiagnostico(resultado.Advertencia, esError: true);
        }

        try
        {
            motor.Iniciar();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"No se pudo iniciar el monitoreo: {ex.Message}");
            return 1;
        }

        Console.WriteLine("Monitoreando... Presione Ctrl+C para detener.");

        try
        {
            if (opciones.DuracionSegundos is int segundos) cts.CancelAfter(TimeSpan.FromSeconds(segundos));
            await Task.Delay(Timeout.InfiniteTimeSpan, cts.Token);
        }
        catch (OperationCanceledException)
        {
            // Detención solicitada.
        }

        Console.WriteLine("Deteniendo monitor...");
        await motor.DetenerAsync();
        Console.WriteLine("MonitorSSH finalizado.");
        return 0;
    }

    private static void ImprimirEvento(EventoMonitor evento, OpcionesConsola opciones)
    {
        string resumen = TextoUtil.Resumen(evento.Descripcion, 300);
        var linea = new StringBuilder();
        linea.Append('[').Append(evento.MarcaTiempo.ToString("HH:mm:ss")).Append("] ");
        linea.Append(evento.EsAlerta ? "ALERTA" : "INFO");
        linea.Append(" | ").Append(evento.Categoria).Append(" | ").Append(evento.Titulo);
        if (resumen.Length > 0) linea.Append(" — ").Append(resumen);

        if (opciones.SinColor || Console.IsOutputRedirected)
        {
            Console.WriteLine(linea.ToString());
            return;
        }

        Console.ForegroundColor = evento.Categoria switch
        {
            CategoriaEvento.PowerShell => ConsoleColor.Cyan,
            CategoriaEvento.Ssh => ConsoleColor.Yellow,
            _ => ConsoleColor.Gray
        };
        Console.WriteLine(linea.ToString());
        Console.ResetColor();
    }

    private static void ImprimirDiagnostico(MensajeDiagnostico mensaje)
    {
        if (mensaje.Nivel != NivelDiagnostico.Error) return;
        Console.Error.WriteLine($"[{mensaje.MarcaTiempo:HH:mm:ss}] [ERROR] {mensaje.Mensaje}");
    }

    private static void MostrarAyuda()
    {
        Console.WriteLine("Uso: MonitorSSH.Cli [opciones]");
        Console.WriteLine();
        Console.WriteLine("Opciones:");
        Console.WriteLine("  --config <ruta>     Archivo JSON de configuración (por defecto %LOCALAPPDATA%\\MonitorSSH\\config.json).");
        Console.WriteLine("  --duracion <seg>    Detiene el monitor automáticamente después de N segundos.");
        Console.WriteLine("  --sin-color         No usar colores en la salida.");
        Console.WriteLine("  --ayuda, -h         Muestra esta ayuda.");
        Console.WriteLine();
        Console.WriteLine("Sin opciones, el monitor se ejecuta hasta presionar Ctrl+C.");
    }

    private sealed class OpcionesConsola
    {
        public string? RutaConfiguracion { get; private set; }
        public int? DuracionSegundos { get; private set; }
        public bool SinColor { get; private set; }
        public bool MostrarAyuda { get; private set; }

        public static OpcionesConsola Parsear(string[] args)
        {
            var opciones = new OpcionesConsola();
            for (int i = 0; i < args.Length; i++)
            {
                string argumento = args[i];
                switch (argumento.ToLowerInvariant())
                {
                    case "--config":
                        if (i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[i + 1]))
                            throw new ArgumentException("--config requiere una ruta de archivo.");
                        opciones.RutaConfiguracion = args[++i];
                        break;
                    case "--duracion":
                        if (i + 1 >= args.Length || !int.TryParse(args[i + 1], out int segundos) || segundos <= 0)
                            throw new ArgumentException("--duracion requiere un número entero positivo de segundos.");
                        opciones.DuracionSegundos = segundos;
                        i++;
                        break;
                    case "--sin-color":
                        opciones.SinColor = true;
                        break;
                    case "--ayuda":
                    case "-h":
                    case "/?":
                        opciones.MostrarAyuda = true;
                        break;
                    default:
                        throw new ArgumentException($"Opción no reconocida: {argumento}");
                }
            }
            return opciones;
        }
    }
}
