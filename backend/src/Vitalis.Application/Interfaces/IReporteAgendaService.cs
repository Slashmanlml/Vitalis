using Vitalis.Application.DTOs.Reportes;

namespace Vitalis.Application.Interfaces;

public interface IReporteAgendaService
{
    /// <summary>Reporte de agenda entre dos días de la clínica (inclusive).</summary>
    Task<ReporteAgendaDto> ObtenerAsync(DateOnly desde, DateOnly hasta, CancellationToken ct = default);
}
