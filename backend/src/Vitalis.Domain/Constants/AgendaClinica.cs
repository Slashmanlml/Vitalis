namespace Vitalis.Domain.Constants;

/// <summary>
/// Reglas de la agenda del consultorio, en un solo lugar.
///
/// Antes el horario se validaba con números sueltos en dos lugares que no
/// coincidían: la pantalla rechazaba un turno a las 20:00 y la API lo aceptaba,
/// y cualquiera de las dos dejaba elegir el minuto (09:47). Un turno fuera de la
/// grilla choca con los dos bloques vecinos (09:15 ocupa 09:00 y 09:30) y la
/// agenda pierde lugares sin que nadie entienda por qué.
///
/// La validación al reservar y el cálculo de horarios libres leen de acá, así
/// lo que la pantalla ofrece y lo que el servidor acepta no pueden separarse.
/// </summary>
public static class AgendaClinica
{
    /// <summary>Duración de un turno y separación mínima entre dos del mismo médico.</summary>
    public const int MinutosPorTurno = 30;

    /// <summary>Primer turno del día (hora de la clínica).</summary>
    public static readonly TimeSpan Apertura = new(8, 0, 0);

    /// <summary>Último turno del día: empieza 19:30 y termina a las 20:00, el cierre.</summary>
    public static readonly TimeSpan UltimoInicio = new(19, 30, 0);

    /// <summary>Código de la "obra social" que usa quien paga la consulta de su bolsillo.</summary>
    public const string CodigoParticular = "PART";

    public static TimeSpan Duracion => TimeSpan.FromMinutes(MinutosPorTurno);

    public static bool EsDiaDeAtencion(DateTime horaClinica) =>
        horaClinica.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

    public static bool EstaEnHorario(TimeSpan hora) => hora >= Apertura && hora <= UltimoInicio;

    /// <summary>El turno empieza en punto o y media, sin segundos sueltos.</summary>
    public static bool EsHorarioDeGrilla(TimeSpan hora) => hora.Ticks % Duracion.Ticks == 0;

    /// <summary>Los horarios de un día de atención: 08:00, 08:30 … 19:30.</summary>
    public static IEnumerable<TimeSpan> HorariosDelDia()
    {
        for (var h = Apertura; h <= UltimoInicio; h += Duracion)
        {
            yield return h;
        }
    }

    /// <summary>Dos turnos chocan si empiezan a menos de un turno de distancia.</summary>
    public static bool SeSuperponen(DateTime a, DateTime b) => (a - b).Duration() < Duracion;
}
