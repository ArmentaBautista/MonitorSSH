using System.Text.RegularExpressions;

namespace MonitorSSH.Core.Utilidades;

public static class TextoUtil
{
    private static readonly Regex EspaciosMultiples = new(@"\s+", RegexOptions.Compiled);

    /// <summary>Recorta un texto conservando un aviso de truncado.</summary>
    public static string? Recortar(string? texto, int maximo)
    {
        if (texto is null) return null;
        if (maximo <= 0) return string.Empty;
        if (texto.Length <= maximo) return texto;
        return string.Concat(texto.AsSpan(0, maximo), "…[truncado]");
    }

    /// <summary>Colapsa saltos de línea y espacios para descripciones de una sola línea.</summary>
    public static string Resumen(string? texto, int maximo = 300)
    {
        if (string.IsNullOrWhiteSpace(texto)) return string.Empty;
        string limpio = EspaciosMultiples.Replace(texto, " ").Trim();
        if (limpio.Length <= maximo) return limpio;
        return string.Concat(limpio.AsSpan(0, Math.Max(0, maximo - 1)), "…");
    }

    /// <summary>Normaliza el nombre de un proceso agregando la extensión .exe y pasando a minúsculas.</summary>
    public static string NormalizarNombreProceso(string? nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre)) return string.Empty;
        string n = nombre.Trim().ToLowerInvariant();
        if (!n.EndsWith(".exe", StringComparison.Ordinal)) n += ".exe";
        return n;
    }

    /// <summary>Convierte una lista de nombres de proceso en un conjunto normalizado no vacío.</summary>
    public static HashSet<string> NormalizarNombresProcesos(IEnumerable<string>? nombres, IEnumerable<string> respaldo)
    {
        var conjunto = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (nombres is not null)
        {
            foreach (string nombre in nombres)
            {
                string normalizado = NormalizarNombreProceso(nombre);
                if (normalizado.Length > 0) conjunto.Add(normalizado);
            }
        }
        if (conjunto.Count == 0)
        {
            foreach (string nombre in respaldo)
            {
                string normalizado = NormalizarNombreProceso(nombre);
                if (normalizado.Length > 0) conjunto.Add(normalizado);
            }
        }
        return conjunto;
    }
}
