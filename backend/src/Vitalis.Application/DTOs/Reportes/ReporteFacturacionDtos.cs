namespace Vitalis.Application.DTOs.Reportes;

public class ReporteFacturacionPorPeriodoDto
{
    public DateTime PeriodoDesde { get; set; }
    public DateTime PeriodoHasta { get; set; }
    public decimal TotalFacturado { get; set; }
    public int CantidadFacturas { get; set; }
    public decimal PromedioPorFactura { get; set; }
    public List<FacturacionPorObraSocialItemDto> PorObraSocial { get; set; } = new();
}

public class FacturacionPorObraSocialItemDto
{
    public int? ObraSocialId { get; set; }
    public string ObraSocialNombre { get; set; } = string.Empty;
    public decimal TotalFacturado { get; set; }
    public int CantidadFacturas { get; set; }
    public double PorcentajeDelTotal { get; set; }
}

public class ReporteCobranzasDto
{
    public DateTime PeriodoDesde { get; set; }
    public DateTime PeriodoHasta { get; set; }
    public decimal TotalFacturado { get; set; }
    /// <summary>Caja: todo lo que entró en el período, de facturas de cualquier fecha.</summary>
    public decimal TotalCobrado { get; set; }
    /// <summary>Devengado: lo cobrado (a hoy) de las facturas emitidas en el período.</summary>
    public decimal CobradoDeLoFacturado { get; set; }
    /// <summary>Lo que entró en el período por facturas emitidas antes del período.</summary>
    public decimal CobradoDeFacturasAnteriores { get; set; }
    public decimal SaldoPendiente { get; set; }
    public double TasaCobranzaPorcentaje { get; set; }
    public int CantidadPagos { get; set; }
    public List<CobranzaPorMedioPagoItemDto> PorMedioPago { get; set; } = new();
}

public class CobranzaPorMedioPagoItemDto
{
    public string MedioPago { get; set; } = string.Empty;
    public decimal TotalCobrado { get; set; }
    public int CantidadPagos { get; set; }
    public double PorcentajeDelTotal { get; set; }
}

public class ReporteLiquidacionesPorPeriodoDto
{
    public DateTime PeriodoDesde { get; set; }
    public DateTime PeriodoHasta { get; set; }
    public decimal TotalLiquidado { get; set; }
    public int CantidadLiquidaciones { get; set; }
    public List<LiquidacionProfesionalItemDto> PorProfesional { get; set; } = new();
}

public class LiquidacionProfesionalItemDto
{
    public int ProfesionalId { get; set; }
    public string ProfesionalNombre { get; set; } = string.Empty;
    public string Especialidad { get; set; } = string.Empty;
    public decimal TotalLiquidado { get; set; }
    public int CantidadLiquidaciones { get; set; }
    public string Estado { get; set; } = string.Empty;
    public double PorcentajeDelTotal { get; set; }
}

/// <summary>
/// Informe financiero de un período, con dos lecturas que no se mezclan (H-23):
/// DEVENGADO (lo facturado en el período y cuánto de eso se cobró, a hoy) y
/// CAJA (todo lo que entró en el período, sea de facturas de este período o de
/// anteriores). Los honorarios son los de las liquidaciones cuyo período cae
/// dentro del rango. Conciliación: Facturado = Cobrado de lo facturado + Pendiente.
/// </summary>
public class ResumenFinancieroDto
{
    public DateTime PeriodoDesde { get; set; }
    public DateTime PeriodoHasta { get; set; }

    // Devengado
    public decimal TotalFacturado { get; set; }
    public int CantidadFacturas { get; set; }
    public decimal CobradoDeLoFacturado { get; set; }
    public decimal SaldoPendiente { get; set; }
    public double TasaCobranzaPorcentaje { get; set; }

    // Caja
    public decimal IngresosDeCaja { get; set; }
    public decimal IngresosDeFacturasAnteriores { get; set; }
    public int CantidadPagos { get; set; }

    // Honorarios y resultado
    public decimal TotalLiquidado { get; set; }
    public int CantidadLiquidaciones { get; set; }
    /// <summary>Facturado del período menos honorarios liquidados del período.</summary>
    public decimal ResultadoDelPeriodo { get; set; }
    public int AtencionesSinFacturar { get; set; }

    /// <summary>Compatibilidad: equivale a la caja del período.</summary>
    public decimal TotalCobrado { get; set; }
    /// <summary>Compatibilidad: equivale a ResultadoDelPeriodo.</summary>
    public decimal MargenBruto { get; set; }

    public List<CuentaObraSocialItemDto> PorObraSocial { get; set; } = new();
    public List<FacturacionPorObraSocialItemDto> TopObrasSociales { get; set; } = new();
    public List<CobranzaPorMedioPagoItemDto> MediosPago { get; set; } = new();
    public List<LiquidacionProfesionalItemDto> TopLiquidacionesProfesionales { get; set; } = new();
}

/// <summary>Cuenta de una obra social en el período: lo facturado, lo cobrado y lo que debe.</summary>
public class CuentaObraSocialItemDto
{
    public int? ObraSocialId { get; set; }
    public string ObraSocialNombre { get; set; } = string.Empty;
    public int CantidadFacturas { get; set; }
    public decimal Facturado { get; set; }
    public decimal Cobrado { get; set; }
    public decimal Pendiente { get; set; }
}
