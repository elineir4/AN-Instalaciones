using System.Globalization;
using System.Text;

namespace Proyecto2026.Server.Reportes;

public sealed class PagoResumenPdfItem
{
    public DateTime FechaPago { get; set; }
    public string Obra { get; set; } = string.Empty;
    public string MedioPago { get; set; } = string.Empty;
    public decimal Monto { get; set; }
}

public static class ResumenPagosPdfBuilder
{
    private static readonly CultureInfo CulturaAr = new("es-AR");
    private const int LogoWidthPx = 229;
    private const int LogoHeightPx = 166;
    private static readonly Lazy<byte[]?> LogoJpegBytes = new(CargarLogoJpeg);

    private static byte[]? CargarLogoJpeg()
    {
        try
        {
            string[] candidatos =
            {
                Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "img", "logo-pdf.jpg"),
                Path.Combine(AppContext.BaseDirectory, "wwwroot", "img", "logo-pdf.jpg")
            };
            foreach (var ruta in candidatos)
            {
                if (File.Exists(ruta))
                    return File.ReadAllBytes(ruta);
            }
        }
        catch { }
        return null;
    }

    public static byte[] Generar(
        string nombreCliente,
        decimal saldoPendiente,
        IReadOnlyList<PagoResumenPdfItem> pagos)
    {
        const int rowsFirstPage = 18;
        const int rowsOtherPages = 24;

        var paginas = new List<List<PagoResumenPdfItem>>();
        if (pagos.Count == 0)
        {
            paginas.Add(new List<PagoResumenPdfItem>());
        }
        else
        {
            int index = 0;
            int firstTake = Math.Min(rowsFirstPage, pagos.Count);
            paginas.Add(pagos.Skip(index).Take(firstTake).ToList());
            index += firstTake;

            while (index < pagos.Count)
            {
                int take = Math.Min(rowsOtherPages, pagos.Count - index);
                paginas.Add(pagos.Skip(index).Take(take).ToList());
                index += take;
            }
        }

        decimal totalAbonado = pagos.Sum(p => p.Monto);
        var fechaEmision = DateTime.Now;
        int totalPaginas = paginas.Count;

        var logoBytes = LogoJpegBytes.Value;
        bool tieneLogo = logoBytes != null && logoBytes.Length > 0;

        var pageStreams = new List<byte[]>(totalPaginas);
        for (int p = 0; p < totalPaginas; p++)
        {
            string contenido = ConstruirContenidoPagina(
                nombreCliente,
                saldoPendiente,
                totalAbonado,
                pagos.Count,
                paginas[p],
                paginaActual: p + 1,
                totalPaginas: totalPaginas,
                esPrimeraPagina: p == 0,
                esUltimaPagina: p == totalPaginas - 1,
                fechaEmision: fechaEmision,
                tieneLogo: tieneLogo);

            pageStreams.Add(Encoding.ASCII.GetBytes(contenido));
        }

        return EnsamblarDocumentoPdf(pageStreams, logoBytes);
    }

    private static string ConstruirContenidoPagina(
        string nombreCliente,
        decimal saldoPendiente,
        decimal totalAbonado,
        int cantidadPagos,
        List<PagoResumenPdfItem> filas,
        int paginaActual,
        int totalPaginas,
        bool esPrimeraPagina,
        bool esUltimaPagina,
        DateTime fechaEmision,
        bool tieneLogo)
    {
        var sb = new StringBuilder(4096);

        // Encabezado superior azul marino compacto (#00162D) con logo
        RectFill(sb, 0, 786, 595, 56, 0.000, 0.086, 0.176);
        if (tieneLogo)
        {
            sb.AppendLine("q 48 0 0 35 40 796.5 cm /Im1 Do Q");
        }
        double tituloX = tieneLogo ? 96 : 40;
        Text(sb, "F2", 14, tituloX, 816, "AN INSTALACIONES", 1, 1, 1);
        Text(sb, "F1", 8.5, tituloX, 801, "Sanitarias y Gas Natural  |  Resumen de Pagos por Cliente", 0.686, 0.784, 0.929);

        string textoEmision = $"Emitido: {fechaEmision:dd/MM/yyyy HH:mm}";
        TextRight(sb, "F1", 8.5, 555, 816, textoEmision, 0.820, 0.880, 0.960, bold: false);
        TextRight(sb, "F1", 8, 555, 801, $"Página {paginaActual} de {totalPaginas}", 0.686, 0.784, 0.929, bold: false);

        double cursorY = 760;

        if (esPrimeraPagina)
        {
            // Caja de datos del cliente y 3 indicadores
            RectFillStroke(sb, 40, 684, 515, 66, 0.969, 0.976, 0.988, 0.886, 0.910, 0.941);

            Text(sb, "F1", 8.5, 54, 732, "CLIENTE", 0.392, 0.455, 0.545);
            Text(sb, "F2", 13.5, 54, 714, Truncar(nombreCliente, 34), 0.059, 0.145, 0.216);
            Text(sb, "F1", 8.5, 54, 697,
                cantidadPagos == 1 ? "1 pago registrado en el historial" : $"{cantidadPagos} pagos registrados en el historial",
                0.392, 0.455, 0.545);

            // Separadores verticales
            Line(sb, 275, 694, 275, 740, 0.886, 0.910, 0.941);
            Line(sb, 415, 694, 415, 740, 0.886, 0.910, 0.941);

            // Total abonado
            Text(sb, "F1", 8.5, 290, 732, "TOTAL ABONADO", 0.392, 0.455, 0.545);
            Text(sb, "F2", 13, 290, 713, FormatearMoneda(totalAbonado), 0.086, 0.502, 0.239);

            // Saldo pendiente actual
            Text(sb, "F1", 8.5, 430, 732, "SALDO PENDIENTE", 0.392, 0.455, 0.545);
            if (saldoPendiente > 0)
            {
                Text(sb, "F2", 13, 430, 713, FormatearMoneda(saldoPendiente), 0.800, 0.145, 0.145);
            }
            else
            {
                Text(sb, "F2", 13, 430, 713, FormatearMoneda(0), 0.086, 0.502, 0.239);
            }

            cursorY = 662;
        }

        // Encabezado de tabla
        Text(sb, "F2", 10.5, 40, cursorY, "Detalle de pagos recibidos", 0.059, 0.145, 0.216);
        cursorY -= 12;

        double headerY = cursorY - 24;
        RectFill(sb, 40, headerY, 515, 24, 0.929, 0.953, 0.976);
        Line(sb, 40, headerY, 555, headerY, 0.820, 0.855, 0.902);

        Text(sb, "F2", 8.5, 50, headerY + 8, "FECHA", 0.278, 0.333, 0.412);
        Text(sb, "F2", 8.5, 145, headerY + 8, "OBRA / CONCEPTO", 0.278, 0.333, 0.412);
        Text(sb, "F2", 8.5, 365, headerY + 8, "MEDIO DE PAGO", 0.278, 0.333, 0.412);
        TextRight(sb, "F2", 8.5, 545, headerY + 8, "MONTO", 0.278, 0.333, 0.412, bold: true);

        double rowTop = headerY;

        if (filas.Count == 0)
        {
            double emptyY = rowTop - 44;
            RectFillStroke(sb, 40, emptyY, 515, 44, 1, 1, 1, 0.886, 0.910, 0.941);
            Text(sb, "F1", 10, 54, emptyY + 17, "Este cliente todavía no registra pagos cargados en el sistema.", 0.392, 0.455, 0.545);
            rowTop = emptyY;
        }
        else
        {
            const double rowHeight = 23;
            for (int i = 0; i < filas.Count; i++)
            {
                var item = filas[i];
                double rowY = rowTop - rowHeight;

                if (i % 2 == 1)
                {
                    RectFill(sb, 40, rowY, 515, rowHeight, 0.976, 0.984, 0.992);
                }

                Line(sb, 40, rowY, 555, rowY, 0.910, 0.929, 0.953);

                string fechaTexto = item.FechaPago.TimeOfDay.TotalSeconds > 0
                    ? item.FechaPago.ToString("dd/MM/yyyy HH:mm")
                    : item.FechaPago.ToString("dd/MM/yyyy");

                Text(sb, "F1", 9, 50, rowY + 7, fechaTexto, 0.118, 0.161, 0.231);
                Text(sb, "F1", 9, 145, rowY + 7, Truncar(item.Obra, 36), 0.118, 0.161, 0.231);
                Text(sb, "F1", 9, 365, rowY + 7, Truncar(item.MedioPago, 18), 0.278, 0.333, 0.412);
                TextRight(sb, "F2", 9.5, 545, rowY + 7, FormatearMoneda(item.Monto), 0.059, 0.145, 0.216, bold: true);

                rowTop = rowY;
            }

            if (esUltimaPagina)
            {
                double totalY = rowTop - 28;
                RectFill(sb, 40, totalY, 515, 28, 0.941, 0.965, 0.988);
                Line(sb, 40, totalY, 555, totalY, 0.780, 0.835, 0.902);
                Text(sb, "F2", 9.5, 50, totalY + 9, "TOTAL ACUMULADO DE PAGOS", 0.059, 0.145, 0.216);
                TextRight(sb, "F2", 10.5, 545, totalY + 9, FormatearMoneda(totalAbonado), 0.086, 0.502, 0.239, bold: true);
            }
        }

        // Pie de página
        Line(sb, 40, 46, 555, 46, 0.886, 0.910, 0.941);
        Text(sb, "F1", 8, 40, 32, "AN Instalaciones - Comprobante informativo de historial de pagos.", 0.455, 0.514, 0.600);
        TextRight(sb, "F1", 8, 555, 32, $"Cliente: {Truncar(nombreCliente, 32)}", 0.455, 0.514, 0.600, bold: false);

        return sb.ToString();
    }

    private static byte[] EnsamblarDocumentoPdf(List<byte[]> pageStreams, byte[]? logoBytes)
    {
        bool tieneLogo = logoBytes != null && logoBytes.Length > 0;
        int firstPageObjId = tieneLogo ? 6 : 5;
        int totalObjects = (tieneLogo ? 5 : 4) + pageStreams.Count * 2;
        var offsets = new long[totalObjects + 1];

        using var ms = new MemoryStream();
        WriteAscii(ms, "%PDF-1.4\n");

        offsets[1] = ms.Position;
        WriteAscii(ms, "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        var kids = new StringBuilder();
        for (int i = 0; i < pageStreams.Count; i++)
        {
            if (i > 0) kids.Append(' ');
            kids.Append($"{firstPageObjId + i * 2} 0 R");
        }

        offsets[2] = ms.Position;
        WriteAscii(ms, $"2 0 obj\n<< /Type /Pages /Kids [{kids}] /Count {pageStreams.Count} >>\nendobj\n");

        offsets[3] = ms.Position;
        WriteAscii(ms, "3 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>\nendobj\n");

        offsets[4] = ms.Position;
        WriteAscii(ms, "4 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>\nendobj\n");

        if (tieneLogo)
        {
            offsets[5] = ms.Position;
            WriteAscii(ms,
                $"5 0 obj\n" +
                $"<< /Type /XObject /Subtype /Image /Width {LogoWidthPx} /Height {LogoHeightPx} " +
                $"/ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {logoBytes!.Length} >>\nstream\n");
            ms.Write(logoBytes, 0, logoBytes.Length);
            WriteAscii(ms, "\nendstream\nendobj\n");
        }

        string xobjResource = tieneLogo ? " /XObject << /Im1 5 0 R >>" : string.Empty;

        for (int i = 0; i < pageStreams.Count; i++)
        {
            int pageObjId = firstPageObjId + i * 2;
            int contentObjId = pageObjId + 1;
            byte[] streamBytes = pageStreams[i];

            offsets[pageObjId] = ms.Position;
            WriteAscii(ms,
                $"{pageObjId} 0 obj\n" +
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] " +
                $"/Resources << /Font << /F1 3 0 R /F2 4 0 R >>{xobjResource} >> " +
                $"/Contents {contentObjId} 0 R >>\n" +
                $"endobj\n");

            offsets[contentObjId] = ms.Position;
            WriteAscii(ms, $"{contentObjId} 0 obj\n<< /Length {streamBytes.Length} >>\nstream\n");
            ms.Write(streamBytes, 0, streamBytes.Length);
            WriteAscii(ms, "\nendstream\nendobj\n");
        }

        long xrefOffset = ms.Position;
        WriteAscii(ms, $"xref\n0 {totalObjects + 1}\n");
        WriteAscii(ms, "0000000000 65535 f \n");
        for (int obj = 1; obj <= totalObjects; obj++)
        {
            WriteAscii(ms, $"{offsets[obj]:0000000000} 00000 n \n");
        }

        WriteAscii(ms,
            $"trailer\n<< /Size {totalObjects + 1} /Root 1 0 R >>\n" +
            $"startxref\n{xrefOffset}\n%%EOF");

        return ms.ToArray();
    }

    private static void WriteAscii(Stream stream, string text)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(text);
        stream.Write(bytes, 0, bytes.Length);
    }

    private static void RectFill(StringBuilder sb, double x, double y, double w, double h, double r, double g, double b)
    {
        sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"q {r:0.###} {g:0.###} {b:0.###} rg {x:0.##} {y:0.##} {w:0.##} {h:0.##} re f Q"));
    }

    private static void RectFillStroke(StringBuilder sb, double x, double y, double w, double h, double fr, double fg, double fb, double sr, double sg, double sbColor)
    {
        sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"q {fr:0.###} {fg:0.###} {fb:0.###} rg {sr:0.###} {sg:0.###} {sbColor:0.###} RG 0.8 w {x:0.##} {y:0.##} {w:0.##} {h:0.##} re B Q"));
    }

    private static void Line(StringBuilder sb, double x1, double y1, double x2, double y2, double r, double g, double b)
    {
        sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"q {r:0.###} {g:0.###} {b:0.###} RG 0.7 w {x1:0.##} {y1:0.##} m {x2:0.##} {y2:0.##} l S Q"));
    }

    private static void Text(StringBuilder sb, string font, double size, double x, double y, string text, double r, double g, double b)
    {
        string escaped = EscapePdfString(text);
        sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"BT /{font} {size:0.##} Tf {r:0.###} {g:0.###} {b:0.###} rg {x:0.##} {y:0.##} Td ({escaped}) Tj ET"));
    }

    private static void TextRight(StringBuilder sb, string font, double size, double rightX, double y, string text, double r, double g, double b, bool bold)
    {
        double approxWidth = EstimarAnchoTexto(text, size, bold);
        Text(sb, font, size, Math.Max(40, rightX - approxWidth), y, text, r, g, b);
    }

    private static double EstimarAnchoTexto(string text, double fontSize, bool bold)
    {
        double factorBase = bold ? 0.56 : 0.52;
        double units = 0;
        foreach (char c in text)
        {
            if (" il.,:;|!I1".Contains(c)) units += 0.29;
            else if ("mwMW@%".Contains(c)) units += 0.82;
            else if (char.IsUpper(c)) units += 0.64;
            else units += factorBase;
        }
        return units * fontSize;
    }

    private static string EscapePdfString(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        var sb = new StringBuilder(input.Length + 16);
        foreach (char c in input)
        {
            if (c == '(' || c == ')' || c == '\\')
            {
                sb.Append('\\').Append(c);
            }
            else if (c >= 32 && c <= 126)
            {
                sb.Append(c);
            }
            else if (c >= 160 && c <= 255)
            {
                // Octal WinAnsi escape (100% ASCII-safe para acentos y ñ/Ñ)
                string octal = Convert.ToString((int)c, 8).PadLeft(3, '0');
                sb.Append('\\').Append(octal);
            }
            else if (c == '–' || c == '—')
            {
                sb.Append('-');
            }
            else
            {
                sb.Append(' ');
            }
        }
        return sb.ToString();
    }

    private static string Truncar(string texto, int max)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "-";
        texto = texto.Trim();
        return texto.Length <= max ? texto : texto[..(max - 3)] + "...";
    }

    private static string FormatearMoneda(decimal monto)
        => "$ " + monto.ToString("N2", CulturaAr);
}
