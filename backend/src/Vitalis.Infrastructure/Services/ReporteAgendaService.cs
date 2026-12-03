using Microsoft.EntityFrameworkCore;
using Vitalis.Application.DTOs.Reportes;
using Vitalis.Application.Interfaces;
using Vitalis.Domain.Constants;
using Vitalis.Infrastructure.Data;
using Vitalis.Domain.Exceptions;

namespace Vitalis.Infrastructure.Services;

/// <summary>
/// Reporte de agenda por período (H-25). Las fechas son días DE LA CLÍNICA:
/// "del 1 al 30 de noviembre" va de las 00:00 del 1 a las 00:00 del 1 de
/// diciembre, hora de la clínica, convertidas a UTC con <see cref="IRelojClinica"/>.
/// </summary>
public class ReporteAgendaService : IReporteAgendaService
{
    private readonly VitalisDbContext _context;
    private readonly IRelojClinica _reloj;

    public ReporteAgendaService(VitalisDbContext context, IRelojClinica reloj)
    {
        _context = context;
        _reloj = reloj;
    }

    private const int MaximoDeDias = 366;

    public async Task<ReporteAgendaDto> ObtenerAsync(DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        if (hasta < desde)
            throw new ValidationException("La fecha \"hasta\" no puede ser anterior a \"desde\".");
        var dias = hasta.DayNumber - desde.DayNumber + 1;
        if (dias > MaximoDeDias)
            throw new ValidationException("El período no puede superar un año.");

        var anteriorHasta = desde.AddDays(-1);
        var anteriorDesde = anteriorHasta.AddDays(-(dias - 1));

        var profesionales = await _context.Profesionales.AsNoTracking()
            .Where(p => p.Activo)
            .Select(p => new { p.Id, Nombre = p.Nombre + " " + p.Apellido, Especialidad = p.Especialidad != null ? p.Especialidad.Nombre : "" })
            .ToListAsync(ct);

        var actual = await CalcularAsync(desde, hasta, profesionales.Select(p => p.Id).ToList(), ct);
        var anterior = await CalcularAsync(anteriorDesde, anteriorHasta, profesionales.Select(p => p.Id).ToList(), ct);

        var dto = new ReporteAgendaDto
        {
            Desde = desde, Hasta = hasta, AnteriorDesde = anteriorDesde, AnteriorHasta = anteriorHasta,
            Actual = actual.Indicadores,
            Anterior = anterior.Indicadores,
            AtendidosPorObraSocial = actual.Turnos
                .Where(t => t.Estado == EstadosTurno.Atendido)
                .GroupBy(t => t.ObraSocial)
                .Select(g => new ConteoPorCategoriaDto { Etiqueta = g.Key, Cantidad = g.Count() })
                .OrderByDescending(c => c.Cantidad).ToList(),
            DemandaPorDia = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday }
                .Select(d => new ConteoPorCategoriaDto
                {
                    Etiqueta = NombreDia(d),
                    Cantidad = actual.Turnos.Count(t => t.Estado != EstadosTurno.Cancelado && t.HoraClinica.DayOfWeek == d)
                }).ToList()
        };

        foreach (var p in profesionales)
        {
            var suyos = actual.Turnos.Where(t => t.ProfesionalId == p.Id).ToList();
            var capacidad = actual.CapacidadPorProfesional.GetValueOrDefault(p.Id);
            var dados = suyos.Count(t => t.Estado != EstadosTurno.Cancelado);
            if (dados == 0 && suyos.Count == 0) continue;
            dto.PorProfesional.Add(new AgendaPorProfesionalDto
            {
                ProfesionalId = p.Id,
                Profesional = p.Nombre,
                Especialidad = p.Especialidad,
                TurnosDados = dados,
                Atendidos = suyos.Count(t => t.Estado == EstadosTurno.Atendido),
                Ausentes = suyos.Count(t => t.Estado == EstadosTurno.Ausente),
                SinAtender = suyos.Count(t => EsSinAtender(t, actual.AhoraUtc)),
                Cancelados = suyos.Count(t => t.Estado == EstadosTurno.Cancelado),
                HorariosDisponibles = capacidad,
                Ocupacion = capacidad > 0 ? Math.Round((decimal)dados / capacidad, 4) : null
            });
        }
        dto.PorProfesional = dto.PorProfesional.OrderByDescending(p => p.Atendidos).ToList();
        return dto;
    }

    private sealed record TurnoDelPeriodo(int ProfesionalId, int PacienteId, string Estado, DateTime FechaHoraUtc, DateTime HoraClinica, string ObraSocial);

    private sealed record Calculo(IndicadoresAgendaDto Indicadores, List<TurnoDelPeriodo> Turnos, Dictionary<int, int> CapacidadPorProfesional, DateTime AhoraUtc);

    private static bool EsSinAtender(TurnoDelPeriodo t, DateTime ahoraUtc) =>
        t.FechaHoraUtc < ahoraUtc && t.Estado != EstadosTurno.Atendido && t.Estado != EstadosTurno.Cancelado && t.Estado != EstadosTurno.Ausente;

    private async Task<Calculo> CalcularAsync(DateOnly desde, DateOnly hasta, List<int> profesionales, CancellationToken ct)
    {
        var inicioUtc = DateTime.SpecifyKind(_reloj.DesdeHoraDeLaClinica(desde.ToDateTime(TimeOnly.MinValue)), DateTimeKind.Utc);
        var finUtc = DateTime.SpecifyKind(_reloj.DesdeHoraDeLaClinica(hasta.AddDays(1).ToDateTime(TimeOnly.MinValue)), DateTimeKind.Utc);
        var ahora = DateTime.UtcNow;

        var crudos = await _context.Turnos.AsNoTracking()
            .Where(t => t.FechaHora >= inicioUtc && t.FechaHora < finUtc)
            .Select(t => new { t.ProfesionalId, t.PacienteId, t.Estado, t.FechaHora, ObraSocial = t.ObraSocial != null ? t.ObraSocial.Nombre : "" })
            .ToListAsync(ct);
        var turnos = crudos
            .Select(t => new TurnoDelPeriodo(t.ProfesionalId, t.PacienteId, t.Estado, t.FechaHora, _reloj.AHoraDeLaClinica(t.FechaHora), t.ObraSocial))
            .ToList();

        // Capacidad: horarios de la grilla en días hábiles, por profesional activo,
        // sin los que caen dentro de un bloqueo de agenda.
        var bloqueos = await _context.BloqueosAgenda.AsNoTracking()
            .Where(b => b.FechaHoraInicio < finUtc && b.FechaHoraFin > inicioUtc)
            .Select(b => new { b.ProfesionalId, b.FechaHoraInicio, b.FechaHoraFin })
            .ToListAsync(ct);
        var capacidad = new Dictionary<int, int>();
        foreach (var prof in profesionales)
        {
            var suyos = bloqueos.Where(b => b.ProfesionalId == prof).ToList();
            var total = 0;
            for (var dia = desde; dia <= hasta; dia = dia.AddDays(1))
            {
                var medianoche = dia.ToDateTime(TimeOnly.MinValue);
                if (!AgendaClinica.EsDiaDeAtencion(medianoche)) continue;
                foreach (var hora in AgendaClinica.HorariosDelDia())
                {
                    var inicio = _reloj.DesdeHoraDeLaClinica(medianoche + hora);
                    if (!suyos.Any(b => b.FechaHoraInicio < inicio + AgendaClinica.Duracion && b.FechaHoraFin > inicio))
                        total++;
                }
            }
            capacidad[prof] = total;
        }
        var horarios = capacidad.Values.Sum();

        var atendidos = turnos.Where(t => t.Estado == EstadosTurno.Atendido).ToList();
        var sinAtender = turnos.Count(t => EsSinAtender(t, ahora));
        var ausentes = turnos.Count(t => t.Estado == EstadosTurno.Ausente);
        var dados = turnos.Count(t => t.Estado != EstadosTurno.Cancelado);
        var pacientesAtendidos = atendidos.Select(t => t.PacienteId).Distinct().ToList();

        // Nuevos: no tienen ninguna atención antes del inicio del período.
        var conAtencionPrevia = await _context.Turnos.AsNoTracking()
            .Where(t => pacientesAtendidos.Contains(t.PacienteId) && t.Estado == EstadosTurno.Atendido && t.FechaHora < inicioUtc)
            .Select(t => t.PacienteId).Distinct().ToListAsync(ct);

        var indicadores = new IndicadoresAgendaDto
        {
            TurnosDados = dados,
            Atendidos = atendidos.Count,
            Ausentes = ausentes,
            SinAtender = sinAtender,
            TasaAusentismo = atendidos.Count + ausentes > 0 ? Math.Round((decimal)ausentes / (atendidos.Count + ausentes), 4) : null,
            Cancelados = turnos.Count(t => t.Estado == EstadosTurno.Cancelado),
            Proximos = turnos.Count(t => t.Estado != EstadosTurno.Cancelado && t.FechaHoraUtc >= ahora),
            TasaSinAtender = atendidos.Count + ausentes + sinAtender > 0 ? Math.Round((decimal)sinAtender / (atendidos.Count + ausentes + sinAtender), 4) : null,
            HorariosDisponibles = horarios,
            Ocupacion = horarios > 0 ? Math.Round((decimal)dados / horarios, 4) : null,
            PacientesAtendidos = pacientesAtendidos.Count,
            PacientesNuevos = pacientesAtendidos.Count - conAtencionPrevia.Count
        };
        return new Calculo(indicadores, turnos, capacidad, ahora);
    }

    private static string NombreDia(DayOfWeek d) => d switch
    {
        DayOfWeek.Monday => "Lunes",
        DayOfWeek.Tuesday => "Martes",
        DayOfWeek.Wednesday => "Miércoles",
        DayOfWeek.Thursday => "Jueves",
        DayOfWeek.Friday => "Viernes",
        DayOfWeek.Saturday => "Sábado",
        _ => "Domingo"
    };
}
