namespace Vitalis.Domain.Constants;

/// <summary>
/// Prestaciones de un consultorio de varias especialidades (06/12, pedido de
/// José: "cada atención tiene que facturarse con su prestación, y poder sumar
/// otros servicios"). Una factura ya admitía varios renglones; lo que faltaba
/// era un catálogo con la consulta de cada especialidad y las prácticas que
/// se suman (estudios, curaciones, aplicaciones).
///
/// La relación especialidad → consulta vive acá por convención de código, sin
/// columna nueva en la base: si un consultorio real necesitara configurarla,
/// sería una tabla de vínculo (trabajo futuro).
/// </summary>
public static class CatalogoPrestaciones
{
    public const string ConsultaGeneral = "CONS-GEN";

    public sealed record Item(string Codigo, string Nombre, decimal Importe);

    /// <summary>Consulta propia de cada especialidad (por nombre de la especialidad).</summary>
    public static readonly IReadOnlyDictionary<string, string> ConsultaPorEspecialidad =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Clínica Médica"] = ConsultaGeneral,
            ["Cardiología"] = "CONS-CAR",
            ["Pediatría"] = "CONS-PED",
            ["Dermatología"] = "CONS-DER",
            ["Traumatología"] = "CONS-TRA",
            ["Oftalmología"] = "CONS-OFT",
        };

    /// <summary>
    /// Catálogo de demostración: consultas por especialidad y prácticas adicionales,
    /// con valores particulares de referencia estimados a diciembre de 2026
    /// (consulta particular de clínica médica entre $25.000 y $90.000 según
    /// relevamientos de mayo de 2026; se tomó un valor medio y se ajustó por
    /// especialidad). No es un nomenclador oficial: cada consultorio fija el suyo.
    /// </summary>
    public static readonly IReadOnlyList<Item> Demostracion =
    [
        new(ConsultaGeneral, "Consulta de clínica médica", 45000m),
        new("CONS-CAR", "Consulta cardiológica", 60000m),
        new("CONS-PED", "Consulta pediátrica", 45000m),
        new("CONS-DER", "Consulta dermatológica", 55000m),
        new("CONS-TRA", "Consulta traumatológica", 55000m),
        new("CONS-OFT", "Consulta oftalmológica", 55000m),
        new("ECG", "Electrocardiograma (ECG)", 25000m),
        new("ERGO", "Ergometría", 75000m),
        new("RX-TORAX", "Radiografía de tórax", 35000m),
        new("ECO-ABD", "Ecografía abdominal", 60000m),
        new("LAB-COMP", "Análisis clínicos completos", 70000m),
        new("LAB-HEMO", "Hemograma", 12000m),
        new("LAB-GLU", "Glucemia", 6000m),
        new("FONDO-OJO", "Fondo de ojo", 25000m),
        new("TONOMETRIA", "Tonometría", 18000m),
        new("CRIOTERAPIA", "Crioterapia dermatológica", 40000m),
        new("YESO", "Inmovilización con yeso", 50000m),
        new("NEBULIZACION", "Nebulización", 10000m),
        new("INYECTABLE", "Aplicación de inyectable", 6000m),
        new("CURACION", "Curación simple", 12000m),
    ];

    /// <summary>Prácticas que suelen sumarse a la consulta de cada especialidad (para la demostración).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> PracticasPorEspecialidad =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["Clínica Médica"] = ["LAB-HEMO", "LAB-GLU", "LAB-COMP", "INYECTABLE"],
            ["Cardiología"] = ["ECG", "ERGO"],
            ["Pediatría"] = ["NEBULIZACION", "LAB-HEMO"],
            ["Dermatología"] = ["CRIOTERAPIA", "CURACION"],
            ["Traumatología"] = ["RX-TORAX", "YESO", "INYECTABLE"],
            ["Oftalmología"] = ["FONDO-OJO", "TONOMETRIA"],
        };

    /// <summary>Código de la consulta que corresponde a la especialidad (la general si no hay una propia).</summary>
    public static string ConsultaDe(string? especialidad) =>
        especialidad != null && ConsultaPorEspecialidad.TryGetValue(especialidad, out var codigo) ? codigo : ConsultaGeneral;
}
