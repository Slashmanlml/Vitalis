using Vitalis.Domain.Constants;
using Microsoft.EntityFrameworkCore;
using Vitalis.Application.DTOs.Turnos;
using Vitalis.Application.Interfaces;
using Vitalis.Infrastructure.Data;
using Vitalis.Domain.Entities;
using Vitalis.Domain.Exceptions;

namespace Vitalis.Infrastructure.Services;

public class TurnoService : ITurnoService
{
    private readonly VitalisDbContext _context;
    private readonly IEmailService _emailService;
    private readonly IUsuarioActual _usuarioActual;
    private readonly IRelojClinica _reloj;

    public TurnoService(
        VitalisDbContext context,
        IEmailService emailService,
        IUsuarioActual usuarioActual,
        IRelojClinica reloj)
    {
        _context = context;
        _emailService = emailService;
        _usuarioActual = usuarioActual;
        _reloj = reloj;
    }

    public async Task<IEnumerable<TurnoDto>> ObtenerTodosAsync()
    {
        var consulta = _context.Turnos.AsQueryable();

        // El filtrado por rol se hacia en el navegador: el backend enviaba la
        // agenda COMPLETA de la clinica y el frontend escondia lo ajeno con un
        // .filter(). Cualquiera que abriera las herramientas de desarrollo veia
        // los turnos y los nombres de pacientes de todos los profesionales.
        // Ahora los datos que no corresponden nunca salen del servidor.
        if (_usuarioActual.EsMedico)
        {
            var miProfesionalId = await _usuarioActual.ObtenerProfesionalIdAsync();

            // Sin ficha profesional vinculada no se devuelve nada: es preferible
            // una agenda vacia a filtrar la de la clinica entera.
            consulta = consulta.Where(t => miProfesionalId != null && t.ProfesionalId == miProfesionalId);
        }

        // Sin Include: al proyectar con Select, EF resuelve las navegaciones en el
        // propio JOIN y el Include queda ignorado (lo avisa por consola en cada
        // peticion).
        return await consulta
            .Select(t => new TurnoDto
            {
                Id = t.Id,
                PacienteId = t.PacienteId,
                PacienteNombre = t.Paciente!.Nombre + " " + t.Paciente!.Apellido,
                ProfesionalId = t.ProfesionalId,
                ProfesionalNombre = t.Profesional!.Nombre + " " + t.Profesional!.Apellido,
                ObraSocialId = t.ObraSocialId,
                ObraSocialNombre = t.ObraSocial!.Nombre,
                FechaHora = t.FechaHora,
                Confirmado = t.Confirmado,
                Estado = t.Estado
            })
            .OrderByDescending(t => t.FechaHora)
            .ToListAsync();
    }

    public async Task<TurnoDto?> ObtenerPorIdAsync(int id)
    {
        // Se proyecta en la consulta en vez de traer el turno entero y mapearlo
        // despues. Dos motivos: EF pide a la base solo las columnas que se usan,
        // y sobre todo, dentro de un Select el acceso a las navegaciones se
        // traduce a JOIN y nunca se ejecuta como C#, de modo que no puede haber
        // una desreferencia nula en tiempo de ejecucion. Antes esto materializaba
        // el turno y hacia turno.Paciente.Nombre: si alguien quitaba un Include,
        // reventaba recien en produccion.
        var turno = await _context.Turnos
            .Where(t => t.Id == id)
            .Select(t => new TurnoDto
            {
                Id = t.Id,
                PacienteId = t.PacienteId,
                PacienteNombre = t.Paciente!.Nombre + " " + t.Paciente!.Apellido,
                ProfesionalId = t.ProfesionalId,
                ProfesionalNombre = t.Profesional!.Nombre + " " + t.Profesional!.Apellido,
                ObraSocialId = t.ObraSocialId,
                ObraSocialNombre = t.ObraSocial!.Nombre,
                FechaHora = t.FechaHora,
                Confirmado = t.Confirmado,
                Estado = t.Estado
            })
            .FirstOrDefaultAsync();

        if (turno is null)
        {
            return null;
        }

        // Ver un turno ajeno es el mismo agujero que editarlo: un medico no debe
        // poder abrir por id la ficha de un turno de otro profesional.
        await VerificarQuePuedeOperarSobreAsync(turno.ProfesionalId);

        return turno;
    }

    /// <summary>
    /// Un medico solo puede ver y modificar sus propios turnos. Para el resto de
    /// los roles (administrador, recepcion) no se restringe. Es el mismo control
    /// que ya aplican las consultas y prescripciones: la identidad del que opera
    /// sale del token, no del cuerpo del pedido.
    /// </summary>
    private async Task VerificarQuePuedeOperarSobreAsync(int profesionalDelTurnoId)
    {
        if (!_usuarioActual.EsMedico)
        {
            return;
        }

        var miProfesionalId = await _usuarioActual.ObtenerProfesionalIdAsync();

        if (miProfesionalId is null)
        {
            throw new ForbiddenException(
                "Su usuario no esta vinculado a una ficha profesional, por lo que no puede operar sobre turnos.");
        }

        if (miProfesionalId != profesionalDelTurnoId)
        {
            throw new ForbiddenException(
                "El turno pertenece a otro profesional. Solo el medico asignado puede operar sobre el.");
        }
    }

    /// <summary>
    /// Profesional con el que se va a crear el turno. Para un medico es siempre
    /// el suyo, aunque el cuerpo del pedido mande otro id.
    /// </summary>
    private async Task<int> ResolverProfesionalParaAgendarAsync(int profesionalIdDelCuerpo)
    {
        if (!_usuarioActual.EsMedico)
        {
            return profesionalIdDelCuerpo;
        }

        var miProfesionalId = await _usuarioActual.ObtenerProfesionalIdAsync();

        if (miProfesionalId is null)
        {
            throw new ForbiddenException(
                "Su usuario no esta vinculado a una ficha profesional, por lo que no puede agendar turnos.");
        }

        return miProfesionalId.Value;
    }

    private async Task ValidarLógicaComplejaTurnoAsync(int pacienteId, int profesionalId, DateTime fechaHora, int? idExcluido = null)
    {
        if (fechaHora < DateTime.UtcNow)
        {
            throw new ValidationException("No se pueden agendar turnos en el pasado.");
        }

        // El horario de atención es el DE LA CLÍNICA, no el de la máquina donde
        // corre el proceso. Antes esto usaba ToLocalTime(): en Windows daba hora
        // argentina y dentro del contenedor daba UTC, así que un turno de las
        // 17:30 se evaluaba como las 20:30 y se rechazaba por fuera de horario.
        // El mismo código con dos resultados distintos según dónde corriera.
        var horaClinica = _reloj.AHoraDeLaClinica(fechaHora);

        // 1. Días laborales (Lunes a Viernes)
        var dayOfWeek = horaClinica.DayOfWeek;
        if (dayOfWeek == DayOfWeek.Saturday || dayOfWeek == DayOfWeek.Sunday)
        {
            throw new ValidationException("No se pueden agendar turnos los fines de semana.");
        }

        // 2. Horario laboral (8:00 AM a 8:00 PM)
        var time = horaClinica.TimeOfDay;
        if (time < new TimeSpan(8, 0, 0) || time > new TimeSpan(20, 0, 0))
        {
            throw new ValidationException("Los turnos deben agendarse dentro del horario de atención (8:00 AM a 8:00 PM).");
        }

        // Rangos de superposición de 30 minutos
        var inicioRango = fechaHora.AddMinutes(-29);
        var finRango = fechaHora.AddMinutes(29);

        // 3. Superposición del Médico
        var existeSuperposicionMedico = await _context.Turnos
            .AnyAsync(t => t.ProfesionalId == profesionalId 
                           && t.FechaHora >= inicioRango 
                           && t.FechaHora <= finRango 
                           && t.Estado != "Cancelado"
                           && t.Id != idExcluido);
        if (existeSuperposicionMedico)
        {
            throw new ConflictException("El médico ya tiene asignado un turno en ese rango horario (se requiere un intervalo de 30 minutos).");
        }

        // 4. Superposición del Paciente
        var existeSuperposicionPaciente = await _context.Turnos
            .AnyAsync(t => t.PacienteId == pacienteId 
                           && t.FechaHora >= inicioRango 
                           && t.FechaHora <= finRango 
                           && t.Estado != "Cancelado"
                           && t.Id != idExcluido);
        if (existeSuperposicionPaciente)
        {
            throw new ConflictException("El paciente ya tiene otro turno programado en ese rango horario.");
        }

        // 5. Coincidencia con Agenda Bloqueada
        var turnoFin = fechaHora.AddMinutes(30);
        var estaBloqueado = await _context.BloqueosAgenda
            .AnyAsync(b => b.ProfesionalId == profesionalId
                           && b.FechaHoraInicio < turnoFin
                           && b.FechaHoraFin > fechaHora);
        if (estaBloqueado)
        {
            throw new ConflictException("El horario seleccionado está bloqueado por el médico.");
        }
    }

    public async Task<TurnoDto> CrearAsync(CrearTurnoDto dto)
    {
        // Se normaliza a Utc antes de usarla en cualquier lado: tanto la validación
        // (que consulta la base) como la entidad necesitan Kind=Utc, porque Npgsql
        // rechaza DateTimeKind.Unspecified tanto en parámetros de consulta como al guardar.
        var fechaHoraUtc = DateTime.SpecifyKind(dto.FechaHora, DateTimeKind.Utc);

        // Un medico solo agenda turnos para si mismo: el ProfesionalId que venga
        // en el cuerpo se ignora. El dato que identifica a quien opera sale del
        // token, nunca del pedido.
        dto.ProfesionalId = await ResolverProfesionalParaAgendarAsync(dto.ProfesionalId);

        await ValidarLógicaComplejaTurnoAsync(dto.PacienteId, dto.ProfesionalId, fechaHoraUtc);

        var turno = new Turno
        {
            PacienteId = dto.PacienteId,
            ProfesionalId = dto.ProfesionalId,
            ObraSocialId = dto.ObraSocialId,
            FechaHora = fechaHoraUtc,
            Confirmado = false,
            Estado = "Solicitado"
        };

        _context.Turnos.Add(turno);
        await _context.SaveChangesAsync();

        // Enviar Correo de Confirmación de Turno
        var pac = await _context.Pacientes.FindAsync(turno.PacienteId);
        var prof = await _context.Profesionales.Include(p => p.Especialidad).FirstOrDefaultAsync(p => p.Id == turno.ProfesionalId);
        if (pac != null && !string.IsNullOrWhiteSpace(pac.Email))
        {
            await _emailService.NotificarAsync(new Application.DTOs.Emails.NotificacionRequest
            {
                Destinatario = pac.Email,
                Evento = Domain.Constants.EventoNotificacion.TurnoCreado,
                TurnoId = turno.Id,
                Datos = new Dictionary<string, string>
                {
                    ["PacienteNombre"] = $"{pac.Nombre} {pac.Apellido}",
                    ["ProfesionalNombre"] = prof != null ? $"{prof.Nombre} {prof.Apellido}" : "Médico Asignado",
                    ["Especialidad"] = prof?.Especialidad?.Nombre ?? "Medicina General",
                    ["FechaHora"] = _reloj.AHoraDeLaClinica(turno.FechaHora).ToString("dd/MM/yyyy HH:mm")
                }
            });
        }

        return await ObtenerPorIdAsync(turno.Id) ?? throw new Exception("Error al crear turno");
    }

    public async Task<TurnoDto?> EditarAsync(int id, EditarTurnoDto dto)
    {
        var turno = await _context.Turnos.FindAsync(id);
        if (turno == null) return null;

        // Un medico solo edita sus propios turnos; y si intenta reasignarlo a
        // otro profesional desde el cuerpo, se ignora.
        await VerificarQuePuedeOperarSobreAsync(turno.ProfesionalId);
        if (_usuarioActual.EsMedico)
        {
            dto.ProfesionalId = (await _usuarioActual.ObtenerProfesionalIdAsync())!.Value;
        }

        var fechaHoraUtc = DateTime.SpecifyKind(dto.FechaHora, DateTimeKind.Utc);

        ValidarCambioDeEstado(turno, dto, fechaHoraUtc);

        // Validar lógica si cambió fecha, médico o paciente
        if (turno.FechaHora != fechaHoraUtc || turno.ProfesionalId != dto.ProfesionalId || turno.PacienteId != dto.PacienteId)
        {
            await ValidarLógicaComplejaTurnoAsync(dto.PacienteId, dto.ProfesionalId, fechaHoraUtc, id);
        }

        var fechaAnterior = turno.FechaHora;
        var estadoAnterior = turno.Estado;
        var confirmadoAnterior = turno.Confirmado;

        turno.PacienteId = dto.PacienteId;
        turno.ProfesionalId = dto.ProfesionalId;
        turno.ObraSocialId = dto.ObraSocialId;
        turno.FechaHora = fechaHoraUtc;
        turno.Confirmado = dto.Confirmado;
        if (!string.IsNullOrWhiteSpace(dto.Estado))
            turno.Estado = dto.Estado;

        await _context.SaveChangesAsync();

        var pac = await _context.Pacientes.FindAsync(turno.PacienteId);
        var prof = await _context.Profesionales.Include(p => p.Especialidad).FirstOrDefaultAsync(p => p.Id == turno.ProfesionalId);

        // Notificar Reprogramación si cambió fecha y hora
        if (turno.FechaHora != fechaAnterior && pac != null && !string.IsNullOrWhiteSpace(pac.Email))
        {
            await _emailService.NotificarAsync(new Application.DTOs.Emails.NotificacionRequest
            {
                Destinatario = pac.Email,
                Evento = Domain.Constants.EventoNotificacion.TurnoReprogramado,
                TurnoId = turno.Id,
                Datos = new Dictionary<string, string>
                {
                    ["PacienteNombre"] = $"{pac.Nombre} {pac.Apellido}",
                    ["ProfesionalNombre"] = prof != null ? $"{prof.Nombre} {prof.Apellido}" : "Médico Asignado",
                    ["Especialidad"] = prof?.Especialidad?.Nombre ?? "Medicina General",
                    ["FechaAnterior"] = _reloj.AHoraDeLaClinica(fechaAnterior).ToString("dd/MM/yyyy HH:mm"),
                    ["FechaHora"] = _reloj.AHoraDeLaClinica(turno.FechaHora).ToString("dd/MM/yyyy HH:mm")
                }
            });
        }

        // Notificar Cancelación
        if (turno.Estado == "Cancelado" && estadoAnterior != "Cancelado" && pac != null && !string.IsNullOrWhiteSpace(pac.Email))
        {
            await _emailService.NotificarAsync(new Application.DTOs.Emails.NotificacionRequest
            {
                Destinatario = pac.Email,
                Evento = Domain.Constants.EventoNotificacion.TurnoCancelado,
                TurnoId = turno.Id,
                Datos = new Dictionary<string, string>
                {
                    ["PacienteNombre"] = $"{pac.Nombre} {pac.Apellido}",
                    ["ProfesionalNombre"] = prof != null ? $"{prof.Nombre} {prof.Apellido}" : "Médico Asignado",
                    ["FechaHora"] = _reloj.AHoraDeLaClinica(turno.FechaHora).ToString("dd/MM/yyyy HH:mm")
                }
            });
        }

        // Notificar Confirmación (solo en transición false -> true)
        if (turno.Confirmado && !confirmadoAnterior && pac != null && !string.IsNullOrWhiteSpace(pac.Email))
        {
            await _emailService.NotificarAsync(new Application.DTOs.Emails.NotificacionRequest
            {
                Destinatario = pac.Email,
                Evento = Domain.Constants.EventoNotificacion.TurnoConfirmado,
                TurnoId = turno.Id,
                Datos = new Dictionary<string, string>
                {
                    ["PacienteNombre"] = $"{pac.Nombre} {pac.Apellido}",
                    ["ProfesionalNombre"] = prof != null ? $"{prof.Nombre} {prof.Apellido}" : "Médico Asignado",
                    ["Especialidad"] = prof?.Especialidad?.Nombre ?? "Medicina General",
                    ["FechaHora"] = _reloj.AHoraDeLaClinica(turno.FechaHora).ToString("dd/MM/yyyy HH:mm")
                }
            });
        }

        return await ObtenerPorIdAsync(turno.Id);
    }

    public async Task<bool> EliminarAsync(int id)
    {
        var turno = await _context.Turnos.FindAsync(id);
        if (turno == null) return false;

        await VerificarQuePuedeOperarSobreAsync(turno.ProfesionalId);

        var pac = await _context.Pacientes.FindAsync(turno.PacienteId);
        var prof = await _context.Profesionales.FindAsync(turno.ProfesionalId);
        if (pac != null && !string.IsNullOrWhiteSpace(pac.Email))
        {
            await _emailService.NotificarAsync(new Application.DTOs.Emails.NotificacionRequest
            {
                Destinatario = pac.Email,
                Evento = Domain.Constants.EventoNotificacion.TurnoCancelado,
                TurnoId = turno.Id,
                Datos = new Dictionary<string, string>
                {
                    ["PacienteNombre"] = $"{pac.Nombre} {pac.Apellido}",
                    ["ProfesionalNombre"] = prof != null ? $"{prof.Nombre} {prof.Apellido}" : "Médico Asignado",
                    ["FechaHora"] = _reloj.AHoraDeLaClinica(turno.FechaHora).ToString("dd/MM/yyyy HH:mm")
                }
            });
        }

        _context.Turnos.Remove(turno);
        await _context.SaveChangesAsync();
        return true;
    }

    /// <summary>
    /// Un turno atendido o cancelado no se edita, y el estado solo avanza por
    /// los pasos que define <see cref="EstadosTurno"/>.
    /// </summary>
    private static void ValidarCambioDeEstado(Turno turno, EditarTurnoDto dto, DateTime fechaHoraUtc)
    {
        var nuevoEstado = string.IsNullOrWhiteSpace(dto.Estado) ? turno.Estado : dto.Estado.Trim();

        if (!EstadosTurno.EsValido(nuevoEstado))
        {
            throw new ValidationException($"\"{nuevoEstado}\" no es un estado de turno válido.");
        }

        if (EstadosTurno.EsFinal(turno.Estado))
        {
            var cambiaAlgo = nuevoEstado != turno.Estado
                || turno.FechaHora != fechaHoraUtc
                || turno.ProfesionalId != dto.ProfesionalId
                || turno.PacienteId != dto.PacienteId;
            if (cambiaAlgo)
            {
                throw new ConflictException(turno.Estado == EstadosTurno.Atendido
                    ? "Este turno ya fue atendido: forma parte de la historia clínica y no se puede modificar."
                    : "Este turno está cancelado y no se puede modificar. Si hace falta, dale un turno nuevo.");
            }
        }

        if (!EstadosTurno.PuedePasar(turno.Estado, nuevoEstado))
        {
            throw new ValidationException($"Un turno en estado \"{turno.Estado}\" no puede pasar a \"{nuevoEstado}\".");
        }
    }
}
