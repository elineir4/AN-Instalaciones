namespace Proyecto2026.Shared.DTO;

public class PresupuestoReservaDTO
{
    public string LugarFecha { get; set; } = string.Empty;
    public string Titulo { get; set; } = "Presupuesto de instalaciones (colocación de artefactos)";
    public string Obra { get; set; } = string.Empty;
    public string Ubicacion { get; set; } = string.Empty;
    public List<PresupuestoSeccionDTO> Secciones { get; set; } = new();
    public string NoIncluyeTitulo { get; set; } = "Este presupuesto no incluye.";
    public string NoIncluyeTexto { get; set; } = "* Materiales";
    public string Instalador { get; set; } = "Instalador: Antonio Neira Te: 3512956666";
    public string NotaValidez { get; set; } = "NOTA: Este presupuesto tiene una validez de 30 días.";
    public string NotaExtras { get; set; } = "Todo trabajo que se realice que no esté, se considerará extras siendo presupuestado aparte.";
    
    public List<TrabajoExtraPresupuestoDTO> TrabajosExtra { get; set; } = new();
}

public class PresupuestoSeccionDTO
{
    public string Titulo { get; set; } = string.Empty;
    public string Subtitulo { get; set; } = "Se realizarán los siguientes trabajos por vivienda.";
    public string TrabajosTexto { get; set; } = string.Empty;
    public string EtiquetaTotal { get; set; } = "Total, de mano de obra por vivienda";
    public decimal Monto { get; set; }
    public string NotaActualizacion { get; set; } = "(Este precio será actualizado por el índice del costo de la construcción)";
}

public class TrabajoExtraPresupuestoDTO
{
    public string Descripcion { get; set; } = string.Empty;
    public decimal Monto { get; set; }
}