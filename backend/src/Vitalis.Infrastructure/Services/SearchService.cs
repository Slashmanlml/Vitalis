using Microsoft.EntityFrameworkCore;
using Vitalis.Application.DTOs;
using Vitalis.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Vitalis.Domain.Constants;
using Vitalis.Infrastructure.Data;
using Vitalis.Infrastructure.Persistence;

namespace Vitalis.Infrastructure.Services;

/// <summary>
/// Buscador del encabezado. Devuelve lo que el rol puede abrir, nada más:
/// antes cualquier usuario del personal encontraba los turnos de todos los
/// profesionales escribiendo un nombre, aunque en la pantalla de turnos el
/// médico solo ve los suyos y Facturación no tiene acceso a la agenda.
/// </summary>
public class SearchService : ISearchService
{
    private readonly VitalisDbContext _context;
    private readonly IUsuarioActual _usuario;
    private readonly TimeZoneInfo _zona;

    public SearchService(VitalisDbContext context, IUsuarioActual usuario, IConfiguration? configuracion = null)
    {
        _context = context;
        _usuario = usuario;
        _zona = DbSeeder.ObtenerZonaClinica(configuracion?["Clinica:ZonaHoraria"]);
    }

    public async Task<SearchResultDto> BuscarAsync(string query)
    {
        var lower = query.ToLower();

        var pacientes = await _context.Pacientes
            .Where(p => p.Nombre.ToLower().Contains(lower) || p.Apellido.ToLower().Contains(lower) || p.Dni.Contains(lower))
            .Take(5)
            .Select(p => new SearchItemDto
            {
                Id = p.Id, Tipo = "Paciente",
                Titulo = p.Nombre + " " + p.Apellido,
                Subtitulo = "DNI: " + p.Dni,
                Ruta = "/dashboard/pacientes"
            })
            .ToListAsync();

        var profesionales = await _context.Profesionales
            .Where(p => p.Nombre.ToLower().Contains(lower) || p.Apellido.ToLower().Contains(lower) || p.Matricula.Contains(lower))
            .Take(5)
            .Select(p => new SearchItemDto
            {
                Id = p.Id, Tipo = "Profesional",
                Titulo = p.Nombre + " " + p.Apellido,
                Subtitulo = "Matrícula: " + p.Matricula,
                Ruta = "/dashboard/profesionales"
            })
            .ToListAsync();

        // Turnos: recepción y administración ven la agenda completa; el médico,
        // solo la suya; Facturación no trabaja con la agenda.
        var consulta = _context.Turnos.AsNoTracking()
            .Where(t => t.Paciente!.Nombre.ToLower().Contains(lower) || t.Paciente!.Apellido.ToLower().Contains(lower)
                || t.Profesional!.Nombre.ToLower().Contains(lower) || t.Profesional!.Apellido.ToLower().Contains(lower));

        if (_usuario.Rol == Roles.Medico)
        {
            var profesionalId = await _usuario.ObtenerProfesionalIdAsync();
            consulta = profesionalId is int id ? consulta.Where(t => t.ProfesionalId == id) : consulta.Where(_ => false);
        }
        else if (_usuario.Rol != Roles.Administrador && _usuario.Rol != Roles.Recepcionista)
        {
            consulta = consulta.Where(_ => false);
        }

        // Primero los que vienen, del más cercano al más lejano.
        var ahora = DateTime.UtcNow.Date;
        var crudos = await consulta
            .OrderBy(t => t.FechaHora < ahora)
            .ThenBy(t => t.FechaHora >= ahora ? t.FechaHora : DateTime.MaxValue)
            .ThenByDescending(t => t.FechaHora)
            .Take(5)
            .Select(t => new
            {
                t.Id,
                Paciente = t.Paciente!.Nombre + " " + t.Paciente!.Apellido,
                Profesional = t.Profesional!.Nombre + " " + t.Profesional!.Apellido,
                t.FechaHora
            })
            .ToListAsync();

        // La hora se muestra en la de la clínica (en la base está en UTC).
        var turnos = crudos.Select(t => new SearchItemDto
        {
            Id = t.Id, Tipo = "Turno",
            Titulo = t.Paciente,
            Subtitulo = t.Profesional + " - " + TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(t.FechaHora, DateTimeKind.Utc), _zona).ToString("dd/MM/yyyy HH:mm"),
            Ruta = "/dashboard/turnos"
        }).ToList();

        return new SearchResultDto
        {
            Pacientes = pacientes,
            Profesionales = profesionales,
            Turnos = turnos
        };
    }
}
