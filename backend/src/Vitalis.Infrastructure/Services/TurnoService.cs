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

    public Task<IEnumerable<TurnoDto>> ObtenerTodosAsync() => ObtenerAsync(null, null);

    public Task<IEnumerable<TurnoDto>> ObtenerDeHoyAsync()
    {
        var (desde, hasta) = HoyEnUtc();
        return ObtenerAsync(desde, hasta);
    }

    /// <summary>Inicio y fin de hoy en la clínica, en UTC.</summary>
    private (DateTime Desde, DateTime Hasta) HoyEnUtc()
    {
        var hoy = _reloj.AHoraDeLaClinica(DateTime.UtcNow).Date;
        return (DateTime.SpecifyKind(_reloj.DesdeHoraDeLaClinica(hoy), DateTimeKind.Utc),
                DateTime.SpecifyKind(_reloj.DesdeHoraDeLaClinica(hoy.AddDays(1)), DateTimeKind.Utc));
    }

    public async Task<IEnumerable<LlamadoSalaDto>> ObtenerParaPantallaSalaAsync()
    {
        var (desde, hasta) = HoyEnUtc();
        var filas = await _context.Turnos.AsNoTracking()
            .Where(t => t.FechaHora >= desde && t.FechaHora < hasta
                        && (t.Estado == EstadosTurno.EnEspera || t.Estado == EstadosTurno.EnAtencion))
            .OrderBy(t => t.FechaHora)
            .Select(t => new { t.Id, t.Paciente!.Nombre, t.Paciente!.Apellido, Profesional = t.Profesional!.Nombre + " " + t.Profesional!.Apellido, t.FechaHora, t.Estado })
            .ToListAsync();
        return filas.Select(f => new LlamadoSalaDto
        {
            TurnoId = f.Id,
            Paciente = LlamadoSalaDto.NombrePublico(f.Nombre, f.Apellido),
            Profesional = f.Profesional,
            FechaHora = f.FechaHora,
            Estado = f.Estado
        }).ToList();
    }

    private async Task<IEnumerable<TurnoDto>> ObtenerAsync(DateTime? desde, DateTime? hasta)
    {
        var consulta = _context.Turnos.AsQueryable();
        if (desde is DateTime d) consulta = consulta.Where(t => t.FechaHora >= d);
        if (hasta is DateTime h) consulta = consulta.Where(t => t.FechaHora < h);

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

        // 1. Días de atención: de lunes a viernes, salvo feriados.
        var sinAtencion = AgendaClinica.MotivoSinAtencion(horaClinica);
        if (sinAtencion != null)
        {
            throw new ValidationException(sinAtencion);
        }

        // 2. Horario de atención: el último turno empieza 19:30 y termina al cierre.
        //    Antes la API aceptaba las 20:00 y la pantalla no: un turno así no se
        //    podía editar nunca porque el botón de guardar quedaba deshabilitado.
        var hora = horaClinica.TimeOfDay;
        if (!AgendaClinica.EstaEnHorario(hora))
        {
            throw new ValidationException("Los turnos se dan de 8:00 a 19:30 (el último termina a las 20:00, el cierre).");
        }

        // 3. Grilla de 30 minutos: un turno a las 09:15 choca con el de las 09:00
        //    y con el de las 09:30, y la agenda pierde un lugar.
        if (!AgendaClinica.EsHorarioDeGrilla(hora))
        {
            throw new ValidationException("Los turnos se dan cada 30 minutos: en punto o y media (por ejemplo 9:00 o 9:30).");
        }

        // Dos turnos chocan si empiezan a menos de un turno de distancia
        // (AgendaClinica.SeSuperponen, escrito como rango para que lo traduzca la base).
        var inicioRango = fechaHora - AgendaClinica.Duracion;
        var finRango = fechaHora + AgendaClinica.Duracion;

        // 4. Superposición del Médico
        var existeSuperposicionMedico = await _context.Turnos
            .AnyAsync(t => t.ProfesionalId == profesionalId
                           && t.FechaHora > inicioRango
                           && t.FechaHora < finRango
                           && t.Estado != EstadosTurno.Cancelado
                           && t.Id != idExcluido);
        if (existeSuperposicionMedico)
        {
            throw new ConflictException("El médico ya tiene asignado un turno en ese rango horario (se requiere un intervalo de 30 minutos).");
        }

        // 5. Superposición del Paciente
        var existeSuperposicionPaciente = await _context.Turnos
            .AnyAsync(t => t.PacienteId == pacienteId
                           && t.FechaHora > inicioRango
                           && t.FechaHora < finRango
                           && t.Estado != EstadosTurno.Cancelado
                           && t.Id != idExcluido);
        if (existeSuperposicionPaciente)
        {
            throw new ConflictException("El paciente ya tiene otro turno programado en ese rango horario.");
        }

        // 6. Coincidencia con Agenda Bloqueada
        var turnoFin = fechaHora + AgendaClinica.Duracion;
        var estaBloqueado = await _context.BloqueosAgenda
            .AnyAsync(b => b.ProfesionalId == profesionalId
                           && b.FechaHoraInicio < turnoFin
                           && b.FechaHoraFin > fechaHora);
        if (estaBloqueado)
        {
            throw new ConflictException("El horario seleccionado está bloqueado por el médico.");
        }
    }

    /// <summary>
    /// La obra social de un turno es la del paciente o "Particular". Antes se
    /// elegía de la lista completa, sin relación con el paciente: se podía dar un
    /// turno "por OSDE" a un afiliado de PAMI, y el error recién aparecía al
    /// facturarle a la obra social equivocada.
    /// </summary>
    private async Task ValidarCoberturaAsync(int pacienteId, int obraSocialId)
    {
        var paciente = await _context.Pacientes.AsNoTracking()
            .Where(p => p.Id == pacienteId)
            .Select(p => new { p.ObraSocialId })
            .FirstOrDefaultAsync()
            ?? throw new ValidationException("El paciente indicado no existe.");

        if (paciente.ObraSocialId == obraSocialId)
        {
            return;
        }

        var esParticular = await _context.ObrasSociales
            .AnyAsync(o => o.Id == obraSocialId && o.Codigo == AgendaClinica.CodigoParticular);
        if (esParticular)
        {
            return;
        }

        throw new ValidationException(paciente.ObraSocialId is null
            ? "El paciente no tiene cobertura cargada: el turno va como Particular."
            : "La obra social del turno tiene que ser la del paciente o Particular.");
    }

    /// <summary>
    /// Los horarios de un día de la agenda de un profesional y el estado de cada
    /// uno, con las mismas reglas que <see cref="ValidarLógicaComplejaTurnoAsync"/>.
    /// La pantalla de turnos los muestra como botones: lo que no está libre ni
    /// se ofrece.
    /// </summary>
    public async Task<DisponibilidadDiaDto> ObtenerDisponibilidadAsync(
        int profesionalId, DateOnly fecha, int? pacienteId = null, int? excluirTurnoId = null)
    {
        // Un médico consulta su propia agenda, mande el id que mande.
        profesionalId = await ResolverProfesionalParaAgendarAsync(profesionalId);

        if (!await _context.Profesionales.AnyAsync(p => p.Id == profesionalId))
        {
            throw new NotFoundException("El profesional indicado no existe.");
        }

        var resultado = new DisponibilidadDiaDto
        {
            Fecha = fecha.ToString("yyyy-MM-dd"),
            ProfesionalId = profesionalId
        };

        var inicioDelDia = fecha.ToDateTime(TimeOnly.MinValue);
        var motivoSinAtencion = AgendaClinica.MotivoSinAtencion(inicioDelDia);
        if (motivoSinAtencion != null)
        {
            resultado.DiaDeAtencion = false;
            resultado.Motivo = motivoSinAtencion;
            return resultado;
        }
        resultado.DiaDeAtencion = true;

        var horarios = AgendaClinica.HorariosDelDia()
            .Select(h => (Hora: h, Utc: _reloj.DesdeHoraDeLaClinica(inicioDelDia + h)))
            .ToList();

        var desde = horarios[0].Utc - AgendaClinica.Duracion;
        var hasta = horarios[^1].Utc + AgendaClinica.Duracion;

        var turnosDelMedico = await _context.Turnos.AsNoTracking()
            .Where(t => t.ProfesionalId == profesionalId
                        && t.FechaHora > desde && t.FechaHora < hasta
                        && t.Estado != EstadosTurno.Cancelado
                        && t.Id != excluirTurnoId)
            .Select(t => t.FechaHora)
            .ToListAsync();

        var turnosDelPaciente = pacienteId is null
            ? new List<DateTime>()
            : await _context.Turnos.AsNoTracking()
                .Where(t => t.PacienteId == pacienteId
                            && t.FechaHora > desde && t.FechaHora < hasta
                            && t.Estado != EstadosTurno.Cancelado
                            && t.Id != excluirTurnoId)
                .Select(t => t.FechaHora)
                .ToListAsync();

        var bloqueos = await _context.BloqueosAgenda.AsNoTracking()
            .Where(b => b.ProfesionalId == profesionalId
                        && b.FechaHoraInicio < hasta && b.FechaHoraFin > desde)
            .Select(b => new { b.FechaHoraInicio, b.FechaHoraFin })
            .ToListAsync();

        var ahora = DateTime.UtcNow;
        foreach (var (hora, utc) in horarios)
        {
            var fin = utc + AgendaClinica.Duracion;
            string estado;
            if (utc < ahora)
                estado = EstadosHorario.Pasado;
            else if (bloqueos.Any(b => b.FechaHoraInicio < fin && b.FechaHoraFin > utc))
                estado = EstadosHorario.Bloqueado;
            else if (turnosDelMedico.Any(t => AgendaClinica.SeSuperponen(t, utc)))
                estado = EstadosHorario.Ocupado;
            else if (turnosDelPaciente.Any(t => AgendaClinica.SeSuperponen(t, utc)))
                estado = EstadosHorario.PacienteOcupado;
            else
                estado = EstadosHorario.Libre;

            resultado.Horarios.Add(new HorarioAgendaDto
            {
                FechaHora = utc,
                Hora = hora.ToString(@"hh\:mm"),
                Estado = estado
            });
        }

        return resultado;
    }

    /// <summary>
    /// La agenda (dar, reprogramar, confirmar, cancelar o marcar ausente) es tarea
    /// de recepción. El médico solo mueve a SUS pacientes entre la sala y el
    /// consultorio; la atención la cierra al registrar la consulta (03/12).
    /// </summary>
    private const string AgendaEsDeRecepcion =
        "La agenda la maneja recepción: el médico solo llama al paciente desde la sala y registra la atención.";

    public async Task<TurnoDto> CrearAsync(CrearTurnoDto dto)
    {
        if (_usuarioActual.EsMedico)
        {
            // Sin ficha profesional, el mensaje de siempre; con ficha, la regla del rol.
            if (await _usuarioActual.ObtenerProfesionalIdAsync() is null)
                throw new ForbiddenException("Su usuario no esta vinculado a una ficha profesional, por lo que no puede agendar turnos.");
            throw new ForbiddenException(AgendaEsDeRecepcion);
        }

        // Se normaliza a Utc antes de usarla en cualquier lado: tanto la validación
        // (que consulta la base) como la entidad necesitan Kind=Utc, porque Npgsql
        // rechaza DateTimeKind.Unspecified tanto en parámetros de consulta como al guardar.
        var fechaHoraUtc = DateTime.SpecifyKind(dto.FechaHora, DateTimeKind.Utc);

        // Un medico solo agenda turnos para si mismo: el ProfesionalId que venga
        // en el cuerpo se ignora. El dato que identifica a quien opera sale del
        // token, nunca del pedido.
        dto.ProfesionalId = await ResolverProfesionalParaAgendarAsync(dto.ProfesionalId);

        await ValidarLógicaComplejaTurnoAsync(dto.PacienteId, dto.ProfesionalId, fechaHoraUtc);
        await ValidarCoberturaAsync(dto.PacienteId, dto.ObraSocialId);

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

        // Editar un turno es reprogramarlo, confirmarlo o moverlo por la sala de
        // espera. Cambiarle el paciente o el médico es, en realidad, dar otro turno:
        // se cancela este y se reserva uno nuevo, y cada paciente recibe su aviso.
        // H-37: un turno pasa a Atendido cuando se registra su atención (la
        // consulta), nunca con un botón suelto. Antes la sala de espera lo
        // marcaba Atendido sin consulta y la historia clínica quedaba sin el
        // registro de esa actuación (Ley 26.529, art. 12: toda actuación).
        var nuevoEstadoPedido = string.IsNullOrWhiteSpace(dto.Estado) ? turno.Estado : dto.Estado.Trim();

        if (_usuarioActual.EsMedico)
        {
            var soloSala = nuevoEstadoPedido is EstadosTurno.EnEspera or EstadosTurno.EnAtencion
                           && turno.Estado is EstadosTurno.EnEspera or EstadosTurno.EnAtencion;
            var sinOtrosCambios = (DateTime.SpecifyKind(dto.FechaHora, DateTimeKind.Utc) - turno.FechaHora).Duration() < TimeSpan.FromMinutes(1)
                                  && dto.ObraSocialId == turno.ObraSocialId && dto.PacienteId == turno.PacienteId;
            if (!(soloSala || nuevoEstadoPedido == turno.Estado) || !sinOtrosCambios)
                throw new ForbiddenException(AgendaEsDeRecepcion);
            // Lo que el médico no maneja queda como estaba, mande lo que mande el pedido.
            dto.FechaHora = turno.FechaHora;
            dto.Confirmado = turno.Confirmado;
        }

        // Ausente: solo cuando la hora del turno ya pasó (no se puede faltar a futuro).
        if (nuevoEstadoPedido == EstadosTurno.Ausente && turno.Estado != EstadosTurno.Ausente && turno.FechaHora > DateTime.UtcNow)
        {
            throw new ConflictException("Todavía no es la hora del turno: un paciente se marca ausente cuando la hora ya pasó.");
        }
        if (nuevoEstadoPedido == EstadosTurno.Atendido && turno.Estado != EstadosTurno.Atendido
            && !await _context.ConsultasMedicas.AnyAsync(c => c.TurnoId == turno.Id))
        {
            throw new ConflictException("Un turno queda atendido al registrar la consulta: finalizá la atención desde la pantalla de atención.");
        }

        // H-42: un paciente llega a la sala el día de su turno. Antes la sala de
        // espera dejaba marcar "en sala" un turno de otro día, y a partir de ahí
        // registrar su atención y facturarla antes de que ocurriera.
        if (nuevoEstadoPedido is EstadosTurno.EnEspera or EstadosTurno.EnAtencion && nuevoEstadoPedido != turno.Estado)
        {
            var diaDelTurno = _reloj.AHoraDeLaClinica(turno.FechaHora).Date;
            var hoy = _reloj.AHoraDeLaClinica(DateTime.UtcNow).Date;
            if (diaDelTurno != hoy)
            {
                throw new ConflictException(diaDelTurno > hoy
                    ? "El turno es de otro día: el paciente se marca en sala el día de su turno."
                    : "El turno es de un día anterior: ya no se puede pasar a la sala de espera.");
            }
        }

        if (dto.PacienteId != turno.PacienteId)
        {
            throw new ValidationException("El paciente de un turno no se cambia: cancelalo y dale un turno nuevo al otro paciente.");
        }
        if (dto.ProfesionalId != turno.ProfesionalId)
        {
            throw new ValidationException("El médico de un turno no se cambia: cancelalo y dale un turno nuevo con el otro médico.");
        }

        if (turno.FechaHora != fechaHoraUtc)
        {
            // Un paciente que ya llegó a la sala o está en el consultorio no se
            // reprograma: primero se vuelve atrás en la sala de espera o se cancela.
            if (turno.Estado is not (EstadosTurno.Solicitado or EstadosTurno.Confirmado))
            {
                throw new ConflictException($"Un turno \"{turno.Estado}\" ya no se reprograma: solo los pendientes o confirmados.");
            }

            await ValidarLógicaComplejaTurnoAsync(dto.PacienteId, dto.ProfesionalId, fechaHoraUtc, id);
        }

        if (dto.ObraSocialId != turno.ObraSocialId)
        {
            await ValidarCoberturaAsync(dto.PacienteId, dto.ObraSocialId);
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
        if (_usuarioActual.EsMedico) throw new ForbiddenException(AgendaEsDeRecepcion);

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
