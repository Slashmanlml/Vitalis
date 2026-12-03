namespace Vitalis.Application.DTOs.Consultas;

/// <summary>
/// Una apertura de la historia clínica de un paciente: quién y cuándo. Es la
/// constancia que pide la Ley 26.529 (art. 13, acceso restringido y trazable)
/// y la Ley 27.706 (responsabilidad y no repudio). No incluye contenido clínico.
/// </summary>
public class AccesoHistoriaDto
{
    public string Usuario { get; set; } = string.Empty;
    public DateTime Fecha { get; set; }

    /// <summary>Qué se leyó en esa apertura: consultas, recetas, alergias, antecedentes.</summary>
    public List<string> Que { get; set; } = new();
}
