using System.Globalization;
using System.Text;
using Proyecto2026.Shared.DTO;

namespace Proyecto2026.Server.Reportes;

public static class PresupuestoReservaPdfBuilder
{
    private static readonly CultureInfo CulturaAr = new("es-AR");

    private const double PageWidth = 595;
    private const double PageHeight = 842;
    private const double MarginLeft = 40;
    private const double MarginRight = 555;
    private const double ContentWidth = MarginRight - MarginLeft;
    private const double TopAfterHeader = 766;
    private const double BottomLimit = 64;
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

    public static byte[] Generar(PresupuestoReservaDTO dto)
    {
        var secciones = dto.Secciones ?? new List<PresupuestoSeccionDTO>();
        var extras = (dto.TrabajosExtra ?? new List<TrabajoExtraPresupuestoDTO>())
            .Where(e => !string.IsNullOrWhiteSpace(e.Descripcion) || e.Monto > 0)
            .ToList();
        decimal totalExtras = extras.Sum(e => e.Monto);
        decimal totalGeneral = secciones.Sum(s => s.Monto) + totalExtras;
        var paginas = new List<StringBuilder>();

        var sb = NuevaPagina(paginas);
        double y = TopAfterHeader;

        void AsegurarEspacio(double alturaNecesaria)
        {
            if (y - alturaNecesaria < BottomLimit)
            {
                sb = NuevaPagina(paginas);
                y = TopAfterHeader;
            }
        }

        // Tarjeta superior (Obra / Ubicación / Total Presupuestado) - igual a Saldos Pendientes
        double cardHeight = 76;
        double cardBottom = y - cardHeight;
        RectFillStroke(sb, MarginLeft, cardBottom, ContentWidth, cardHeight,
            0.969, 0.976, 0.988, 0.886, 0.910, 0.941);

        Text(sb, "F1", 8.5, MarginLeft + 14, cardBottom + 56, "OBRA / PRESUPUESTO", 0.392, 0.455, 0.545);
        string obraTexto = !string.IsNullOrWhiteSpace(dto.Obra) ? dto.Obra.Trim() : "Presupuesto de obra";
        Text(sb, "F2", 13.5, MarginLeft + 14, cardBottom + 38, Truncar(obraTexto, 38), 0.059, 0.145, 0.216);

        string subtituloCard = !string.IsNullOrWhiteSpace(dto.Ubicacion)
            ? $"Ubicación: {dto.Ubicacion.Trim()}"
            : (!string.IsNullOrWhiteSpace(dto.Titulo) ? dto.Titulo.Trim() : "Sanitarias y Gas Natural");
        Text(sb, "F1", 8.5, MarginLeft + 14, cardBottom + 22, Truncar(subtituloCard, 56), 0.392, 0.455, 0.545);

        if (!string.IsNullOrWhiteSpace(dto.Ubicacion) && !string.IsNullOrWhiteSpace(dto.Titulo))
        {
            Text(sb, "F1", 8, MarginLeft + 14, cardBottom + 9, Truncar(dto.Titulo.Trim(), 58), 0.455, 0.514, 0.600);
        }

        // Separador vertical y Total Presupuestado a la derecha
        double divX = 388;
        Line(sb, divX, cardBottom + 10, divX, cardBottom + cardHeight - 10, 0.886, 0.910, 0.941);

        Text(sb, "F1", 8.5, divX + 14, cardBottom + 56, "TOTAL PRESUPUESTADO", 0.392, 0.455, 0.545);
        Text(sb, "F2", 14, divX + 14, cardBottom + 36, FormatearMoneda(totalGeneral), 0.086, 0.502, 0.239);
        Text(sb, "F1", 8.5, divX + 14, cardBottom + 18,
            secciones.Count == 1 ? "1 rubro presupuestado" : $"{secciones.Count} rubros presupuestados",
            0.392, 0.455, 0.545);

        y = cardBottom - 22;

        // Secciones de trabajos
        foreach (var sec in secciones)
        {
            AsegurarEspacio(88);

            // Cabecera de sección estilo tabla de Saldos Pendientes
            double headerH = 26;
            double headerY = y - headerH;
            RectFill(sb, MarginLeft, headerY, ContentWidth, headerH, 0.929, 0.953, 0.976);
            Line(sb, MarginLeft, headerY, MarginRight, headerY, 0.820, 0.855, 0.902);

            string tituloSec = !string.IsNullOrWhiteSpace(sec.Titulo) ? sec.Titulo.Trim() : "Detalle de trabajos";
            Text(sb, "F2", 10, MarginLeft + 10, headerY + 9, Truncar(tituloSec, 52), 0.059, 0.145, 0.216);

            if (sec.Monto > 0)
            {
                TextRight(sb, "F2", 10, MarginRight - 10, headerY + 9, FormatearMoneda(sec.Monto), 0.059, 0.145, 0.216, bold: true);
            }

            y = headerY;

            // Subtítulo opcional de la sección
            if (!string.IsNullOrWhiteSpace(sec.Subtitulo))
            {
                var lineasSub = EnvolverTexto(sec.Subtitulo.Trim(), 8.5, bold: true, ContentWidth - 24);
                double subH = lineasSub.Count * 12 + 10;
                AsegurarEspacio(subH);
                double subY = y - subH;
                RectFill(sb, MarginLeft, subY, ContentWidth, subH, 0.976, 0.984, 0.992);
                Line(sb, MarginLeft, subY, MarginRight, subY, 0.910, 0.929, 0.953);

                double ty = y - 14;
                foreach (var l in lineasSub)
                {
                    Text(sb, "F2", 8.5, MarginLeft + 12, ty, l, 0.278, 0.333, 0.412);
                    ty -= 12;
                }
                y = subY;
            }

            // Filas de trabajos incluidos
            var items = (sec.TrabajosTexto ?? string.Empty)
                .Replace("\r\n", "\n")
                .Split('\n')
                .Select(x => x.Trim())
                .Where(x => !string.IsNullOrEmpty(x))
                .ToList();

            for (int i = 0; i < items.Count; i++)
            {
                var lineas = EnvolverTexto($"-  {items[i]}", 9.5, bold: false, ContentWidth - 28);
                double rowH = Math.Max(21, lineas.Count * 13 + 8);
                AsegurarEspacio(rowH);
                double rowY = y - rowH;

                if (i % 2 == 1)
                {
                    RectFill(sb, MarginLeft, rowY, ContentWidth, rowH, 0.980, 0.988, 0.996);
                }

                Line(sb, MarginLeft, rowY, MarginRight, rowY, 0.910, 0.929, 0.953);

                double ty = y - 14;
                foreach (var l in lineas)
                {
                    Text(sb, "F1", 9.5, MarginLeft + 14, ty, l, 0.118, 0.161, 0.231);
                    ty -= 13;
                }
                y = rowY;
            }

            // Fila de subtotal de la sección
            if (sec.Monto > 0 || !string.IsNullOrWhiteSpace(sec.EtiquetaTotal))
            {
                AsegurarEspacio(26);
                double subTotY = y - 24;
                RectFill(sb, MarginLeft, subTotY, ContentWidth, 24, 0.949, 0.969, 0.988);
                Line(sb, MarginLeft, subTotY, MarginRight, subTotY, 0.820, 0.855, 0.902);

                string etiqueta = !string.IsNullOrWhiteSpace(sec.EtiquetaTotal)
                    ? sec.EtiquetaTotal.Trim()
                    : "Total de mano de obra";
                Text(sb, "F2", 9, MarginLeft + 12, subTotY + 8, Truncar(etiqueta, 56), 0.118, 0.161, 0.231);
                TextRight(sb, "F2", 9.5, MarginRight - 10, subTotY + 8, FormatearMoneda(sec.Monto), 0.086, 0.502, 0.239, bold: true);
                y = subTotY;
            }

            // Nota de actualización
            if (!string.IsNullOrWhiteSpace(sec.NotaActualizacion))
            {
                var lineasNota = EnvolverTexto(sec.NotaActualizacion.Trim(), 8.5, bold: false, ContentWidth - 16);
                AsegurarEspacio(lineasNota.Count * 12 + 8);
                y -= 12;
                foreach (var l in lineasNota)
                {
                    Text(sb, "F1", 8.5, MarginLeft + 4, y, l, 0.392, 0.455, 0.545);
                    y -= 12;
                }
            }

            y -= 14;
        }

        // Secci�n dedicada de Trabajos Extra (si hay alguno)
        if (extras.Count > 0)
        {
            AsegurarEspacio(70);
            double extraHeaderH = 26;
            double extraHeaderY = y - extraHeaderH;
            RectFill(sb, MarginLeft, extraHeaderY, ContentWidth, extraHeaderH, 0.996, 0.953, 0.780);
            Line(sb, MarginLeft, extraHeaderY, MarginRight, extraHeaderY, 0.961, 0.620, 0.043);
            Text(sb, "F2", 10, MarginLeft + 10, extraHeaderY + 9, "TRABAJOS EXTRA", 0.573, 0.251, 0.055);
            TextRight(sb, "F2", 10, MarginRight - 10, extraHeaderY + 9, FormatearMoneda(totalExtras), 0.573, 0.251, 0.055, bold: true);
            y = extraHeaderY;

            for (int i = 0; i < extras.Count; i++)
            {
                var ex = extras[i];
                string desc = !string.IsNullOrWhiteSpace(ex.Descripcion) ? ex.Descripcion.Trim() : $"Trabajo extra #{i + 1}";
                var lineas = EnvolverTexto($"+  {desc}", 9.5, bold: false, ContentWidth - 130);
                double rowH = Math.Max(22, lineas.Count * 13 + 8);
                AsegurarEspacio(rowH);
                double rowY = y - rowH;

                if (i % 2 == 1)
                    RectFill(sb, MarginLeft, rowY, ContentWidth, rowH, 0.996, 0.988, 0.960);

                Line(sb, MarginLeft, rowY, MarginRight, rowY, 0.910, 0.929, 0.953);

                double ty = y - 14;
                foreach (var l in lineas)
                {
                    Text(sb, "F1", 9.5, MarginLeft + 14, ty, l, 0.118, 0.161, 0.231);
                    ty -= 13;
                }
                TextRight(sb, "F2", 9.5, MarginRight - 10, rowY + (rowH / 2) - 3, FormatearMoneda(ex.Monto), 0.059, 0.145, 0.216, bold: true);
                y = rowY;
            }

            AsegurarEspacio(26);
            double subExtraY = y - 24;
            RectFill(sb, MarginLeft, subExtraY, ContentWidth, 24, 0.996, 0.973, 0.890);
            Line(sb, MarginLeft, subExtraY, MarginRight, subExtraY, 0.961, 0.620, 0.043);
            Text(sb, "F2", 9, MarginLeft + 12, subExtraY + 8, "Subtotal trabajos extra", 0.573, 0.251, 0.055);
            TextRight(sb, "F2", 9.5, MarginRight - 10, subExtraY + 8, FormatearMoneda(totalExtras), 0.573, 0.251, 0.055, bold: true);
            y = subExtraY - 14;
        }

        
        if (secciones.Count > 0)
        {
            AsegurarEspacio(36);
            double totalY = y - 28;
            RectFill(sb, MarginLeft, totalY, ContentWidth, 28, 0.941, 0.965, 0.988);
            Line(sb, MarginLeft, totalY, MarginRight, totalY, 0.780, 0.835, 0.902);
            Line(sb, MarginLeft, totalY + 28, MarginRight, totalY + 28, 0.780, 0.835, 0.902);
            Text(sb, "F2", 10, MarginLeft + 12, totalY + 10, "TOTAL GENERAL DEL PRESUPUESTO", 0.059, 0.145, 0.216);
            TextRight(sb, "F2", 11, MarginRight - 10, totalY + 10, FormatearMoneda(totalGeneral), 0.086, 0.502, 0.239, bold: true);
            y = totalY - 18;
        }

        // Caja final: No incluye + Instalador + Notas
        var lineasBox = new List<(string Texto, bool Bold, bool Destacado)>();

        if (!string.IsNullOrWhiteSpace(dto.NoIncluyeTitulo))
            lineasBox.Add((dto.NoIncluyeTitulo.Trim(), true, false));

        if (!string.IsNullOrWhiteSpace(dto.NoIncluyeTexto))
        {
            foreach (var raw in dto.NoIncluyeTexto.Replace("\r\n", "\n").Split('\n'))
            {
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    foreach (var l in EnvolverTexto(raw.Trim(), 9, false, ContentWidth - 28))
                        lineasBox.Add((l, false, false));
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(dto.Instalador))
        {
            if (lineasBox.Count > 0) lineasBox.Add(("", false, false));
            lineasBox.Add((dto.Instalador.Trim(), true, true));
        }

        if (!string.IsNullOrWhiteSpace(dto.NotaValidez) || !string.IsNullOrWhiteSpace(dto.NotaExtras))
        {
            if (lineasBox.Count > 0) lineasBox.Add(("", false, false));
            if (!string.IsNullOrWhiteSpace(dto.NotaValidez))
            {
                foreach (var l in EnvolverTexto(dto.NotaValidez.Trim(), 8.5, true, ContentWidth - 28))
                    lineasBox.Add((l, true, false));
            }
            if (!string.IsNullOrWhiteSpace(dto.NotaExtras))
            {
                foreach (var l in EnvolverTexto(dto.NotaExtras.Trim(), 8.5, false, ContentWidth - 28))
                    lineasBox.Add((l, false, false));
            }
        }

        if (lineasBox.Count > 0)
        {
            double boxH = lineasBox.Sum(x => string.IsNullOrEmpty(x.Texto) ? 7.0 : 13.5) + 20;
            AsegurarEspacio(boxH + 6);
            double boxY = y - boxH;
            RectFillStroke(sb, MarginLeft, boxY, ContentWidth, boxH,
                0.969, 0.976, 0.988, 0.886, 0.910, 0.941);

            double ty = y - 16;
            foreach (var (texto, bold, destacado) in lineasBox)
            {
                if (string.IsNullOrEmpty(texto))
                {
                    ty -= 7;
                    continue;
                }

                if (destacado)
                    Text(sb, "F2", 9.5, MarginLeft + 14, ty, texto, 0.059, 0.145, 0.216);
                else if (bold)
                    Text(sb, "F2", 8.8, MarginLeft + 14, ty, texto, 0.118, 0.161, 0.231);
                else
                    Text(sb, "F1", 8.8, MarginLeft + 14, ty, texto, 0.278, 0.333, 0.412);

                ty -= 13.5;
            }
        }

        // Agregar encabezado azul marino y pie de página a todas las páginas
        int totalPaginas = paginas.Count;
        string lugarFecha = !string.IsNullOrWhiteSpace(dto.LugarFecha)
            ? dto.LugarFecha.Trim()
            : $"Emitido: {DateTime.Now:dd/MM/yyyy}";
        string pieObra = !string.IsNullOrWhiteSpace(dto.Obra) ? dto.Obra.Trim() : "Presupuesto";

        var logoBytes = LogoJpegBytes.Value;
        bool tieneLogo = logoBytes != null && logoBytes.Length > 0;
        double tituloX = tieneLogo ? MarginLeft + 56 : MarginLeft;

        var streams = new List<byte[]>(totalPaginas);
        for (int i = 0; i < totalPaginas; i++)
        {
            var headerFooter = new StringBuilder(1024);

            // Encabezado azul marino compacto (#00162D) con logo
            RectFill(headerFooter, 0, 786, PageWidth, 56, 0.000, 0.086, 0.176);
            if (tieneLogo)
            {
                headerFooter.AppendLine("q 48 0 0 35 40 796.5 cm /Im1 Do Q");
            }
            Text(headerFooter, "F2", 14, tituloX, 816, "AN INSTALACIONES", 1, 1, 1);
            Text(headerFooter, "F1", 8.5, tituloX, 801, "Sanitarias y Gas Natural  |  Presupuesto de Obra", 0.686, 0.784, 0.929);

            TextRight(headerFooter, "F1", 8.5, MarginRight, 816, lugarFecha, 0.820, 0.880, 0.960, bold: false);
            TextRight(headerFooter, "F1", 8, MarginRight, 801, $"Página {i + 1} de {totalPaginas}", 0.686, 0.784, 0.929, bold: false);

            // Pie de página
            Line(headerFooter, MarginLeft, 46, MarginRight, 46, 0.886, 0.910, 0.941);
            Text(headerFooter, "F1", 8, MarginLeft, 32, "AN Instalaciones - Presupuesto informativo de obra.", 0.455, 0.514, 0.600);
            TextRight(headerFooter, "F1", 8, MarginRight, 32, $"Obra: {Truncar(pieObra, 36)}", 0.455, 0.514, 0.600, bold: false);

            headerFooter.Append(paginas[i]);
            streams.Add(Encoding.ASCII.GetBytes(headerFooter.ToString()));
        }

        return EnsamblarDocumentoPdf(streams, logoBytes);
    }

    private static StringBuilder NuevaPagina(List<StringBuilder> paginas)
    {
        var sb = new StringBuilder(4096);
        paginas.Add(sb);
        return sb;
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
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageWidth} {PageHeight}] " +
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
        sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"q {r:0.###} {g:0.###} {b:0.###} rg {x:0.##} {y:0.##} {w:0.##} {h:0.##} re f Q"));
    }

    private static void RectFillStroke(StringBuilder sb, double x, double y, double w, double h,
        double fr, double fg, double fb, double sr, double sg, double sbColor)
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
        Text(sb, font, size, Math.Max(MarginLeft, rightX - approxWidth), y, text, r, g, b);
    }

    private static List<string> EnvolverTexto(string texto, double fontSize, bool bold, double maxAncho)
    {
        var resultado = new List<string>();
        if (string.IsNullOrWhiteSpace(texto)) return resultado;

        var palabras = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var lineaActual = new StringBuilder();

        foreach (var palabra in palabras)
        {
            string candidato = lineaActual.Length == 0 ? palabra : $"{lineaActual} {palabra}";
            if (EstimarAnchoTexto(candidato, fontSize, bold) <= maxAncho || lineaActual.Length == 0)
            {
                lineaActual.Clear();
                lineaActual.Append(candidato);
            }
            else
            {
                resultado.Add(lineaActual.ToString());
                lineaActual.Clear();
                lineaActual.Append(palabra);
            }
        }

        if (lineaActual.Length > 0)
            resultado.Add(lineaActual.ToString());

        return resultado;
    }

    private static double EstimarAnchoTexto(string text, double fontSize, bool bold)
    {
        double factorBase = bold ? 0.56 : 0.52;
        double units = 0;
        foreach (char c in text)
        {
            if (" il.,:;|!I1'".Contains(c)) units += 0.29;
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
                sb.Append('\\').Append(c);
            else if (c >= 32 && c <= 126)
                sb.Append(c);
            else if (c >= 160 && c <= 255)
                sb.Append('\\').Append(Convert.ToString((int)c, 8).PadLeft(3, '0'));
            else if (c == '–' || c == '—')
                sb.Append('-');
            else
                sb.Append(' ');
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
