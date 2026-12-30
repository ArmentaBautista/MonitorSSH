using System.Globalization;
using System.Security.Principal;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using MonitorSSH.Core.Modelos;
using MonitorSSH.Core.Utilidades;

namespace MonitorSSH.Core.Deteccion;

/// <summary>Interpreta los eventos 4104 (Script Block Logging) de PowerShell a partir de su XML.</summary>
public static class AnalizadorEventoPowerShell
{
    public const int IdEventoBloqueScript = 4104;
    private const int MaximoGuion = 16000;

    public static bool TryParse(string xml, out EventoMonitor? evento, Func<DateTimeOffset>? reloj = null)
    {
        evento = null;
        if (string.IsNullOrWhiteSpace(xml)) return false;

        XDocument documento;
        try
        {
            documento = XDocument.Parse(xml);
        }
        catch (XmlException)
        {
            return false;
        }

        List<XElement> elementos = documento.Descendants().ToList();
        XElement? idElemento = elementos.FirstOrDefault(elemento => elemento.Name.LocalName == "EventID");
        if (idElemento is null || !int.TryParse(idElemento.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idEvento) || idEvento != IdEventoBloqueScript)
            return false;

        var datos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (XElement elemento in elementos.Where(elemento => elemento.Name.LocalName == "Data"))
        {
            string? nombre = elemento.Attribute("Name")?.Value;
            if (!string.IsNullOrEmpty(nombre)) datos[nombre] = elemento.Value;
        }

        datos.TryGetValue("ScriptBlockText", out string? guion);
        datos.TryGetValue("ScriptBlockId", out string? idGuion);
        datos.TryGetValue("Path", out string? ruta);
        int numeroMensaje = LeerEntero(datos, "MessageNumber", 1);
        int totalMensajes = LeerEntero(datos, "MessageTotal", 1);
        if (totalMensajes < numeroMensaje) totalMensajes = numeroMensaje;

        DateTimeOffset marca = reloj?.Invoke() ?? DateTimeOffset.Now;
        string? textoTiempo = elementos
            .FirstOrDefault(elemento => elemento.Name.LocalName == "TimeCreated")?
            .Attribute("SystemTime")?.Value;
        if (!string.IsNullOrWhiteSpace(textoTiempo) &&
            DateTimeOffset.TryParse(textoTiempo, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset tiempo))
        {
            marca = tiempo.ToLocalTime();
        }

        int? procesoId = null;
        XElement? ejecucion = elementos.FirstOrDefault(elemento => elemento.Name.LocalName == "Execution");
        if (ejecucion is not null &&
            int.TryParse(ejecucion.Attribute("ProcessID")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid))
        {
            procesoId = pid;
        }

        string? usuario = null;
        string? sid = elementos
            .FirstOrDefault(elemento => elemento.Name.LocalName == "Security")?
            .Attribute("UserID")?.Value;
        if (!string.IsNullOrWhiteSpace(sid))
        {
            try
            {
                usuario = new SecurityIdentifier(sid).Translate(typeof(NTAccount)).Value;
            }
            catch
            {
                usuario = sid;
            }
        }

        guion ??= string.Empty;
        bool esFragmentoInicial = numeroMensaje <= 1;
        string titulo = esFragmentoInicial
            ? "Ejecución de script de PowerShell detectada (evento 4104)"
            : $"Fragmento {numeroMensaje}/{totalMensajes} de script de PowerShell (evento 4104)";

        var descripcion = new StringBuilder("Bloque de script de PowerShell registrado en el registro de eventos de Windows.");
        if (totalMensajes > 1)
        {
            descripcion.Append($" Fragmento {numeroMensaje} de {totalMensajes}");
            if (!string.IsNullOrWhiteSpace(idGuion)) descripcion.Append($" (ScriptBlockId {idGuion})");
            descripcion.Append('.');
        }
        if (!string.IsNullOrWhiteSpace(ruta)) descripcion.Append($" Ruta: {ruta}.");
        string resumenGuion = TextoUtil.Resumen(guion, 300);
        descripcion.Append(resumenGuion.Length == 0
            ? " El bloque de script está vacío."
            : $" Inicio del contenido: {resumenGuion}");

        evento = new EventoMonitor
        {
            MarcaTiempo = marca,
            Categoria = CategoriaEvento.PowerShell,
            Origen = OrigenEvento.RegistroEventosWindows,
            Nivel = esFragmentoInicial ? NivelEvento.Advertencia : NivelEvento.Informacion,
            Titulo = titulo,
            Descripcion = descripcion.ToString(),
            EsAlerta = esFragmentoInicial,
            ProcesoId = procesoId,
            Usuario = usuario,
            IdEvento = idEvento,
            Guion = TextoUtil.Recortar(guion, MaximoGuion),
            RutaGuion = string.IsNullOrWhiteSpace(ruta) ? null : ruta
        };
        return true;
    }

    private static int LeerEntero(IReadOnlyDictionary<string, string> datos, string clave, int valorPorDefecto)
    {
        if (datos.TryGetValue(clave, out string? texto) &&
            int.TryParse(texto, NumberStyles.Integer, CultureInfo.InvariantCulture, out int valor))
        {
            return valor;
        }
        return valorPorDefecto;
    }
}
