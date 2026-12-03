namespace Vitalis.Domain.Constants;

/// <summary>
/// Honorario del profesional por cada consulta atendida, según la cobertura
/// del turno. Antes la tabla estaba escrita dos veces (en la liquidación y en
/// el generador de la demostración), con el riesgo de que difirieran.
///
/// Es una tabla fija del modelo académico: valor de la consulta para la
/// cobertura y porcentaje que recibe el profesional. En un consultorio real
/// saldría del convenio con cada obra social (trabajo futuro).
/// </summary>
public static class TarifasHonorarios
{
    /// <summary>(valor de la consulta, porcentaje del profesional) por código de obra social.</summary>
    private static readonly Dictionary<string, (decimal Valor, decimal Porcentaje)> PorCodigo = new(StringComparer.OrdinalIgnoreCase)
    {
        ["OSDE"] = (3200m, 0.80m),
        ["SM"] = (3200m, 0.80m),
        ["GAL"] = (3200m, 0.80m),
        ["OSECAC"] = (2400m, 0.75m),
        ["IOMA"] = (2400m, 0.75m),
        ["PAMI"] = (2000m, 0.70m)
    };

    /// <summary>Particular y cualquier cobertura sin convenio cargado.</summary>
    public static readonly (decimal Valor, decimal Porcentaje) SinConvenio = (4000m, 0.90m);

    public static decimal HonorarioPorConsulta(string? codigoObraSocial)
    {
        var (valor, porcentaje) = codigoObraSocial != null && PorCodigo.TryGetValue(codigoObraSocial, out var t) ? t : SinConvenio;
        return valor * porcentaje;
    }
}
