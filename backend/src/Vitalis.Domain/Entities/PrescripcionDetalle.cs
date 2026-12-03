namespace Vitalis.Domain.Entities;

public class PrescripcionDetalle
{
    public int Id { get; set; }
    public int PrescripcionId { get; set; }
    public Prescripcion Prescripcion { get; set; } = null!;
    public int MedicamentoId { get; set; }
    public Medicamento Medicamento { get; set; } = null!;
    public string Dosis { get; set; } = string.Empty;
    public string Frecuencia { get; set; } = string.Empty;
    public string Duracion { get; set; } = string.Empty;
    public string? Indicaciones { get; set; }

    /// <summary>
    /// Cantidad de envases a dispensar. La normativa de receta electrónica
    /// (Ley 27.553, Res. 2214/2025) pide la cantidad de unidades del tratamiento.
    /// Opcional: las recetas anteriores a este campo no la tienen.
    /// </summary>
    public int? Cantidad { get; set; }
}
