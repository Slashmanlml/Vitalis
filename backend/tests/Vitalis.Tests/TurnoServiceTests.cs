using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Vitalis.Application.DTOs.Emails;
using Vitalis.Application.DTOs.Turnos;
using Vitalis.Application.Interfaces;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Domain.Exceptions;
using Vitalis.Infrastructure.Data;
using Vitalis.Infrastructure.Services;
using Xunit;

namespace Vitalis.Tests;

public class NoOpEmailService : IEmailService
{
    public bool DebeFallar { get; set; }
    public List<NotificacionRequest> NotificacionesEnviadas { get; } = new();

    public Task<bool> NotificarAsync(NotificacionRequest request)
    {
        if (DebeFallar) return Task.FromResult(false);
        NotificacionesEnviadas.Add(request);
        return Task.FromResult(true);
    }

    public Task<IEnumerable<EmailLog>> GetEmailLogsAsync(string? origen = null, string? evento = null, string? estado = null) =>
        Task.FromResult<IEnumerable<EmailLog>>(new List<EmailLog>());

}

public class TurnoServiceTests
{
    private readonly ITurnoService _service;
    private readonly VitalisDbContext _context;
    private readonly UsuarioActualDePrueba _usuarioActual = new();
    private readonly RelojDePrueba _reloj = new();
    private readonly NoOpEmailService _emailService;

    public TurnoServiceTests()
    {
        var options = new DbContextOptionsBuilder<VitalisDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        _context = new VitalisDbContext(options, new HttpContextAccessor());
        _emailService = new NoOpEmailService();
        _service = new TurnoService(_context, _emailService, _usuarioActual, _reloj);

        SeedRelatedEntities();
    }

    private void SeedRelatedEntities()
    {
        var os = new ObraSocial { Id = 1, Nombre = "OSDE", Codigo = "OSDE", Activa = true };
        _context.ObrasSociales.Add(os);

        var pac = new Paciente
        {
            Id = 1,
            Nombre = "Juan",
            Apellido = "Perez",
            Dni = "12345678",
            Email = "juan.perez@test.com",
            FechaNacimiento = new DateTime(1990, 1, 1),
            ObraSocialId = 1,
            Activo = true,
            FechaCreacion = DateTime.UtcNow
        };
        _context.Pacientes.Add(pac);

        var esp = new Especialidad { Id = 1, Nombre = "Cardiologia", Descripcion = "Cardio" };
        _context.Especialidades.Add(esp);

        var prof = new Profesional
        {
            Id = 1,
            Nombre = "Alejandro",
            Apellido = "Gomez",
            Matricula = "MP-1001",
            EspecialidadId = 1,
            Activo = true
        };
        _context.Profesionales.Add(prof);

        _context.SaveChanges();
    }

    [Fact]
    public async Task CrearAsync_Should_Add_Turno_When_Valid()
    {
        // Arrange
        var dto = new CrearTurnoDto
        {
            PacienteId = 1,
            ProfesionalId = 1,
            ObraSocialId = 1,
            FechaHora = ProximoHorarioLaboralValido()
        };

        // Act
        var result = await _service.CrearAsync(dto);

        // Assert
        result.Should().NotBeNull();
        result.Id.Should().BeGreaterThan(0);
        result.Confirmado.Should().BeFalse();
        result.Estado.Should().Be("Solicitado");
    }

    [Fact]
    public async Task CrearAsync_GeneraNotificacionTurnoCreado()
    {
        // Arrange
        var dto = new CrearTurnoDto
        {
            PacienteId = 1,
            ProfesionalId = 1,
            ObraSocialId = 1,
            FechaHora = ProximoHorarioLaboralValido()
        };

        // Act
        var result = await _service.CrearAsync(dto);

        // Assert
        _emailService.NotificacionesEnviadas.Should().ContainSingle();
        var notif = _emailService.NotificacionesEnviadas.First();
        notif.Evento.Should().Be(EventoNotificacion.TurnoCreado);
        notif.Destinatario.Should().Be("juan.perez@test.com");
        notif.TurnoId.Should().Be(result.Id);
    }

    [Fact]
    public async Task CrearAsync_CuandoEnvioNotificacionFalla_TurnoSeCreaIgual()
    {
        // Arrange
        _emailService.DebeFallar = true;
        var dto = new CrearTurnoDto
        {
            PacienteId = 1,
            ProfesionalId = 1,
            ObraSocialId = 1,
            FechaHora = ProximoHorarioLaboralValido()
        };

        // Act
        var result = await _service.CrearAsync(dto);

        // Assert
        result.Should().NotBeNull();
        result.Id.Should().BeGreaterThan(0);
        var enDb = await _context.Turnos.FindAsync(result.Id);
        enDb.Should().NotBeNull();
    }

    [Fact]
    public async Task EditarAsync_ConfirmarTurnoYaConfirmado_NoGeneraSegundoCorreo()
    {
        // Arrange
        var fecha = ProximoHorarioLaboralValido();
        var turno = await _service.CrearAsync(new CrearTurnoDto
        {
            PacienteId = 1,
            ProfesionalId = 1,
            ObraSocialId = 1,
            FechaHora = fecha
        });
        _emailService.NotificacionesEnviadas.Clear();

        // Act 1: Primera confirmación (false -> true)
        await _service.EditarAsync(turno.Id, new EditarTurnoDto
        {
            PacienteId = 1,
            ProfesionalId = 1,
            ObraSocialId = 1,
            FechaHora = fecha,
            Confirmado = true,
            Estado = "Confirmado"
        });

        _emailService.NotificacionesEnviadas.Should().ContainSingle(n => n.Evento == EventoNotificacion.TurnoConfirmado);
        _emailService.NotificacionesEnviadas.Clear();

        // Act 2: Segunda edición con Confirmado = true (sin transición)
        await _service.EditarAsync(turno.Id, new EditarTurnoDto
        {
            PacienteId = 1,
            ProfesionalId = 1,
            ObraSocialId = 1,
            FechaHora = fecha,
            Confirmado = true,
            Estado = "Confirmado"
        });

        // Assert
        _emailService.NotificacionesEnviadas.Should().BeEmpty();
    }

    [Fact]
    public async Task CrearAsync_Should_Throw_ValidationException_When_FechaHora_In_Past()
    {
        // Arrange
        var dto = new CrearTurnoDto
        {
            PacienteId = 1,
            ProfesionalId = 1,
            ObraSocialId = 1,
            FechaHora = DateTime.UtcNow.AddDays(-1)
        };

        // Act
        var act = async () => await _service.CrearAsync(dto);

        // Assert
        await act.Should().ThrowAsync<ValidationException>()
            .WithMessage("No se pueden agendar turnos en el pasado.");
    }

    [Fact]
    public async Task CrearAsync_Should_Throw_ConflictException_When_Overlapping_Appointment_Exists()
    {
        // Arrange
        var fecha = ProximoHorarioLaboralValido();
        var dto1 = new CrearTurnoDto
        {
            PacienteId = 1,
            ProfesionalId = 1,
            ObraSocialId = 1,
            FechaHora = fecha
        };
        var dto2 = new CrearTurnoDto
        {
            PacienteId = 1,
            ProfesionalId = 1,
            ObraSocialId = 1,
            FechaHora = fecha
        };

        // Act & Assert
        await _service.CrearAsync(dto1);

        var act = async () => await _service.CrearAsync(dto2);
        await act.Should().ThrowAsync<ConflictException>()
            .WithMessage("El médico ya tiene asignado un turno en ese rango horario (se requiere un intervalo de 30 minutos).");
    }

    [Fact]
    public async Task EditarAsync_CambiarFecha_GeneraNotificacionDeReprogramacion()
    {
        // Arrange: un turno ya creado, y limpiamos el correo de creación
        var fechaOriginal = ProximoHorarioLaboralValido();
        var turno = await _service.CrearAsync(new CrearTurnoDto
        {
            PacienteId = 1,
            ProfesionalId = 1,
            ObraSocialId = 1,
            FechaHora = fechaOriginal
        });
        _emailService.NotificacionesEnviadas.Clear();

        var fechaNueva = fechaOriginal.AddHours(2);

        // Act
        await _service.EditarAsync(turno.Id, new EditarTurnoDto
        {
            PacienteId = 1,
            ProfesionalId = 1,
            ObraSocialId = 1,
            FechaHora = fechaNueva,
            Confirmado = false,
            Estado = "Solicitado"
        });

        // Assert: el evento debe ser Reprogramado, NO TurnoCreado. Antes de este
        // arreglo el paciente recibía un correo de "turno reservado con éxito"
        // cuando en realidad le habían movido la fecha.
        _emailService.NotificacionesEnviadas.Should().ContainSingle();
        var notif = _emailService.NotificacionesEnviadas.First();
        notif.Evento.Should().Be(EventoNotificacion.TurnoReprogramado);
        notif.TurnoId.Should().Be(turno.Id);
        notif.Datos.Should().ContainKey("FechaAnterior");
        // Hora de la clínica, no la del servidor: con ToLocalTime() la prueba solo
        // pasaba en una máquina configurada en hora argentina (falló en la CI, en UTC).
        notif.Datos!["FechaAnterior"].Should().Be(_reloj.AHoraDeLaClinica(fechaOriginal).ToString("dd/MM/yyyy HH:mm"));
        notif.Datos["FechaHora"].Should().Be(_reloj.AHoraDeLaClinica(fechaNueva).ToString("dd/MM/yyyy HH:mm"));
    }

    [Fact]
    public async Task EditarAsync_SinCambiarFecha_NoGeneraNotificacionDeReprogramacion()
    {
        // Arrange
        var fecha = ProximoHorarioLaboralValido();
        var turno = await _service.CrearAsync(new CrearTurnoDto
        {
            PacienteId = 1,
            ProfesionalId = 1,
            ObraSocialId = 1,
            FechaHora = fecha
        });
        _emailService.NotificacionesEnviadas.Clear();

        // Act: se edita el turno pero la fecha queda igual
        await _service.EditarAsync(turno.Id, new EditarTurnoDto
        {
            PacienteId = 1,
            ProfesionalId = 1,
            ObraSocialId = 1,
            FechaHora = fecha,
            Confirmado = false,
            Estado = "Solicitado"
        });

        // Assert
        _emailService.NotificacionesEnviadas
            .Should().NotContain(n => n.Evento == EventoNotificacion.TurnoReprogramado);
    }

    // ---------------------------------------------------------------------
    // El filtrado por profesional se hacia en el navegador: el backend devolvia
    // la agenda completa de la clinica y el frontend escondia lo ajeno con un
    // .filter(). Los datos igual viajaban, y se veian abriendo las herramientas
    // de desarrollo. Estas pruebas fijan que el filtrado ocurra en el servidor.
    // ---------------------------------------------------------------------

    [Fact]
    public async Task ObtenerTodosAsync_Medico_SoloDevuelveSusPropiosTurnos()
    {
        // Arrange: dos profesionales con un turno cada uno
        _context.Profesionales.Add(new Profesional
        {
            Id = 2,
            Nombre = "Laura",
            Apellido = "Martinez",
            Matricula = "MP-1002",
            EspecialidadId = 1,
            Activo = true
        });
        _context.Turnos.AddRange(
            new Turno { Id = 901, PacienteId = 1, ProfesionalId = 1, ObraSocialId = 1, Estado = "Confirmado", FechaHora = DateTime.SpecifyKind(new DateTime(2026, 3, 10, 10, 0, 0), DateTimeKind.Utc) },
            new Turno { Id = 902, PacienteId = 1, ProfesionalId = 2, ObraSocialId = 1, Estado = "Confirmado", FechaHora = DateTime.SpecifyKind(new DateTime(2026, 3, 10, 11, 0, 0), DateTimeKind.Utc) }
        );
        await _context.SaveChangesAsync();

        _usuarioActual.Rol = Roles.Medico;
        _usuarioActual.ProfesionalId = 2;

        // Act
        var turnos = (await _service.ObtenerTodosAsync()).ToList();

        // Assert
        turnos.Should().OnlyContain(t => t.ProfesionalId == 2);
        turnos.Should().ContainSingle(t => t.Id == 902);
    }

    [Fact]
    public async Task ObtenerTodosAsync_Administrador_DevuelveTodaLaAgenda()
    {
        // Arrange
        _context.Profesionales.Add(new Profesional
        {
            Id = 2,
            Nombre = "Laura",
            Apellido = "Martinez",
            Matricula = "MP-1002",
            EspecialidadId = 1,
            Activo = true
        });
        _context.Turnos.AddRange(
            new Turno { Id = 901, PacienteId = 1, ProfesionalId = 1, ObraSocialId = 1, Estado = "Confirmado", FechaHora = DateTime.SpecifyKind(new DateTime(2026, 3, 10, 10, 0, 0), DateTimeKind.Utc) },
            new Turno { Id = 902, PacienteId = 1, ProfesionalId = 2, ObraSocialId = 1, Estado = "Confirmado", FechaHora = DateTime.SpecifyKind(new DateTime(2026, 3, 10, 11, 0, 0), DateTimeKind.Utc) }
        );
        await _context.SaveChangesAsync();

        _usuarioActual.Rol = Roles.Administrador;

        // Act
        var turnos = (await _service.ObtenerTodosAsync()).ToList();

        // Assert
        turnos.Should().HaveCountGreaterThanOrEqualTo(2);
        turnos.Should().Contain(t => t.ProfesionalId == 1);
        turnos.Should().Contain(t => t.ProfesionalId == 2);
    }

    [Fact]
    public async Task ObtenerTodosAsync_MedicoSinFichaProfesional_NoDevuelveNada()
    {
        // Arrange: ante una vinculacion faltante conviene una agenda vacia
        // antes que filtrar la de toda la clinica.
        _context.Turnos.Add(new Turno { Id = 901, PacienteId = 1, ProfesionalId = 1, ObraSocialId = 1, Estado = "Confirmado", FechaHora = DateTime.SpecifyKind(new DateTime(2026, 3, 10, 10, 0, 0), DateTimeKind.Utc) });
        await _context.SaveChangesAsync();

        _usuarioActual.Rol = Roles.Medico;
        _usuarioActual.ProfesionalId = null;

        // Act
        var turnos = (await _service.ObtenerTodosAsync()).ToList();

        // Assert
        turnos.Should().BeEmpty();
    }

    // -------------------------------------------------------------------------
    // El horario de atencion es el de la CLINICA, no el del servidor.
    //
    // Detectado probando el sistema en Docker: no se podian cargar turnos desde
    // las 17:30. La validacion usaba DateTime.ToLocalTime(), que convierte a la
    // hora local de la maquina donde corre el proceso. En Windows daba hora
    // argentina y andaba; dentro del contenedor, que corre en UTC, no convertia
    // nada, y las 17:30 argentinas (20:30 UTC) quedaban fuera del horario.
    //
    // El mismo codigo con dos resultados segun donde corriera. Estas pruebas
    // fijan el comportamiento sin depender de la zona horaria de la maquina.
    // -------------------------------------------------------------------------

    [Fact]
    public async Task CrearAsync_TurnoDeLaTarde_SeAceptaAunqueEnUtcSeaDeNoche()
    {
        // Arrange: 17:30 en la clinica = 20:30 UTC, fuera del horario si se
        // interpretara como UTC.
        var fechaUtc = ProximoDiaHabilUtcALas(20, 30);

        // Act
        var resultado = await _service.CrearAsync(new CrearTurnoDto
        {
            PacienteId = 1, ProfesionalId = 1, ObraSocialId = 1, FechaHora = fechaUtc
        });

        // Assert
        resultado.Should().NotBeNull();
    }

    [Fact]
    public async Task CrearAsync_FueraDelHorarioDeLaClinica_Rechaza()
    {
        // 23:00 UTC = 20:00 en la clinica... y un minuto mas ya cierra.
        var fechaUtc = ProximoDiaHabilUtcALas(23, 30);   // 20:30 en la clinica

        var act = async () => await _service.CrearAsync(new CrearTurnoDto
        {
            PacienteId = 1, ProfesionalId = 1, ObraSocialId = 1, FechaHora = fechaUtc
        });

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task CrearAsync_ViernesDeNocheEnUtcEsSabado_SeAceptaPorqueEnLaClinicaEsViernes()
    {
        // Un viernes a las 21:00 argentinas es sabado 00:00 UTC. Con la
        // validacion anterior, dentro del contenedor esto se rechazaba por fin
        // de semana. Es el mismo defecto, en el otro control.
        var fecha = DateTime.UtcNow.Date.AddDays(1);
        while (_reloj.AHoraDeLaClinica(fecha.AddHours(22)).DayOfWeek != DayOfWeek.Friday)
        {
            fecha = fecha.AddDays(1);
        }
        var fechaUtc = DateTime.SpecifyKind(fecha.AddHours(22), DateTimeKind.Utc); // 19:00 en la clinica

        var resultado = await _service.CrearAsync(new CrearTurnoDto
        {
            PacienteId = 1, ProfesionalId = 1, ObraSocialId = 1, FechaHora = fechaUtc
        });

        resultado.Should().NotBeNull();
    }

    /// <summary>Proximo dia habil (segun la clinica) a la hora UTC indicada.</summary>
    private DateTime ProximoDiaHabilUtcALas(int horaUtc, int minutoUtc)
    {
        var fecha = DateTime.UtcNow.Date.AddDays(2).AddHours(horaUtc).AddMinutes(minutoUtc);
        while (!Vitalis.Domain.Constants.AgendaClinica.EsDiaDeAtencion(_reloj.AHoraDeLaClinica(fecha)))
        {
            fecha = fecha.AddDays(1);
        }
        return DateTime.SpecifyKind(fecha, DateTimeKind.Utc);
    }

    private static DateTime ProximoHorarioLaboralValido()
    {
        var fecha = DateTime.Now.Date.AddDays(2).AddHours(12);
        while (!Vitalis.Domain.Constants.AgendaClinica.EsDiaDeAtencion(fecha))
        {
            fecha = fecha.AddDays(1);
        }
        return fecha.ToUniversalTime();
    }

    /// <summary>
    /// Un turno de HOY en el estado pedido: la sala de espera solo opera sobre
    /// los turnos del día (H-42).
    /// </summary>
    private async Task<TurnoDto> TurnoEn(string estado)
    {
        var fecha = ProximoHorarioLaboralValido();
        var turno = await _service.CrearAsync(new CrearTurnoDto { PacienteId = 1, ProfesionalId = 1, ObraSocialId = 1, FechaHora = fecha });
        var enDb = await _context.Turnos.FindAsync(turno.Id);
        enDb!.Estado = estado;
        enDb.FechaHora = DateTime.UtcNow.AddMinutes(-5);
        await _context.SaveChangesAsync();
        return (await _service.ObtenerPorIdAsync(turno.Id))!;
    }

    [Fact]
    public async Task EditarAsync_MarcarEnSalaUnTurnoDeOtroDia_Rechaza()
    {
        var turno = await _service.CrearAsync(new CrearTurnoDto { PacienteId = 1, ProfesionalId = 1, ObraSocialId = 1, FechaHora = ProximoHorarioLaboralValido() });
        var act = () => _service.EditarAsync(turno.Id, Edicion(turno, EstadosTurno.EnEspera));
        await act.Should().ThrowAsync<ConflictException>().WithMessage("*otro día*");
    }

    private EditarTurnoDto Edicion(TurnoDto t, string? estado, DateTime? fecha = null) => new()
    {
        PacienteId = t.PacienteId, ProfesionalId = t.ProfesionalId, ObraSocialId = t.ObraSocialId,
        FechaHora = fecha ?? t.FechaHora, Confirmado = true, Estado = estado
    };

    [Theory]
    [InlineData(EstadosTurno.Solicitado, EstadosTurno.Confirmado)]
    [InlineData(EstadosTurno.Confirmado, EstadosTurno.EnEspera)]
    [InlineData(EstadosTurno.EnEspera, EstadosTurno.EnAtencion)]
    [InlineData(EstadosTurno.EnAtencion, EstadosTurno.EnEspera)]
    public async Task EditarAsync_FlujoDeLaSalaDeEspera_Permite(string desde, string hacia)
    {
        var t = await TurnoEn(desde);
        var r = await _service.EditarAsync(t.Id, Edicion(t, hacia));
        r!.Estado.Should().Be(hacia);
    }

    // H-37: En Atencion -> Atendido ya no es un botón de la sala de espera.
    // El turno queda atendido al registrar la consulta (ConsultaMedicaService).
    [Fact]
    public async Task EditarAsync_MarcarAtendidoSinConsulta_Rechaza()
    {
        var t = await TurnoEn(EstadosTurno.EnAtencion);
        var act = () => _service.EditarAsync(t.Id, Edicion(t, EstadosTurno.Atendido));
        await act.Should().ThrowAsync<ConflictException>().WithMessage("*registrar la consulta*");
    }

    [Fact]
    public async Task EditarAsync_MarcarAtendidoConConsultaRegistrada_Permite()
    {
        var t = await TurnoEn(EstadosTurno.EnAtencion);
        _context.ConsultasMedicas.Add(new ConsultaMedica { PacienteId = t.PacienteId, ProfesionalId = t.ProfesionalId, TurnoId = t.Id, Fecha = DateTime.UtcNow, MotivoConsulta = "Control" });
        await _context.SaveChangesAsync();

        var r = await _service.EditarAsync(t.Id, Edicion(t, EstadosTurno.Atendido));
        r!.Estado.Should().Be(EstadosTurno.Atendido);
    }

    [Theory]
    [InlineData(EstadosTurno.Solicitado, EstadosTurno.Atendido)]
    [InlineData(EstadosTurno.Confirmado, EstadosTurno.EnAtencion)]
    [InlineData(EstadosTurno.EnAtencion, EstadosTurno.Cancelado)]
    public async Task EditarAsync_SaltearPasos_Rechaza(string desde, string hacia)
    {
        var t = await TurnoEn(desde);
        var act = () => _service.EditarAsync(t.Id, Edicion(t, hacia));
        await act.Should().ThrowAsync<ValidationException>();
    }

    [Theory]
    [InlineData(EstadosTurno.Atendido)]
    [InlineData(EstadosTurno.Cancelado)]
    public async Task EditarAsync_TurnoCerrado_NoSeModifica(string estado)
    {
        var t = await TurnoEn(estado);

        var cambiarEstado = () => _service.EditarAsync(t.Id, Edicion(t, EstadosTurno.Solicitado));
        var reprogramar = () => _service.EditarAsync(t.Id, Edicion(t, null, t.FechaHora.AddDays(1)));

        await cambiarEstado.Should().ThrowAsync<ConflictException>();
        await reprogramar.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task EditarAsync_EstadoInventado_Rechaza()
    {
        var t = await TurnoEn(EstadosTurno.Solicitado);
        var act = () => _service.EditarAsync(t.Id, Edicion(t, "Volando"));
        await act.Should().ThrowAsync<ValidationException>().WithMessage("*no es un estado*");
    }

    // ---------------------------------------------------------------------
    // Un medico no puede leer, editar ni borrar turnos de otro profesional.
    // Antes el control solo existia en la lista (ObtenerTodosAsync); por id,
    // editar y borrar no validaban pertenencia, asi que un medico podia operar
    // sobre la agenda ajena conociendo el id.
    // ---------------------------------------------------------------------

    private async Task<int> CrearTurnoDeOtroProfesionalAsync()
    {
        _context.Profesionales.Add(new Profesional
        {
            Id = 2,
            Nombre = "Laura",
            Apellido = "Martinez",
            Matricula = "MP-1002",
            EspecialidadId = 1,
            Activo = true
        });
        await _context.SaveChangesAsync();

        var turno = await _service.CrearAsync(new CrearTurnoDto
        {
            PacienteId = 1,
            ProfesionalId = 2,
            ObraSocialId = 1,
            FechaHora = ProximoHorarioLaboralValido()
        });
        return turno.Id;
    }

    [Fact]
    public async Task ObtenerPorIdAsync_MedicoTurnoDeOtro_ThrowForbidden()
    {
        var id = await CrearTurnoDeOtroProfesionalAsync();
        _usuarioActual.Rol = Roles.Medico;
        _usuarioActual.ProfesionalId = 1;

        var act = () => _service.ObtenerPorIdAsync(id);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task ObtenerPorIdAsync_MedicoTurnoPropio_Devuelve()
    {
        var id = await CrearTurnoDeOtroProfesionalAsync();
        _usuarioActual.Rol = Roles.Medico;
        _usuarioActual.ProfesionalId = 2;

        var turno = await _service.ObtenerPorIdAsync(id);

        turno.Should().NotBeNull();
        turno!.ProfesionalId.Should().Be(2);
    }

    [Fact]
    public async Task EditarAsync_MedicoTurnoDeOtro_ThrowForbidden()
    {
        var id = await CrearTurnoDeOtroProfesionalAsync();
        _usuarioActual.Rol = Roles.Medico;
        _usuarioActual.ProfesionalId = 1;

        var act = () => _service.EditarAsync(id, new EditarTurnoDto
        {
            PacienteId = 1,
            ProfesionalId = 2,
            ObraSocialId = 1,
            FechaHora = ProximoHorarioLaboralValido(),
            Estado = EstadosTurno.Solicitado
        });

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task EliminarAsync_MedicoTurnoDeOtro_ThrowForbidden()
    {
        var id = await CrearTurnoDeOtroProfesionalAsync();
        _usuarioActual.Rol = Roles.Medico;
        _usuarioActual.ProfesionalId = 1;

        var act = () => _service.EliminarAsync(id);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task CrearAsync_Medico_No_Da_Turnos_La_Agenda_Es_De_Recepcion()
    {
        // 03/12: la agenda la maneja recepción. Antes el médico podía agendarse
        // turnos (el servidor ignoraba el profesional del cuerpo y usaba el suyo).
        _usuarioActual.Rol = Roles.Medico;
        _usuarioActual.ProfesionalId = 1;

        var act = () => _service.CrearAsync(new CrearTurnoDto
        {
            PacienteId = 1, ProfesionalId = 1, ObraSocialId = 1, FechaHora = ProximoHorarioLaboralValido()
        });

        await act.Should().ThrowAsync<ForbiddenException>().WithMessage("*recepción*");
    }

    [Fact]
    public async Task CrearAsync_MedicoSinFichaProfesional_ThrowForbidden()
    {
        _usuarioActual.Rol = Roles.Medico;
        _usuarioActual.ProfesionalId = null;

        var act = () => _service.CrearAsync(new CrearTurnoDto
        {
            PacienteId = 1,
            ProfesionalId = 1,
            ObraSocialId = 1,
            FechaHora = ProximoHorarioLaboralValido()
        });

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    // ── Pantalla de la sala y sala de espera (H-47) ──────────────────────

    [Fact]
    public async Task PantallaSala_Solo_Hoy_En_Espera_O_En_Consulta_Y_Con_El_Nombre_Reducido()
    {
        var enEspera = await TurnoEn(EstadosTurno.EnEspera);
        var atendido = await TurnoEn(EstadosTurno.Atendido);
        var ayer = await TurnoEn(EstadosTurno.EnEspera);
        (await _context.Turnos.FindAsync(ayer.Id))!.FechaHora = DateTime.UtcNow.AddDays(-1);
        await _context.SaveChangesAsync();

        var filas = (await _service.ObtenerParaPantallaSalaAsync()).ToList();

        filas.Select(f => f.TurnoId).Should().BeEquivalentTo(new[] { enEspera.Id });
        filas[0].Paciente.Should().Be("Juan P.");
        filas.Should().NotContain(f => f.Paciente.Contains("Perez"), "el apellido completo no sale del servidor");
        atendido.Id.Should().NotBe(enEspera.Id);
    }

    [Fact]
    public async Task ObtenerDeHoy_No_Trae_La_Agenda_Entera()
    {
        var hoy = await TurnoEn(EstadosTurno.Confirmado);
        var viejo = await TurnoEn(EstadosTurno.Atendido);
        (await _context.Turnos.FindAsync(viejo.Id))!.FechaHora = DateTime.UtcNow.AddDays(-30);
        await _context.SaveChangesAsync();

        var deHoy = (await _service.ObtenerDeHoyAsync()).Select(t => t.Id).ToList();

        deHoy.Should().Contain(hoy.Id).And.NotContain(viejo.Id);
    }

    [Theory]
    [InlineData("Felipe", "Kowalski", "Felipe K.")]
    [InlineData("María José", "Pérez Gil", "María G.")]
    [InlineData("Ana", "", "Ana")]
    [InlineData("", "Pérez", "Paciente")]
    public void NombrePublico_Primer_Nombre_E_Inicial_Del_Apellido(string nombre, string apellido, string esperado)
    {
        LlamadoSalaDto.NombrePublico(nombre, apellido).Should().Be(esperado);
    }

    // ── Rol médico y estado Ausente (03/12) ─────────────────────────────

    [Fact]
    public async Task Medico_Puede_Llamar_A_Su_Paciente_De_La_Sala_Al_Consultorio()
    {
        var t = await TurnoEn(EstadosTurno.EnEspera);
        _usuarioActual.Rol = Roles.Medico;
        _usuarioActual.ProfesionalId = 1;

        var r = await _service.EditarAsync(t.Id, Edicion(t, EstadosTurno.EnAtencion));

        r!.Estado.Should().Be(EstadosTurno.EnAtencion);
    }

    [Theory]
    [InlineData("Cancelado")]
    [InlineData("Confirmado")]
    public async Task Medico_No_Confirma_Ni_Cancela_Turnos(string estado)
    {
        var t = await TurnoEn(EstadosTurno.Solicitado);
        _usuarioActual.Rol = Roles.Medico;
        _usuarioActual.ProfesionalId = 1;

        var act = () => _service.EditarAsync(t.Id, Edicion(t, estado));

        await act.Should().ThrowAsync<ForbiddenException>().WithMessage("*recepción*");
    }

    [Fact]
    public async Task Medico_No_Reprograma()
    {
        var t = await TurnoEn(EstadosTurno.Confirmado);
        _usuarioActual.Rol = Roles.Medico;
        _usuarioActual.ProfesionalId = 1;

        var act = () => _service.EditarAsync(t.Id, Edicion(t, EstadosTurno.Confirmado, ProximoHorarioLaboralValido()));

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Medico_No_Elimina_Turnos()
    {
        var t = await TurnoEn(EstadosTurno.Confirmado);
        _usuarioActual.Rol = Roles.Medico;
        _usuarioActual.ProfesionalId = 1;

        var act = () => _service.EliminarAsync(t.Id);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Recepcion_Marca_Ausente_Un_Turno_Cuya_Hora_Ya_Paso()
    {
        var t = await TurnoEn(EstadosTurno.Confirmado); // hace 5 minutos

        var r = await _service.EditarAsync(t.Id, Edicion(t, EstadosTurno.Ausente));

        r!.Estado.Should().Be(EstadosTurno.Ausente);
        EstadosTurno.EsFinal(EstadosTurno.Ausente).Should().BeTrue();
    }

    [Fact]
    public async Task No_Se_Marca_Ausente_Antes_De_La_Hora_Del_Turno()
    {
        var turno = await _service.CrearAsync(new CrearTurnoDto { PacienteId = 1, ProfesionalId = 1, ObraSocialId = 1, FechaHora = ProximoHorarioLaboralValido() });

        var act = () => _service.EditarAsync(turno.Id, Edicion(turno, EstadosTurno.Ausente));

        await act.Should().ThrowAsync<ConflictException>().WithMessage("*hora*");
    }

    [Fact]
    public async Task Un_Ausente_Ya_No_Cambia_De_Estado()
    {
        var t = await TurnoEn(EstadosTurno.Confirmado);
        var ausente = await _service.EditarAsync(t.Id, Edicion(t, EstadosTurno.Ausente));

        var act = () => _service.EditarAsync(t.Id, Edicion(ausente!, EstadosTurno.EnEspera));

        await act.Should().ThrowAsync<Exception>();
    }
}
