using Vitalis.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Vitalis.Application.DTOs.Liquidaciones;
using Vitalis.Application.Interfaces;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Infrastructure.Data;

namespace Vitalis.Infrastructure.Services;

public class LiquidacionService : ILiquidacionService
{
    private readonly VitalisDbContext _context;

    private readonly IRelojClinica? _reloj;

    /// <param name="reloj">Hora de la clínica: el período "noviembre" son los
    /// días de noviembre en la clínica, no en UTC. Sin reloj (pruebas viejas)
    /// las fechas se toman como UTC.</param>
    public LiquidacionService(VitalisDbContext context, IRelojClinica? reloj = null)
    {
        _context = context;
        _reloj = reloj;
    }

    private DateTime AUtc(DateTime horaClinica) =>
        DateTime.SpecifyKind(_reloj?.DesdeHoraDeLaClinica(horaClinica) ?? horaClinica, DateTimeKind.Utc);

    private DateTime HoyEnLaClinica() => (_reloj?.AHoraDeLaClinica(DateTime.UtcNow) ?? DateTime.UtcNow).Date;

    public async Task<List<LiquidacionDto>> ObtenerTodasAsync()
    {
        return await _context.Liquidaciones
            .Include(l => l.Profesional)
            .OrderByDescending(l => l.FechaCreacion)
            .Select(l => new LiquidacionDto
            {
                Id = l.Id,
                ProfesionalId = l.ProfesionalId,
                ProfesionalNombre = l.Profesional.Nombre + " " + l.Profesional.Apellido,
                PeriodoDesde = l.PeriodoDesde,
                PeriodoHasta = l.PeriodoHasta,
                Total = l.Total,
                Estado = l.Estado,
                FechaCreacion = l.FechaCreacion
            })
            .ToListAsync();
    }

    public async Task<LiquidacionDto?> ObtenerPorIdAsync(int id)
    {
        return await _context.Liquidaciones
            .Include(l => l.Profesional)
            .Where(l => l.Id == id)
            .Select(l => new LiquidacionDto
            {
                Id = l.Id,
                ProfesionalId = l.ProfesionalId,
                ProfesionalNombre = l.Profesional.Nombre + " " + l.Profesional.Apellido,
                PeriodoDesde = l.PeriodoDesde,
                PeriodoHasta = l.PeriodoHasta,
                Total = l.Total,
                Estado = l.Estado,
                FechaCreacion = l.FechaCreacion
            })
            .FirstOrDefaultAsync();
    }

    public async Task<LiquidacionDto> CrearAsync(CrearLiquidacionDto dto)
    {
        var profesional = await _context.Profesionales.FindAsync(dto.ProfesionalId)
            ?? throw new NotFoundException("Profesional no encontrado");

        if (dto.PeriodoDesde.Date > dto.PeriodoHasta.Date)
        {
            throw new ValidationException("La fecha de inicio del período debe ser anterior o igual a la de fin.");
        }

        // Solo se liquidan períodos cerrados. Si el período llegara hasta hoy o
        // más adelante, la liquidación lo "ocuparía" (no se permiten dos que se
        // superpongan) y las atenciones que se registren después dentro de ese
        // período no se le pagarían nunca al profesional.
        if (dto.PeriodoHasta.Date >= HoyEnLaClinica())
        {
            throw new ValidationException("Solo se liquidan períodos cerrados: el último día tiene que ser anterior a hoy. Si no, las atenciones que falten registrar en ese período quedarían sin pagar.");
        }

        // Días de la clínica convertidos a UTC: un turno de las 22:00 del 30/11
        // (01:00 UTC del 1/12) es de noviembre.
        var fechaDesdeInicioDia = AUtc(dto.PeriodoDesde.Date);
        var fechaHastaFinDia = AUtc(dto.PeriodoHasta.Date.AddDays(1)).AddTicks(-1);

        // Solo turnos ATENDIDOS: desde H-37 el turno pasa a Atendido únicamente
        // al registrar la consulta. Antes se contaban también "En Consulta" (un
        // estado que no existe) y cualquier turno con consulta, aunque estuviera
        // en otro estado.
        var turnos = await _context.Turnos
            .Include(t => t.ObraSocial)
            .Where(t => t.ProfesionalId == dto.ProfesionalId &&
                        t.FechaHora >= fechaDesdeInicioDia &&
                        t.FechaHora <= fechaHastaFinDia &&
                        t.Estado == EstadosTurno.Atendido)
            .ToListAsync();

        if (turnos.Count == 0)
        {
            throw new ValidationException("No hay turnos atendidos de este profesional en ese período: no hay nada para liquidar.");
        }

        // Liquidar dos veces el mismo período le pagaría dos veces los mismos
        // turnos al profesional. Se rechaza cualquier superposición.
        var desdeUtc = DateTime.SpecifyKind(dto.PeriodoDesde.Date, DateTimeKind.Utc);
        var hastaUtc = DateTime.SpecifyKind(dto.PeriodoHasta.Date, DateTimeKind.Utc);
        var haySuperposicion = await _context.Liquidaciones.AnyAsync(l =>
            l.ProfesionalId == dto.ProfesionalId &&
            l.PeriodoDesde <= hastaUtc &&
            l.PeriodoHasta >= desdeUtc);
        if (haySuperposicion)
        {
            throw new ConflictException("Ya hay una liquidación de este profesional que cubre parte de ese período.");
        }

        var total = turnos.Sum(t => TarifasHonorarios.HonorarioPorConsulta(t.ObraSocial?.Codigo));

        var liquidacion = new Liquidacion
        {
            ProfesionalId = dto.ProfesionalId,
            // PostgreSQL exige DateTimeKind.Utc para timestamptz.
            // El período se guarda como fechas (día de la clínica a las 00:00).
            PeriodoDesde = desdeUtc,
            PeriodoHasta = hastaUtc,
            Total = total,
            Estado = "Pendiente",
            FechaCreacion = DateTime.UtcNow
        };

        _context.Liquidaciones.Add(liquidacion);
        await _context.SaveChangesAsync();

        return await ObtenerPorIdAsync(liquidacion.Id) ?? throw new InvalidOperationException("No se pudo recuperar la liquidación recién creada.");
    }

    public async Task<LiquidacionDto?> LiquidarAsync(int id)
    {
        var liquidacion = await _context.Liquidaciones.FindAsync(id);
        if (liquidacion == null) return null;

        if (liquidacion.Estado == "Liquidada")
        {
            throw new ConflictException("Esta liquidación ya fue marcada como liquidada.");
        }

        liquidacion.Estado = "Liquidada";
        await _context.SaveChangesAsync();

        return await ObtenerPorIdAsync(id);
    }
}
