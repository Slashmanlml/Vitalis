namespace Vitalis.Application.DTOs.Reportes;

/// <summary>
/// Reporte de agenda de un período (H-25). Responde las preguntas de gestión
/// de un consultorio, siempre con el período a la vista y comparado con el
/// período anterior de igual duración:
///   ¿cuánto se atendió? ¿cuánto de la agenda se usó? ¿quién no vino o quedó
///   sin cerrar? ¿cuánto se canceló? ¿cuántos pacientes nuevos hubo?
/// </summary>
public class ReporteAgendaDto
{
    public DateOnly Desde { get; set; }
    public DateOnly Hasta { get; set; }
    public DateOnly AnteriorDesde { get; set; }
    public DateOnly AnteriorHasta { get; set; }

    public IndicadoresAgendaDto Actual { get; set; } = new();
    public IndicadoresAgendaDto Anterior { get; set; } = new();

    public List<AgendaPorProfesionalDto> PorProfesional { get; set; } = new();

    /// <summary>Atenciones del período por cobertura (quién paga la consulta).</summary>
    public List<ConteoPorCategoriaDto> AtendidosPorObraSocial { get; set; } = new();

    /// <summary>Turnos dados (no cancelados) por día de la semana, lunes a viernes.</summary>
    public List<ConteoPorCategoriaDto> DemandaPorDia { get; set; } = new();
}

public class IndicadoresAgendaDto
{
    /// <summary>Turnos del período que no se cancelaron.</summary>
    public int TurnosDados { get; set; }
    public int Atendidos { get; set; }

    /// <summary>Pacientes que no vinieron (estado Ausente, lo marca recepción).</summary>
    public int Ausentes { get; set; }

    /// <summary>Turnos ya pasados que nadie cerró: ni atendidos, ni cancelados,
    /// ni marcados ausentes. Es trabajo pendiente de recepción.</summary>
    public int SinAtender { get; set; }
    public int Cancelados { get; set; }

    /// <summary>Turnos dados que todavía no llegaron (período en curso).</summary>
    public int Proximos { get; set; }

    /// <summary>Ausentes / (Atendidos + Ausentes). Null si no hay base.</summary>
    public decimal? TasaAusentismo { get; set; }

    /// <summary>SinAtender / (Atendidos + Ausentes + SinAtender). Null si no hay base.</summary>
    public decimal? TasaSinAtender { get; set; }

    /// <summary>Horarios de la grilla de 30 min en días hábiles, por cada
    /// profesional activo, descontando los bloqueos de agenda.</summary>
    public int HorariosDisponibles { get; set; }

    /// <summary>TurnosDados / HorariosDisponibles. Null si no hay capacidad.</summary>
    public decimal? Ocupacion { get; set; }

    public int PacientesAtendidos { get; set; }

    /// <summary>Pacientes cuya primera atención en el consultorio cae en el período.</summary>
    public int PacientesNuevos { get; set; }
}

public class AgendaPorProfesionalDto
{
    public int ProfesionalId { get; set; }
    public string Profesional { get; set; } = string.Empty;
    public string Especialidad { get; set; } = string.Empty;
    public int TurnosDados { get; set; }
    public int Atendidos { get; set; }
    public int Ausentes { get; set; }
    public int SinAtender { get; set; }
    public int Cancelados { get; set; }
    public int HorariosDisponibles { get; set; }
    public decimal? Ocupacion { get; set; }
}
