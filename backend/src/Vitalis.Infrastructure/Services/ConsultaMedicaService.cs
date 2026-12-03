using Microsoft.EntityFrameworkCore;
using Vitalis.Application.DTOs.Consultas;
using Vitalis.Application.Interfaces;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Domain.Exceptions;
using Vitalis.Infrastructure.Data;

namespace Vitalis.Infrastructure.Services;

public class ConsultaMedicaService : IConsultaMedicaService
{
    private readonly VitalisDbContext _context;
    private readonly IEmailService _emailService;
    private readonly IUsuarioActual _usuarioActual;
    private readonly IRelojClinica _reloj;

    public ConsultaMedicaService(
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

    /// <summary>
    /// Un medico solo puede operar sobre los turnos que tiene asignados. Para el
    /// resto de los roles (administrador) no se restringe.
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
                "Su usuario no esta vinculado a una ficha profesional, por lo que no puede registrar atenciones.");
        }

        if (miProfesionalId != profesionalDelTurnoId)
        {
            throw new ForbiddenException(
                "El turno pertenece a otro profesional. Solo el medico asignado puede registrar la atencion.");
        }
    }

    private static readonly string[] TablasDeLaHistoria = { "consultas_medicas", "prescripciones", "alergias", "antecedentes_clinicos" };

    private static string NombreDeLoLeido(string tabla) => tabla switch
    {
        "consultas_medicas" => "consultas",
        "prescripciones" => "recetas",
        "alergias" => "alergias",
        "antecedentes_clinicos" => "antecedentes",
        _ => tabla
    };

    public async Task<List<AccesoHistoriaDto>> ObtenerAccesosAsync(int pacienteId, int cantidad = 15)
    {
        // Las lecturas se registran con la tabla de consultas y, como clave, el id
        // del paciente (RegistrarAccesoAsync). Ver los accesos NO se registra a su
        // vez como un acceso: no muestra contenido clínico.
        // Una apertura de la historia lee consultas, recetas, alergias y antecedentes
        // (un registro por cada uno). Se agrupan por usuario y minuto: es UNA apertura
        // con todo lo que se leyó.
        var clave = pacienteId.ToString();
        var lecturas = await _context.Auditorias.AsNoTracking()
            .Where(a => a.Accion == "CONSULTAR" && TablasDeLaHistoria.Contains(a.Tabla) && a.ClavePrimaria == clave)
            .OrderByDescending(a => a.Fecha)
            .Take(400)
            .Select(a => new { a.UsuarioEmail, a.Fecha, a.Tabla })
            .ToListAsync();
        return lecturas
            .GroupBy(l => new { Usuario = l.UsuarioEmail ?? "sistema", Minuto = new DateTime(l.Fecha.Year, l.Fecha.Month, l.Fecha.Day, l.Fecha.Hour, l.Fecha.Minute, 0, DateTimeKind.Utc) })
            .Select(g => new AccesoHistoriaDto
            {
                Usuario = g.Key.Usuario,
                Fecha = g.Max(x => x.Fecha),
                Que = g.Select(x => NombreDeLoLeido(x.Tabla)).Distinct().OrderBy(x => x).ToList()
            })
            .OrderByDescending(a => a.Fecha)
            .Take(Math.Clamp(cantidad, 1, 100))
            .ToList();
    }

    public async Task<List<ConsultaMedicaDto>> ObtenerPorPacienteAsync(int pacienteId)
    {
        // Abrir la historia clinica de un paciente es un acceso a datos sensibles
        // de salud y queda registrado, aunque no se modifique nada.
        await _context.RegistrarAccesoAsync(
            tabla: "consultas_medicas",
            clavePrimaria: pacienteId.ToString(),
            detalle: $"Consulta de la historia clinica del paciente {pacienteId}");

        return await _context.ConsultasMedicas
            .Include(c => c.Paciente)
            .Include(c => c.Profesional)
            .Where(c => c.PacienteId == pacienteId)
            .OrderByDescending(c => c.Fecha)
            .Select(c => new ConsultaMedicaDto
            {
                Id = c.Id,
                PacienteId = c.PacienteId,
                PacienteNombre = c.Paciente.Nombre + " " + c.Paciente.Apellido,
                ProfesionalId = c.ProfesionalId,
                ProfesionalNombre = c.Profesional.Nombre + " " + c.Profesional.Apellido,
                TurnoId = c.TurnoId,
                Fecha = c.Fecha,
                MotivoConsulta = c.MotivoConsulta,
                Diagnostico = c.Diagnostico,
                Evolucion = c.Evolucion,
                Indicaciones = c.Indicaciones,
                Observaciones = c.Observaciones,
                EstudioAdjuntoUrl = c.EstudioAdjuntoUrl
            })
            .ToListAsync();
    }

    public async Task<ConsultaMedicaDto?> ObtenerPorIdAsync(int id)
    {
        return await _context.ConsultasMedicas
            .Include(c => c.Paciente)
            .Include(c => c.Profesional)
            .Where(c => c.Id == id)
            .Select(c => new ConsultaMedicaDto
            {
                Id = c.Id,
                PacienteId = c.PacienteId,
                PacienteNombre = c.Paciente.Nombre + " " + c.Paciente.Apellido,
                ProfesionalId = c.ProfesionalId,
                ProfesionalNombre = c.Profesional.Nombre + " " + c.Profesional.Apellido,
                TurnoId = c.TurnoId,
                Fecha = c.Fecha,
                MotivoConsulta = c.MotivoConsulta,
                Diagnostico = c.Diagnostico,
                Evolucion = c.Evolucion,
                Indicaciones = c.Indicaciones,
                Observaciones = c.Observaciones,
                EstudioAdjuntoUrl = c.EstudioAdjuntoUrl
            })
            .FirstOrDefaultAsync();
    }

    /// <summary>
    /// Plazo en que el autor puede corregir una consulta ya asentada. Pasado ese
    /// plazo queda cerrada: la historia clínica informatizada tiene que asegurar
    /// la inalterabilidad de lo registrado (Ley 26.529, art. 13). La auditoría
    /// conserva igual el antes y el después de cada corrección.
    /// </summary>
    public static readonly TimeSpan PlazoDeCorreccion = TimeSpan.FromHours(24);

    /// <summary>
    /// Registra la atención de un turno: la consulta, la receta si la hay, y el
    /// cierre del turno como Atendido, en un solo guardado (una transacción).
    ///
    /// Hallazgos H-36 y H-37 (02/12/2026): antes se podía registrar una consulta
    /// sobre un turno en cualquier estado (cancelado, sin que el paciente llegara)
    /// y más de una por turno; y la receta se emitía aparte, de modo que la
    /// consulta podía quedar guardada y la receta no.
    /// </summary>
    public async Task<ConsultaMedicaDto> CrearAsync(CrearConsultaDto dto)
    {
        // TurnoId/PacienteId/ProfesionalId son FKs requeridas en la entidad ConsultaMedica
        // (navegaciones no-nulas): antes de este chequeo el servicio no validaba que
        // existieran, lo que permitía crear consultas "huérfanas" apuntando a ids
        // inexistentes. Ver hallazgo en task.md (semana 3).
        var turno = await _context.Turnos.FindAsync(dto.TurnoId)
            ?? throw new NotFoundException("Turno no encontrado.");

        // Un medico solo registra atenciones sobre sus propios turnos.
        await VerificarQuePuedeOperarSobreAsync(turno.ProfesionalId);

        // Solo se atiende a quien está en la sala o en el consultorio.
        if (turno.Estado is not (EstadosTurno.EnEspera or EstadosTurno.EnAtencion))
        {
            throw new ConflictException(turno.Estado switch
            {
                EstadosTurno.Atendido => "Este turno ya tiene su atención registrada.",
                EstadosTurno.Cancelado => "El turno está cancelado: no se puede registrar una atención.",
                EstadosTurno.Ausente => "El paciente figura ausente: no se puede registrar una atención.",
                _ => "El paciente todavía no llegó: la atención se registra cuando está en la sala o en el consultorio."
            });
        }
        if (await _context.ConsultasMedicas.AnyAsync(c => c.TurnoId == turno.Id))
        {
            throw new ConflictException("Este turno ya tiene su atención registrada.");
        }

        var motivo = (dto.MotivoConsulta ?? string.Empty).Trim();
        if (motivo.Length == 0)
        {
            throw new ValidationException("El motivo de consulta es obligatorio.");
        }

        // El paciente y el profesional se toman DEL TURNO, no del cuerpo del
        // pedido. Antes venian del navegador, de modo que un cliente podia
        // guardar una consulta atribuida a un profesional o a un paciente que
        // no tenian nada que ver con el turno. El turno es la fuente de verdad.
        var consulta = new ConsultaMedica
        {
            PacienteId = turno.PacienteId,
            ProfesionalId = turno.ProfesionalId,
            TurnoId = turno.Id,
            Fecha = DateTime.UtcNow,
            MotivoConsulta = motivo,
            Diagnostico = dto.Diagnostico,
            Evolucion = dto.Evolucion,
            Indicaciones = dto.Indicaciones,
            Observaciones = dto.Observaciones,
            EstudioAdjuntoUrl = dto.EstudioAdjuntoUrl
        };
        _context.ConsultasMedicas.Add(consulta);

        Prescripcion? receta = null;
        if (dto.Receta is not null && dto.Receta.Detalles.Count > 0)
        {
            receta = await ArmarRecetaAsync(consulta, dto.Receta);
            _context.Prescripciones.Add(receta);
        }

        turno.Estado = EstadosTurno.Atendido;
        turno.Confirmado = true;

        // Un solo SaveChanges: consulta, receta y turno se guardan juntos o no se
        // guarda nada.
        await _context.SaveChangesAsync();

        var pac = await _context.Pacientes.FindAsync(consulta.PacienteId);
        var prof = await _context.Profesionales.FindAsync(consulta.ProfesionalId);
        if (pac != null && !string.IsNullOrWhiteSpace(pac.Email))
        {
            await _emailService.NotificarAsync(new Application.DTOs.Emails.NotificacionRequest
            {
                Destinatario = pac.Email,
                Evento = Domain.Constants.EventoNotificacion.ResumenConsulta,
                TurnoId = consulta.TurnoId,
                Datos = new Dictionary<string, string>
                {
                    ["PacienteNombre"] = $"{pac.Nombre} {pac.Apellido}",
                    ["ProfesionalNombre"] = prof != null ? $"{prof.Nombre} {prof.Apellido}" : "Médico Tratante",
                    // Sin indicaciones ni diagnóstico: son datos de salud y no
                    // viajan por correo. El paciente los ve en el portal.
                    ["FechaHora"] = _reloj.AHoraDeLaClinica(consulta.Fecha).ToString("dd/MM/yyyy HH:mm")
                }
            });

            if (receta != null && prof != null)
            {
                await _emailService.NotificarAsync(new Application.DTOs.Emails.NotificacionRequest
                {
                    Destinatario = pac.Email,
                    Evento = Domain.Constants.EventoNotificacion.NuevaPrescripcion,
                    TurnoId = consulta.TurnoId,
                    // Sin medicamentos ni dosis: datos de salud.
                    Datos = new Dictionary<string, string>
                    {
                        ["PacienteNombre"] = $"{pac.Nombre} {pac.Apellido}",
                        ["ProfesionalNombre"] = $"{prof.Nombre} {prof.Apellido}"
                    }
                });
            }
        }

        return await ObtenerPorIdAsync(consulta.Id) ?? throw new Exception("Error al crear consulta");
    }

    private async Task<Prescripcion> ArmarRecetaAsync(ConsultaMedica consulta, RecetaDeLaAtencionDto dto)
    {
        var ids = dto.Detalles.Select(d => d.MedicamentoId).Distinct().ToList();
        var activos = await _context.Medicamentos
            .Where(m => ids.Contains(m.Id) && m.Activo)
            .Select(m => m.Id)
            .ToListAsync();
        var faltante = ids.FirstOrDefault(id => !activos.Contains(id));
        if (faltante != 0)
        {
            throw new NotFoundException($"Medicamento con id {faltante} no encontrado o dado de baja.");
        }

        foreach (var d in dto.Detalles)
        {
            if (string.IsNullOrWhiteSpace(d.Dosis) || string.IsNullOrWhiteSpace(d.Frecuencia) || string.IsNullOrWhiteSpace(d.Duracion))
                throw new ValidationException("Cada medicamento de la receta lleva dosis, frecuencia y duración.");
            if (d.Cantidad is < 1 or > 99)
                throw new ValidationException("La cantidad de envases va de 1 a 99.");
        }

        return new Prescripcion
        {
            ConsultaMedica = consulta,
            PacienteId = consulta.PacienteId,
            ProfesionalId = consulta.ProfesionalId,
            Fecha = consulta.Fecha,
            Observaciones = dto.Observaciones,
            Detalles = dto.Detalles.Select(d => new PrescripcionDetalle
            {
                MedicamentoId = d.MedicamentoId,
                Dosis = d.Dosis.Trim(),
                Frecuencia = d.Frecuencia.Trim(),
                Duracion = d.Duracion.Trim(),
                Indicaciones = d.Indicaciones,
                Cantidad = d.Cantidad
            }).ToList()
        };
    }

    public async Task<ConsultaMedicaDto?> EditarAsync(int id, EditarConsultaDto dto)
    {
        var consulta = await _context.ConsultasMedicas.FindAsync(id);
        if (consulta == null) return null;

        // Editar la historia clinica de un paciente ajeno es tan grave como crearla.
        await VerificarQuePuedeOperarSobreAsync(consulta.ProfesionalId);

        // H-38: lo asentado no se modifica indefinidamente. El autor puede
        // corregir dentro del plazo; después la consulta queda cerrada.
        if (DateTime.UtcNow - consulta.Fecha > PlazoDeCorreccion)
        {
            throw new ConflictException(
                "La consulta quedó cerrada: pasadas 24 horas lo asentado en la historia clínica no se modifica (Ley 26.529, art. 13). Registrá la aclaración en la próxima atención.");
        }

        var motivo = (dto.MotivoConsulta ?? string.Empty).Trim();
        if (motivo.Length == 0)
        {
            throw new ValidationException("El motivo de consulta es obligatorio.");
        }

        consulta.MotivoConsulta = motivo;
        consulta.Diagnostico = dto.Diagnostico;
        consulta.Evolucion = dto.Evolucion;
        consulta.Indicaciones = dto.Indicaciones;
        consulta.Observaciones = dto.Observaciones;
        consulta.EstudioAdjuntoUrl = dto.EstudioAdjuntoUrl;

        await _context.SaveChangesAsync();
        return await ObtenerPorIdAsync(id);
    }

    public async Task<List<AntecedenteDto>> ObtenerAntecedentesAsync(int pacienteId)
    {
        // Leer antecedentes también es leer datos de salud: queda registrado (03/12).
        await _context.RegistrarAccesoAsync("antecedentes_clinicos", pacienteId.ToString(),
            $"Consulta de los antecedentes del paciente {pacienteId}");
        return await _context.AntecedentesClinicos
            .Where(a => a.PacienteId == pacienteId)
            .OrderByDescending(a => a.FechaRegistro)
            .Select(a => new AntecedenteDto
            {
                Id = a.Id,
                PacienteId = a.PacienteId,
                Tipo = a.Tipo,
                Descripcion = a.Descripcion,
                FechaRegistro = a.FechaRegistro
            })
            .ToListAsync();
    }

    public async Task<AntecedenteDto> CrearAntecedenteAsync(CrearAntecedenteDto dto)
    {
        var ant = new AntecedenteClinico
        {
            PacienteId = dto.PacienteId,
            Tipo = dto.Tipo,
            Descripcion = dto.Descripcion,
            FechaRegistro = DateTime.UtcNow
        };
        _context.AntecedentesClinicos.Add(ant);
        await _context.SaveChangesAsync();
        return new AntecedenteDto
        {
            Id = ant.Id,
            PacienteId = ant.PacienteId,
            Tipo = ant.Tipo,
            Descripcion = ant.Descripcion,
            FechaRegistro = ant.FechaRegistro
        };
    }

    public async Task<List<AlergiaDto>> ObtenerAlergiasAsync(int pacienteId)
    {
        await _context.RegistrarAccesoAsync("alergias", pacienteId.ToString(),
            $"Consulta de las alergias del paciente {pacienteId}");
        return await _context.Alergias
            .Where(a => a.PacienteId == pacienteId && a.Activa)
            .Select(a => new AlergiaDto
            {
                Id = a.Id,
                PacienteId = a.PacienteId,
                Sustancia = a.Sustancia,
                Reaccion = a.Reaccion,
                Severidad = a.Severidad,
                Activa = a.Activa
            })
            .ToListAsync();
    }

    public async Task<AlergiaDto> CrearAlergiaAsync(CrearAlergiaDto dto)
    {
        var al = new Alergia
        {
            PacienteId = dto.PacienteId,
            Sustancia = dto.Sustancia,
            Reaccion = dto.Reaccion,
            Severidad = dto.Severidad,
            Activa = true
        };
        _context.Alergias.Add(al);
        await _context.SaveChangesAsync();
        return new AlergiaDto
        {
            Id = al.Id,
            PacienteId = al.PacienteId,
            Sustancia = al.Sustancia,
            Reaccion = al.Reaccion,
            Severidad = al.Severidad,
            Activa = al.Activa
        };
    }
}
