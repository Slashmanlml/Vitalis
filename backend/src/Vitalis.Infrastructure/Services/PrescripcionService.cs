using Microsoft.EntityFrameworkCore;
using Vitalis.Application.DTOs.Prescripciones;
using Vitalis.Application.Interfaces;
using Vitalis.Domain.Entities;
using Vitalis.Domain.Exceptions;
using Vitalis.Infrastructure.Data;

namespace Vitalis.Infrastructure.Services;

public class PrescripcionService : IPrescripcionService
{
    private readonly VitalisDbContext _context;
    private readonly IEmailService _emailService;
    private readonly IUsuarioActual _usuarioActual;

    public PrescripcionService(
        VitalisDbContext context,
        IEmailService emailService,
        IUsuarioActual usuarioActual)
    {
        _context = context;
        _emailService = emailService;
        _usuarioActual = usuarioActual;
    }

    /// <summary>
    /// Una receta la firma el medico que atendio. Un medico no puede emitir
    /// recetas sobre consultas de otro profesional.
    /// </summary>
    private async Task VerificarQuePuedeOperarSobreAsync(int profesionalDeLaConsultaId)
    {
        if (!_usuarioActual.EsMedico)
        {
            return;
        }

        var miProfesionalId = await _usuarioActual.ObtenerProfesionalIdAsync();

        if (miProfesionalId is null)
        {
            throw new ForbiddenException(
                "Su usuario no esta vinculado a una ficha profesional, por lo que no puede emitir recetas.");
        }

        if (miProfesionalId != profesionalDeLaConsultaId)
        {
            throw new ForbiddenException(
                "La consulta pertenece a otro profesional. Solo el medico tratante puede emitir la receta.");
        }
    }

    public async Task<List<PrescripcionDto>> ObtenerPorPacienteAsync(int pacienteId)
    {
        // Las recetas son datos de salud: leerlas queda registrado (03/12).
        await _context.RegistrarAccesoAsync("prescripciones", pacienteId.ToString(),
            $"Consulta de las recetas del paciente {pacienteId}");
        return await RecetasDelPacienteAsync(pacienteId);
    }

    /// <summary>La consulta en sí, sin registrar el acceso (lo usa la lista de recientes
    /// de la propia médica, que no abre la historia de nadie).</summary>
    private async Task<List<PrescripcionDto>> RecetasDelPacienteAsync(int pacienteId)
    {
        return await _context.Prescripciones
            .Include(p => p.Paciente)
            .Include(p => p.Profesional)
            .Include(p => p.Detalles).ThenInclude(d => d.Medicamento)
            .Where(p => p.PacienteId == pacienteId)
            .OrderByDescending(p => p.Fecha)
            .Select(p => new PrescripcionDto
            {
                Id = p.Id,
                ConsultaMedicaId = p.ConsultaMedicaId,
                PacienteId = p.PacienteId,
                PacienteNombre = p.Paciente.Nombre + " " + p.Paciente.Apellido,
                ProfesionalId = p.ProfesionalId,
                ProfesionalNombre = p.Profesional.Nombre + " " + p.Profesional.Apellido,
                Fecha = p.Fecha,
                Observaciones = p.Observaciones,
                Detalles = p.Detalles.Select(d => new PrescripcionDetalleDto
                {
                    Id = d.Id,
                    MedicamentoId = d.MedicamentoId,
                    MedicamentoNombre = d.Medicamento.Nombre,
                    MedicamentoPresentacion = d.Medicamento.Presentacion,
                    Dosis = d.Dosis,
                    Frecuencia = d.Frecuencia,
                    Duracion = d.Duracion,
                    Indicaciones = d.Indicaciones,
                    Cantidad = d.Cantidad
                }).ToList()
            })
            .ToListAsync();
    }

    /// <summary>
    /// Las últimas recetas que emitió el médico de la sesión (03/12): la pantalla
    /// de recetas abre con ellas en vez de quedar vacía. El médico sale del
    /// token; un usuario sin ficha profesional no tiene recetas propias.
    /// </summary>
    public async Task<List<PrescripcionDto>> ObtenerMisRecientesAsync(int cantidad = 20)
    {
        var miProfesionalId = await _usuarioActual.ObtenerProfesionalIdAsync();
        if (miProfesionalId is null) return new();
        var ids = await _context.Prescripciones.AsNoTracking()
            .Where(p => p.ProfesionalId == miProfesionalId)
            .OrderByDescending(p => p.Fecha).ThenByDescending(p => p.Id)
            .Take(Math.Clamp(cantidad, 1, 100))
            .Select(p => new { p.Id, p.PacienteId })
            .ToListAsync();
        var resultado = new List<PrescripcionDto>();
        foreach (var pacienteId in ids.Select(i => i.PacienteId).Distinct())
            resultado.AddRange((await RecetasDelPacienteAsync(pacienteId)).Where(r => ids.Any(i => i.Id == r.Id)));
        return resultado.OrderByDescending(r => r.Fecha).ThenByDescending(r => r.Id).ToList();
    }

    public async Task<PrescripcionDto?> ObtenerPorIdAsync(int id)
    {
        return await _context.Prescripciones
            .Include(p => p.Paciente)
            .Include(p => p.Profesional)
            .Include(p => p.Detalles).ThenInclude(d => d.Medicamento)
            .Where(p => p.Id == id)
            .Select(p => new PrescripcionDto
            {
                Id = p.Id,
                ConsultaMedicaId = p.ConsultaMedicaId,
                PacienteId = p.PacienteId,
                PacienteNombre = p.Paciente.Nombre + " " + p.Paciente.Apellido,
                ProfesionalId = p.ProfesionalId,
                ProfesionalNombre = p.Profesional.Nombre + " " + p.Profesional.Apellido,
                Fecha = p.Fecha,
                Observaciones = p.Observaciones,
                Detalles = p.Detalles.Select(d => new PrescripcionDetalleDto
                {
                    Id = d.Id,
                    MedicamentoId = d.MedicamentoId,
                    MedicamentoNombre = d.Medicamento.Nombre,
                    MedicamentoPresentacion = d.Medicamento.Presentacion,
                    Dosis = d.Dosis,
                    Frecuencia = d.Frecuencia,
                    Duracion = d.Duracion,
                    Indicaciones = d.Indicaciones,
                    Cantidad = d.Cantidad
                }).ToList()
            })
            .FirstOrDefaultAsync();
    }

    public async Task<PrescripcionDto> CrearAsync(CrearPrescripcionDto dto)
    {
        // Mismo hallazgo que en ConsultaMedicaService: las FKs de Prescripcion son
        // requeridas (navegaciones no-nulas) pero antes no se validaba su existencia.
        var consulta = await _context.ConsultasMedicas
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == dto.ConsultaMedicaId)
            ?? throw new NotFoundException("Consulta médica no encontrada.");

        // Un medico solo receta sobre sus propias consultas.
        await VerificarQuePuedeOperarSobreAsync(consulta.ProfesionalId);

        foreach (var detalle in dto.Detalles)
        {
            if (detalle.Cantidad is < 1 or > 99)
            {
                throw new ValidationException("La cantidad de envases va de 1 a 99.");
            }

            var medicamentoExiste = await _context.Medicamentos.AnyAsync(m => m.Id == detalle.MedicamentoId);
            if (!medicamentoExiste)
            {
                throw new NotFoundException($"Medicamento con id {detalle.MedicamentoId} no encontrado.");
            }
        }

        // Paciente y profesional salen DE LA CONSULTA, no del cuerpo del pedido:
        // una receta no puede quedar atribuida a un medico que no atendio, ni
        // emitida a nombre de un paciente que no fue el de la consulta.
        var presc = new Prescripcion
        {
            ConsultaMedicaId = consulta.Id,
            PacienteId = consulta.PacienteId,
            ProfesionalId = consulta.ProfesionalId,
            Fecha = DateTime.UtcNow,
            Observaciones = dto.Observaciones,
            Detalles = dto.Detalles.Select(d => new PrescripcionDetalle
            {
                MedicamentoId = d.MedicamentoId,
                Dosis = d.Dosis,
                Frecuencia = d.Frecuencia,
                Duracion = d.Duracion,
                Indicaciones = d.Indicaciones,
                Cantidad = d.Cantidad
            }).ToList()
        };

        _context.Prescripciones.Add(presc);
        await _context.SaveChangesAsync();

        var pac = await _context.Pacientes.FindAsync(presc.PacienteId);
        var prof = await _context.Profesionales.FindAsync(presc.ProfesionalId);
        if (pac != null && !string.IsNullOrWhiteSpace(pac.Email) && prof != null)
        {
            await _emailService.NotificarAsync(new Application.DTOs.Emails.NotificacionRequest
            {
                Destinatario = pac.Email,
                Evento = Domain.Constants.EventoNotificacion.NuevaPrescripcion,
                // El turno de la consulta: con él, el médico ve este aviso en
                // su historial (solo los de sus propios pacientes).
                TurnoId = consulta.TurnoId,
                // Sin medicamentos ni dosis: son datos de salud y no viajan por
                // correo. El paciente ve la receta en el portal.
                Datos = new Dictionary<string, string>
                {
                    ["PacienteNombre"] = $"{pac.Nombre} {pac.Apellido}",
                    ["ProfesionalNombre"] = $"{prof.Nombre} {prof.Apellido}"
                }
            });
        }

        return await ObtenerPorIdAsync(presc.Id) ?? throw new Exception("Error al crear prescripcion");
    }
}
