namespace Vitalis.Application.DTOs.Turnos;

/// <summary>
/// Los horarios de un día de la agenda de un profesional, con el estado de cada
/// uno. Lo calcula el servidor con las mismas reglas que usa al reservar, así la
/// pantalla no ofrece un horario que después se rechaza.
/// </summary>
public class DisponibilidadDiaDto
{
    /// <summary>Día consultado, en formato yyyy-MM-dd (fecha de la clínica).</summary>
    public string Fecha { get; set; } = string.Empty;
    public int ProfesionalId { get; set; }
    public bool DiaDeAtencion { get; set; }
    /// <summary>Por qué no hay horarios, cuando el día no es de atención.</summary>
    public string? Motivo { get; set; }
    public List<HorarioAgendaDto> Horarios { get; set; } = new();
}

public class HorarioAgendaDto
{
    /// <summary>Inicio del turno en UTC: es el valor que se manda al reservar.</summary>
    public DateTime FechaHora { get; set; }
    /// <summary>Hora de la clínica, "HH:mm", para mostrar.</summary>
    public string Hora { get; set; } = string.Empty;
    /// <summary>Uno de <see cref="EstadosHorario"/>.</summary>
    public string Estado { get; set; } = string.Empty;
}

public static class EstadosHorario
{
    public const string Libre = "Libre";
    public const string Ocupado = "Ocupado";
    public const string Bloqueado = "Bloqueado";
    public const string Pasado = "Pasado";
    /// <summary>El médico está libre, pero el paciente ya tiene otro turno a esa hora.</summary>
    public const string PacienteOcupado = "PacienteOcupado";
}
