using Vitalis.Application.DTOs.Turnos;

namespace Vitalis.Application.Interfaces;

public interface ITurnoService
{
    Task<IEnumerable<TurnoDto>> ObtenerTodosAsync();

    /// <summary>Turnos de hoy (día de la clínica), con el mismo filtro por rol
    /// que la agenda. Para la sala de espera, que consulta cada pocos segundos.</summary>
    Task<IEnumerable<TurnoDto>> ObtenerDeHoyAsync();

    /// <summary>Lo que muestra la pantalla de la sala (la tele): solo los
    /// pacientes de hoy en espera o en consulta, con nombre y la inicial del
    /// apellido armados en el servidor (H-47).</summary>
    Task<IEnumerable<LlamadoSalaDto>> ObtenerParaPantallaSalaAsync();
    Task<TurnoDto?> ObtenerPorIdAsync(int id);
    Task<TurnoDto> CrearAsync(CrearTurnoDto dto);
    Task<TurnoDto?> EditarAsync(int id, EditarTurnoDto dto);
    Task<bool> EliminarAsync(int id);

    /// <summary>Horarios de un día de la agenda de un profesional y el estado de cada uno.</summary>
    Task<DisponibilidadDiaDto> ObtenerDisponibilidadAsync(int profesionalId, DateOnly fecha, int? pacienteId = null, int? excluirTurnoId = null);
}

