using Microsoft.EntityFrameworkCore;
using Vitalis.Application.DTOs.Portal;
using Vitalis.Application.Interfaces;
using Vitalis.Domain.Exceptions;
using Vitalis.Infrastructure.Data;

namespace Vitalis.Infrastructure.Services;

public class PortalPacienteService : IPortalPacienteService
{
    private readonly VitalisDbContext _context;
    private readonly IUsuarioActual _usuarioActual;

    public PortalPacienteService(VitalisDbContext context, IUsuarioActual usuarioActual)
    {
        _context = context;
        _usuarioActual = usuarioActual;
    }

    public async Task<MiPerfilPacienteDto> ObtenerMiPerfilAsync(CancellationToken ct = default)
    {
        var pacienteId = await ResolverMiPacienteIdAsync(ct);

        return await _context.Pacientes
            .AsNoTracking()
            .Where(p => p.Id == pacienteId)
            .Select(p => new MiPerfilPacienteDto
            {
                Nombre = p.Nombre,
                Apellido = p.Apellido,
                Dni = p.Dni,
                FechaNacimiento = p.FechaNacimiento,
                Email = p.Email,
                Telefono = p.Telefono,
                ObraSocialNombre = p.ObraSocial != null ? p.ObraSocial.Nombre : null,
                NumeroAfiliado = p.NumeroAfiliado
            })
            .FirstAsync(ct);
    }

    public async Task<IEnumerable<MiTurnoDto>> ObtenerMisTurnosAsync(CancellationToken ct = default)
    {
        var pacienteId = await ResolverMiPacienteIdAsync(ct);

        return await _context.Turnos
            .AsNoTracking()
            .Where(t => t.PacienteId == pacienteId)
            .OrderByDescending(t => t.FechaHora)
            .Select(t => new MiTurnoDto
            {
                Id = t.Id,
                FechaHora = t.FechaHora,
                ProfesionalNombre = t.Profesional!.Nombre + " " + t.Profesional!.Apellido,
                Especialidad = t.Profesional!.Especialidad != null ? t.Profesional!.Especialidad!.Nombre : "",
                Estado = t.Estado,
                Confirmado = t.Confirmado
            })
            .ToListAsync(ct);
    }

    public async Task<IEnumerable<MiIndicacionDto>> ObtenerMisIndicacionesAsync(CancellationToken ct = default)
    {
        var pacienteId = await ResolverMiPacienteIdAsync(ct);

        // Solo las consultas con indicaciones: es lo que el paciente tiene que
        // seguir. Motivo, diagnóstico y evolución quedan en la historia clínica.
        return await _context.ConsultasMedicas
            .AsNoTracking()
            .Where(c => c.PacienteId == pacienteId && c.Indicaciones != null && c.Indicaciones != "")
            .OrderByDescending(c => c.Fecha)
            .Select(c => new MiIndicacionDto
            {
                Fecha = c.Fecha,
                ProfesionalNombre = c.Profesional.Nombre + " " + c.Profesional.Apellido,
                Especialidad = c.Profesional.Especialidad != null ? c.Profesional.Especialidad.Nombre : "",
                Indicaciones = c.Indicaciones!
            })
            .ToListAsync(ct);
    }

    public async Task<IEnumerable<MiRecetaDto>> ObtenerMisRecetasAsync(CancellationToken ct = default)
    {
        var pacienteId = await ResolverMiPacienteIdAsync(ct);

        return await _context.Prescripciones
            .AsNoTracking()
            .Where(p => p.PacienteId == pacienteId)
            .OrderByDescending(p => p.Fecha)
            .Select(p => new MiRecetaDto
            {
                Id = p.Id,
                Fecha = p.Fecha,
                ProfesionalNombre = p.Profesional.Nombre + " " + p.Profesional.Apellido,
                Especialidad = p.Profesional.Especialidad != null ? p.Profesional.Especialidad.Nombre : "",
                Observaciones = p.Observaciones,
                Medicamentos = p.Detalles.Select(d => new MiMedicamentoRecetadoDto
                {
                    Nombre = d.Medicamento.Nombre,
                    Dosis = d.Dosis,
                    Frecuencia = d.Frecuencia,
                    Duracion = d.Duracion,
                    Indicaciones = d.Indicaciones
                }).ToList()
            })
            .ToListAsync(ct);
    }

    /// <summary>Usuario del token → su ficha. Nunca se acepta un id del cliente.</summary>
    private async Task<int> ResolverMiPacienteIdAsync(CancellationToken ct)
    {
        var usuarioId = _usuarioActual.UsuarioId
            ?? throw new ForbiddenException("No hay una sesión válida.");

        var pacienteId = await _context.Pacientes
            .AsNoTracking()
            .Where(p => p.UsuarioId == usuarioId && p.Activo)
            .Select(p => (int?)p.Id)
            .FirstOrDefaultAsync(ct);

        return pacienteId ?? throw new NotFoundException("Tu cuenta no tiene una ficha de paciente activa vinculada.");
    }
}
