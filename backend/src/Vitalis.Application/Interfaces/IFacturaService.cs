using Vitalis.Application.DTOs.Facturas;

namespace Vitalis.Application.Interfaces;

public interface IFacturaService
{
    Task<List<FacturaDto>> ObtenerTodasAsync();
    Task<List<FacturaDto>> ObtenerPorPacienteAsync(int pacienteId);
    Task<FacturaDto?> ObtenerPorIdAsync(int id);
    Task<FacturaDto> CrearAsync(CrearFacturaDto dto);
    Task<FacturaDto> RegistrarPagoAsync(RegistrarPagoDto dto);
    /// <summary>Turnos atendidos en los últimos <paramref name="dias"/> días que todavía no tienen factura.</summary>
    Task<List<TurnoSinFacturarDto>> ObtenerTurnosSinFacturarAsync(int dias = 60);
}
