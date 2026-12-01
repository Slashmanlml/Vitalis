using Microsoft.EntityFrameworkCore;
using Vitalis.Application.DTOs.Emails;
using Vitalis.Application.Interfaces;
using Vitalis.Domain.Constants;
using Vitalis.Infrastructure.Data;

namespace Vitalis.Infrastructure.Services;

public class HistorialCorreosService : IHistorialCorreosService
{
    private readonly VitalisDbContext _context;

    public HistorialCorreosService(VitalisDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<EmailLogDto>> ObtenerAsync(FiltroHistorialCorreos filtro, CancellationToken ct = default)
    {
        var query = _context.EmailLogs.AsNoTracking().AsQueryable();

        // Primero lo que impone el rol: el sector y, para el médico, que el
        // turno sea suyo. Recién después los filtros que elige la persona.
        if (!string.IsNullOrWhiteSpace(filtro.Sector))
        {
            var eventos = SectorCorreo.EventosDe(filtro.Sector);
            query = query.Where(e => eventos.Contains(e.Evento));
        }

        if (filtro.SoloDelProfesionalId is int profesionalId)
        {
            query = query.Where(e => e.Turno != null && e.Turno.ProfesionalId == profesionalId);
        }

        if (filtro.Id is int id)
            query = query.Where(e => e.Id == id);

        if (!string.IsNullOrWhiteSpace(filtro.Origen))
            query = query.Where(e => e.Origen == filtro.Origen);

        if (!string.IsNullOrWhiteSpace(filtro.Evento))
            query = query.Where(e => e.Evento == filtro.Evento);

        if (!string.IsNullOrWhiteSpace(filtro.Estado))
            query = query.Where(e => e.Estado == filtro.Estado);

        // Proyección en la consulta: el HTML del correo solo viaja desde la
        // base cuando se pide el detalle.
        var incluirCuerpo = filtro.IncluirCuerpo;
        var logs = await query
            .OrderByDescending(e => e.FechaEnvio)
            .Select(e => new
            {
                e.Id, e.Destinatario, e.Remitente, e.Asunto,
                Cuerpo = incluirCuerpo ? e.Cuerpo : null,
                e.FechaEnvio, e.Origen, e.Evento, e.TurnoId, e.Estado, e.MensajeError
            })
            .ToListAsync(ct);

        return logs.Select(e => new EmailLogDto
        {
            Id = e.Id,
            Destinatario = e.Destinatario,
            Remitente = e.Remitente,
            Sector = SectorCorreo.DelEvento(e.Evento),
            Asunto = e.Asunto,
            Cuerpo = e.Cuerpo,
            FechaEnvio = e.FechaEnvio,
            Origen = e.Origen,
            Evento = e.Evento,
            TurnoId = e.TurnoId,
            Estado = e.Estado,
            MensajeError = e.MensajeError
        }).ToList();
    }
}
