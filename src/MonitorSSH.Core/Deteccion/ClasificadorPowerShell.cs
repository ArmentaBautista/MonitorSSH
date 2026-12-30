using System.Text;
using MonitorSSH.Core.Utilidades;

namespace MonitorSSH.Core.Deteccion;

public sealed record AnalisisPowerShell(
    bool EsEjecucionDeGuion,
    bool EsConsolaInteractiva,
    string? RutaGuion,
    string? ComandoDecodificado);

/// <summary>Interpreta la línea de comandos de un proceso de PowerShell sin ejecutarlo.</summary>
public static class ClasificadorPowerShell
{
    private const string InterruptorEncoded = "encodedcommand";
    private const string InterruptorFile = "file";
    private const string InterruptorCommand = "command";

    public static AnalisisPowerShell Analizar(string? lineaComandos, string? nombreProceso = null)
    {
        if (string.IsNullOrWhiteSpace(lineaComandos))
            return new AnalisisPowerShell(false, false, null, null);

        string linea = lineaComandos.Trim();
        bool esIse = string.Equals(
            TextoUtil.NormalizarNombreProceso(nombreProceso),
            "powershell_ise.exe",
            StringComparison.OrdinalIgnoreCase);

        var tokens = Tokenizar(linea);
        bool tieneFile = false;
        bool tieneCommand = false;
        bool tieneEncoded = false;
        string? rutaFile = null;
        string? comandoDecodificado = null;

        for (int i = 0; i < tokens.Count; i++)
        {
            string token = tokens[i];
            if (token.Length < 2 || token[0] != '-') continue;

            string interruptor = token.TrimStart('-').ToLowerInvariant();
            if (interruptor.Length == 0) continue;

            if (EsPrefijoDe(interruptor, InterruptorEncoded))
            {
                tieneEncoded = true;
                if (i + 1 < tokens.Count)
                    comandoDecodificado = DecodificarBase64(tokens[i + 1]) ?? comandoDecodificado;
            }
            else if (EsPrefijoDe(interruptor, InterruptorFile))
            {
                tieneFile = true;
                if (i + 1 < tokens.Count && !tokens[i + 1].StartsWith("-", StringComparison.Ordinal))
                    rutaFile ??= tokens[i + 1];
            }
            else if (EsPrefijoDe(interruptor, InterruptorCommand))
            {
                tieneCommand = true;
            }
        }

        string? ruta = rutaFile ?? BuscarRutaPs1(linea);
        bool esGuion = esIse || tieneFile || tieneCommand || tieneEncoded || ruta is not null;
        return new AnalisisPowerShell(esGuion, !esGuion, ruta, comandoDecodificado);
    }

    private static bool EsPrefijoDe(string valor, string nombreCompleto) =>
        valor.Length > 0 && nombreCompleto.StartsWith(valor, StringComparison.Ordinal);

    private static List<string> Tokenizar(string linea)
    {
        var tokens = new List<string>();
        var actual = new StringBuilder();
        bool enComillas = false;
        char comilla = (char)0;

        for (int i = 0; i < linea.Length; i++)
        {
            char c = linea[i];
            if (enComillas)
            {
                if (c == comilla)
                {
                    enComillas = false;
                }
                else if (c == (char)92 && comilla == '"' && i + 1 < linea.Length && linea[i + 1] == '"')
                {
                    actual.Append('"');
                    i++;
                }
                else
                {
                    actual.Append(c);
                }
                continue;
            }

            if (c == '"' || c == (char)39)
            {
                enComillas = true;
                comilla = c;
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                if (actual.Length > 0)
                {
                    tokens.Add(actual.ToString());
                    actual.Clear();
                }
                continue;
            }

            actual.Append(c);
        }

        if (actual.Length > 0) tokens.Add(actual.ToString());
        return tokens;
    }

    private static string? BuscarRutaPs1(string linea)
    {
        int indice = linea.IndexOf(".ps1", StringComparison.OrdinalIgnoreCase);
        if (indice < 0) return null;

        int fin = indice + 4;

        // 1) Ruta entre comillas (admite espacios): se toma la comilla más cercana anterior.
        for (int i = indice - 1; i >= 0; i--)
        {
            char c = linea[i];
            if (c == '"' || c == (char)39)
            {
                string candidato = linea[(i + 1)..fin].Trim();
                if (PareceRutaDeArchivo(candidato)) return candidato;
                break;
            }
            if (c == '&' || c == ';' || c == '|' || c == '(') break;
        }

        // 2) Token delimitado por espacios u operadores.
        int inicio = 0;
        for (int i = indice - 1; i >= 0; i--)
        {
            char c = linea[i];
            if (char.IsWhiteSpace(c) || c == '"' || c == (char)39 || c == ';' || c == '&' || c == '|' || c == '(')
            {
                inicio = i + 1;
                break;
            }
        }

        string ruta = linea[inicio..fin].Trim().Trim('"', (char)39).Trim();
        return ruta.Length > 0 ? ruta : null;
    }

    private static bool PareceRutaDeArchivo(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return false;
        if (texto.Length > 1 && char.IsLetter(texto[0]) && texto[1] == ':') return true;
        if (texto[0] is '.' or '\\' or '/' or '~' or '$') return true;
        return !texto.Any(char.IsWhiteSpace);
    }

    private static string? DecodificarBase64(string valor)
    {
        try
        {
            byte[] bytes = Convert.FromBase64String(valor);
            if (bytes.Length == 0) return null;
            string texto = Encoding.Unicode.GetString(bytes).TrimEnd((char)0);
            return string.IsNullOrEmpty(texto) ? null : texto;
        }
        catch (FormatException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
