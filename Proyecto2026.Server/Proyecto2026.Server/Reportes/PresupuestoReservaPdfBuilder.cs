using System.Globalization;
using System.Text;
using Proyecto2026.Shared.DTO;

namespace Proyecto2026.Server.Reportes;

public static class PresupuestoReservaPdfBuilder
{
    private static readonly CultureInfo CulturaAr = new("es-AR");

    private const double PageWidth = 595;
    private const double PageHeight = 842;
    private const double MarginLeft = 62;
    private const double MarginRight = 533;
    private const double TopStart = 768;
    private const double BottomLimit = 64;

    public static byte[] Generar(PresupuestoReservaDTO dto)
    {
        var paginas = new List<StringBuilder>();
        var sb = NuevaPagina(paginas);
        double y = TopStart;

        void AsegurarEspacio(double alturaNecesaria)
        {
            if (y - alturaNecesaria < BottomLimit)
            {
                sb = NuevaPagina(paginas);
                y = TopStart;
            }
        }

        // Lugar y fecha arriba a la derecha (ej. "Córdoba, febrero 2026")
        if (!string.IsNullOrWhiteSpace(dto.LugarFecha))
        {
            TextRight(sb, "F1", 11, MarginRight, y, dto.LugarFecha.Trim(), bold: false);
            y -= 18;
        }

        // Encabezado del presupuesto (Título, Obra, Ubicación)
        if (!string.IsNullOrWhiteSpace(dto.Titulo))
        {
            foreach (var linea in EnvolverTexto(dto.Titulo.Trim(), 11.5, bold: false, MarginRight - MarginLeft))
            {
                AsegurarEspacio(16);
                Text(sb, "F1", 11.5, MarginLeft, y, linea);
                y -= 15.5;
            }
        }

        if (!string.IsNullOrWhiteSpace(dto.Obra))
        {
            foreach (var linea in EnvolverTexto($"Obra: {dto.Obra.Trim()}", 11.5, bold: false, MarginRight - MarginLeft))
            {
                AsegurarEspacio(16);
                Text(sb, "F1", 11.5, MarginLeft, y, linea);
                y -= 15.5;
            }
        }

        if (!string.IsNullOrWhiteSpace(dto.Ubicacion))
        {
            foreach (var linea in EnvolverTexto($"Ubicación: {dto.Ubicacion.Trim()}", 11.5, bold: false, MarginRight - MarginLeft))
            {
                AsegurarEspacio(16);
                Text(sb, "F1", 11.5, MarginLeft, y, linea);
                y -= 15.5;
            }
        }

        y -= 14;

        // Secciones / rubros del presupuesto
        var secciones = dto.Secciones ?? new List<PresupuestoSeccionDTO>();
        foreach (var sec in secciones)
        {
            AsegurarEspacio(75);

            // Título de sección en negrita y subrayado
            if (!string.IsNullOrWhiteSpace(sec.Titulo))
            {
                string tituloSec = sec.Titulo.Trim();
                Text(sb, "F2", 11.5, MarginLeft, y, tituloSec);
                double anchoTitulo = EstimarAnchoTexto(tituloSec, 11.5, bold: true);
                Line(sb, MarginLeft, y - 2, Math.Min(MarginRight, MarginLeft + anchoTitulo), y - 2);
                y -= 16;
            }

            // Subtítulo indentado en negrita
            if (!string.IsNullOrWhiteSpace(sec.Subtitulo))
            {
                double xSub = MarginLeft + 68;
                foreach (var linea in EnvolverTexto(sec.Subtitulo.Trim(), 11, bold: true, MarginRight - xSub))
                {
                    AsegurarEspacio(16);
                    Text(sb, "F2", 11, xSub, y, linea);
                    y -= 15;
                }
            }

            // Líneas de trabajos (una por línea)
            if (!string.IsNullOrWhiteSpace(sec.TrabajosTexto))
            {
                double xItem = MarginLeft + 18;
                var lineasRaw = sec.TrabajosTexto.Replace("\r\n", "\n").Split('\n');
                foreach (var raw in lineasRaw)
                {
                    var item = raw.Trim();
                    if (string.IsNullOrEmpty(item)) continue;

                    foreach (var linea in EnvolverTexto(item, 11, bold: false, MarginRight - xItem))
                    {
                        AsegurarEspacio(15);
                        Text(sb, "F1", 11, xItem, y, linea);
                        y -= 14.5;
                    }
                }
            }

            y -= 8;

            // Línea de total con puntos suspensivos + monto
            if (sec.Monto > 0 || !string.IsNullOrWhiteSpace(sec.EtiquetaTotal))
            {
                AsegurarEspacio(32);
                string etiqueta = string.IsNullOrWhiteSpace(sec.EtiquetaTotal)
                    ? "Total, de mano de obra"
                    : sec.EtiquetaTotal.Trim();
                string montoTexto = FormatearMontoEnteroODecimal(sec.Monto);

                double xMonto = MarginRight - EstimarAnchoTexto(montoTexto, 11.5, bold: true);
                double xInicioPuntos = MarginLeft + EstimarAnchoTexto(etiqueta, 11.5, bold: true) + 4;

                Text(sb, "F2", 11.5, MarginLeft, y, etiqueta);

                if (xMonto - xInicioPuntos > 14)
                {
                    double anchoPunto = EstimarAnchoTexto(".", 11.5, bold: true);
                    int cantPuntos = Math.Max(3, (int)((xMonto - xInicioPuntos - 4) / anchoPunto));
                    string puntos = new string('.', cantPuntos);
                    Text(sb, "F2", 11.5, xInicioPuntos, y, puntos);
                }

                Text(sb, "F2", 11.5, xMonto, y, montoTexto);
                y -= 15.5;
            }

            // Nota de actualización
            if (!string.IsNullOrWhiteSpace(sec.NotaActualizacion))
            {
                foreach (var linea in EnvolverTexto(sec.NotaActualizacion.Trim(), 10.5, bold: true, MarginRight - MarginLeft))
                {
                    AsegurarEspacio(15);
                    Text(sb, "F2", 10.5, MarginLeft, y, linea);
                    y -= 14.5;
                }
            }

            y -= 16;
        }

        // Bloque "Este presupuesto no incluye."
        if (!string.IsNullOrWhiteSpace(dto.NoIncluyeTitulo) || !string.IsNullOrWhiteSpace(dto.NoIncluyeTexto))
        {
            AsegurarEspacio(48);
            if (!string.IsNullOrWhiteSpace(dto.NoIncluyeTitulo))
            {
                Text(sb, "F2", 11, MarginLeft + 10, y, dto.NoIncluyeTitulo.Trim());
                y -= 18;
            }

            if (!string.IsNullOrWhiteSpace(dto.NoIncluyeTexto))
            {
                foreach (var raw in dto.NoIncluyeTexto.Replace("\r\n", "\n").Split('\n'))
                {
                    var item = raw.Trim();
                    if (string.IsNullOrEmpty(item)) continue;
                    foreach (var linea in EnvolverTexto(item, 11, bold: false, MarginRight - MarginLeft))
                    {
                        AsegurarEspacio(15);
                        Text(sb, "F1", 11, MarginLeft, y, linea);
                        y -= 15;
                    }
                }
            }

            y -= 16;
        }

        // Instalador
        if (!string.IsNullOrWhiteSpace(dto.Instalador))
        {
            AsegurarEspacio(24);
            Text(sb, "F1", 11, MarginLeft, y, dto.Instalador.Trim());
            y -= 24;
        }

        // Notas finales (validez y extras)
        if (!string.IsNullOrWhiteSpace(dto.NotaValidez))
        {
            double xNota = MarginLeft + 26;
            foreach (var linea in EnvolverTexto(dto.NotaValidez.Trim(), 10.5, bold: true, MarginRight - xNota))
            {
                AsegurarEspacio(15);
                Text(sb, "F2", 10.5, xNota, y, linea);
                y -= 15;
            }
        }

        if (!string.IsNullOrWhiteSpace(dto.NotaExtras))
        {
            double xExtras = MarginLeft + 16;
            foreach (var linea in EnvolverTexto(dto.NotaExtras.Trim(), 10.5, bold: true, MarginRight - xExtras))
            {
                AsegurarEspacio(15);
                Text(sb, "F2", 10.5, xExtras, y, linea);
                y -= 15;
            }
        }

        var streams = paginas.Select(p => Encoding.ASCII.GetBytes(p.ToString())).ToList();
        return EnsamblarDocumentoPdf(streams);
    }

    private static StringBuilder NuevaPagina(List<StringBuilder> paginas)
    {
        var sb = new StringBuilder(4096);
        paginas.Add(sb);
        return sb;
    }

    private static byte[] EnsamblarDocumentoPdf(List<byte[]> pageStreams)
    {
        int totalObjects = 4 + pageStreams.Count * 2;
        var offsets = new long[totalObjects + 1];

        using var ms = new MemoryStream();
        WriteAscii(ms, "%PDF-1.4\n");

        offsets[1] = ms.Position;
        WriteAscii(ms, "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        var kids = new StringBuilder();
        for (int i = 0; i < pageStreams.Count; i++)
        {
            if (i > 0) kids.Append(' ');
            kids.Append($"{5 + i * 2} 0 R");
        }

        offsets[2] = ms.Position;
        WriteAscii(ms, $"2 0 obj\n<< /Type /Pages /Kids [{kids}] /Count {pageStreams.Count} >>\nendobj\n");

        offsets[3] = ms.Position;
        WriteAscii(ms, "3 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Times-Roman /Encoding /WinAnsiEncoding >>\nendobj\n");

        offsets[4] = ms.Position;
        WriteAscii(ms, "4 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Times-Bold /Encoding /WinAnsiEncoding >>\nendobj\n");

        for (int i = 0; i < pageStreams.Count; i++)
        {
            int pageObjId = 5 + i * 2;
            int contentObjId = pageObjId + 1;
            byte[] streamBytes = pageStreams[i];

            offsets[pageObjId] = ms.Position;
            WriteAscii(ms,
                $"{pageObjId} 0 obj\n" +
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageWidth} {PageHeight}] " +
                $"/Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> " +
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

    private static void Line(StringBuilder sb, double x1, double y1, double x2, double y2)
    {
        sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"q 0 0 0 RG 0.8 w {x1:0.##} {y1:0.##} m {x2:0.##} {y2:0.##} l S Q"));
    }

    private static void Text(StringBuilder sb, string font, double size, double x, double y, string text)
    {
        string escaped = EscapePdfString(text);
        sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"BT /{font} {size:0.##} Tf 0 0 0 rg {x:0.##} {y:0.##} Td ({escaped}) Tj ET"));
    }

    private static void TextRight(StringBuilder sb, string font, double size, double rightX, double y, string text, bool bold)
    {
        double approxWidth = EstimarAnchoTexto(text, size, bold);
        Text(sb, font, size, Math.Max(MarginLeft, rightX - approxWidth), y, text);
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
        double factorBase = bold ? 0.50 : 0.46;
        double units = 0;
        foreach (char c in text)
        {
            if (" il.,:;|!I1'".Contains(c)) units += 0.26;
            else if ("mwMW@%".Contains(c)) units += 0.78;
            else if (char.IsUpper(c)) units += 0.60;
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

    private static string FormatearMontoEnteroODecimal(decimal monto)
    {
        if (monto == Math.Truncate(monto))
            return "$ " + monto.ToString("N0", CulturaAr);
        return "$ " + monto.ToString("N2", CulturaAr);
    }
}
