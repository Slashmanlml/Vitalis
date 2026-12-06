namespace Vitalis.Application.DTOs.Facturas;

public class FacturaDto
{
    public int Id { get; set; }
    public int PacienteId { get; set; }
    public string PacienteNombre { get; set; } = string.Empty;
    /// <summary>Atención facturada (null en facturas anteriores al vínculo con el turno).</summary>
    public int? TurnoId { get; set; }
    public DateTime? TurnoFechaHora { get; set; }
    public string? ProfesionalNombre { get; set; }
    public int? ObraSocialId { get; set; }
    public string? ObraSocialNombre { get; set; }
    public DateTime Fecha { get; set; }
    public decimal Total { get; set; }
    public string Estado { get; set; } = string.Empty;
    public string? Observaciones { get; set; }
    public List<FacturaDetalleDto> Detalles { get; set; } = new();
    public List<PagoDto> Pagos { get; set; } = new();
}

public class FacturaDetalleDto
{
    public int Id { get; set; }
    public int PrestacionId { get; set; }
    public string PrestacionNombre { get; set; } = string.Empty;
    public int Cantidad { get; set; }
    public decimal PrecioUnitario { get; set; }
    public decimal Subtotal { get; set; }
}

public class PagoDto
{
    public int Id { get; set; }
    public DateTime Fecha { get; set; }
    public string MedioPago { get; set; } = string.Empty;
    public decimal Importe { get; set; }
    public string? Observaciones { get; set; }
}

public class CrearFacturaDto
{
    /// <summary>Turno atendido que se factura. El paciente y la cobertura salen del turno.</summary>
    public int TurnoId { get; set; }
    /// <summary>Se ignora: el paciente es el del turno (AGENTS.md, regla 6).</summary>
    public int PacienteId { get; set; }
    public string? Observaciones { get; set; }
    public List<CrearFacturaDetalleDto> Detalles { get; set; } = new();
}

public class CrearFacturaDetalleDto
{
    public int PrestacionId { get; set; }
    public int Cantidad { get; set; } = 1;
    /// <summary>Se ignora: el precio sale de la prestación cargada en el sistema.</summary>
    public decimal PrecioUnitario { get; set; }
}

/// <summary>Turno atendido que todavía no tiene factura.</summary>
public class TurnoSinFacturarDto
{
    public int TurnoId { get; set; }
    public DateTime FechaHora { get; set; }
    public int PacienteId { get; set; }
    public string PacienteNombre { get; set; } = string.Empty;
    public string ProfesionalNombre { get; set; } = string.Empty;
    public int ObraSocialId { get; set; }
    public string ObraSocialNombre { get; set; } = string.Empty;
    public int ProfesionalId { get; set; }
    public string EspecialidadNombre { get; set; } = string.Empty;
    /// <summary>La consulta de la especialidad del profesional, para proponerla al facturar (06/12).</summary>
    public int? PrestacionSugeridaId { get; set; }
}

public class RegistrarPagoDto
{
    public int FacturaId { get; set; }
    public string MedioPago { get; set; } = string.Empty;
    public decimal Importe { get; set; }
    public string? Observaciones { get; set; }
}
