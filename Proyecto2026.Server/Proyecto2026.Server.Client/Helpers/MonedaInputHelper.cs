using System.Globalization;
using System.Text;

namespace Proyecto2026.Server.Client.Helpers;

public static class MonedaInputHelper
{
    private static readonly CultureInfo CulturaAr = new("es-AR");

    /// <summary>
    /// Formatea en vivo mientras el usuario escribe:
    /// "40000" -> "40.000" | "1250000,5" -> "1.250.000,5" | "40.000," -> "40.000,"
    /// </summary>
    public static string FormatearMientrasEscribe(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var limpio = new StringBuilder(raw.Length);
        bool yaTieneComa = false;

        foreach (char c in raw)
        {
            if (char.IsDigit(c))
            {
                limpio.Append(c);
            }
            else if (c == ',' && !yaTieneComa)
            {
                limpio.Append(',');
                yaTieneComa = true;
            }
        }

        var texto = limpio.ToString();
        if (string.IsNullOrEmpty(texto))
            return string.Empty;

        string parteEntera;
        string? parteDecimal = null;

        int idxComa = texto.IndexOf(',');
        if (idxComa >= 0)
        {
            parteEntera = texto[..idxComa];
            parteDecimal = texto[(idxComa + 1)..];
            if (parteDecimal.Length > 2)
                parteDecimal = parteDecimal[..2];
        }
        else
        {
            parteEntera = texto;
        }

        // Quitar ceros a la izquierda redundantes (salvo si es solo "0")
        parteEntera = parteEntera.TrimStart('0');
        if (string.IsNullOrEmpty(parteEntera))
            parteEntera = "0";

        string enteraFormateada = InsertarPuntosMiles(parteEntera);

        return parteDecimal != null
            ? $"{enteraFormateada},{parteDecimal}"
            : enteraFormateada;
    }

    /// <summary>
    /// Formatea un decimal ya guardado para mostrarlo en el input ("40.000" o "40.000,50").
    /// </summary>
    public static string FormatearDecimal(decimal valor, bool vacioSiCero = false)
    {
        if (valor <= 0 && vacioSiCero)
            return string.Empty;

        if (valor == Math.Truncate(valor))
            return valor.ToString("#,##0", CulturaAr);

        return valor.ToString("#,##0.##", CulturaAr);
    }

    /// <summary>
    /// Parsea un texto con formato argentino ("40.000,50" o "40.000" o "40000") a decimal.
    /// </summary>
    public static bool TryParse(string? texto, out decimal resultado)
    {
        resultado = 0m;
        if (string.IsNullOrWhiteSpace(texto))
            return false;

        var s = texto.Replace("$", string.Empty).Replace(" ", string.Empty).Trim();
        if (string.IsNullOrEmpty(s))
            return false;

        // Si tiene coma, los puntos son separadores de miles y la coma es decimal
        if (s.Contains(','))
        {
            s = s.Replace(".", string.Empty).Replace(",", ".");
            return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out resultado);
        }

        // Si solo tiene puntos: si algún punto separa grupos de 3 dígitos (ej. "40.000" o "1.250.000"), son miles
        var partes = s.Split('.');
        if (partes.Length > 1 && partes.Skip(1).All(p => p.Length == 3))
        {
            s = s.Replace(".", string.Empty);
        }

        return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out resultado);
    }

    private static string InsertarPuntosMiles(string digitos)
    {
        if (digitos.Length <= 3)
            return digitos;

        var sb = new StringBuilder(digitos.Length + digitos.Length / 3);
        int resto = digitos.Length % 3;
        if (resto > 0)
        {
            sb.Append(digitos, 0, resto);
            if (digitos.Length > resto) sb.Append('.');
        }

        for (int i = resto; i < digitos.Length; i += 3)
        {
            sb.Append(digitos, i, 3);
            if (i + 3 < digitos.Length) sb.Append('.');
        }

        return sb.ToString();
    }
}
