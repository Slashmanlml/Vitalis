namespace Vitalis.Domain.Entities;

public class Factura
{
    public int Id { get; set; }
    public int PacienteId { get; set; }
    public Paciente Paciente { get; set; } = null!;

    /// <summary>
    /// Atención que se factura. Toda factura nueva nace de un turno atendido, y
    /// un turno se factura una sola vez (índice único). Las facturas anteriores
    /// a este vínculo pueden no tenerlo (H-41).
    /// </summary>
    public int? TurnoId { get; set; }
    public Turno? Turno { get; set; }

    /// <summary>Cobertura a la que se factura: la del turno al momento de emitir.</summary>
    public int? ObraSocialId { get; set; }
    public ObraSocial? ObraSocial { get; set; }
    public DateTime Fecha { get; set; }
    public decimal Total { get; set; }
    public string Estado { get; set; } = "Pendiente";
    public string? Observaciones { get; set; }
    public List<FacturaDetalle> Detalles { get; set; } = new();
    public List<Pago> Pagos { get; set; } = new();
}
