using Vitalis.Application.DTOs.Prescripciones;

namespace Vitalis.Application.Interfaces;

public interface IPrescripcionService
{
    Task<List<PrescripcionDto>> ObtenerPorPacienteAsync(int pacienteId);
    Task<PrescripcionDto?> ObtenerPorIdAsync(int id);
    /// <summary>Últimas recetas emitidas por el médico de la sesión.</summary>
    Task<List<PrescripcionDto>> ObtenerMisRecientesAsync(int cantidad = 20);
    Task<PrescripcionDto> CrearAsync(CrearPrescripcionDto dto);
}
