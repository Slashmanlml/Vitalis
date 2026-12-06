using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Vitalis.Application.DTOs.Turnos;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Domain.Exceptions;
using Vitalis.Infrastructure.Data;
using Vitalis.Infrastructure.Services;
using Xunit;

namespace Vitalis.Tests;

/// <summary>
/// Reglas de la agenda (grilla de 30 minutos, horario 08:00 a 19:30), de la
/// cobertura del turno (la del paciente o Particular), de qué se puede cambiar
/// al editar, y del cálculo de horarios libres.
///
/// Antes la pantalla y la API validaban el horario con números distintos (la
/// API aceptaba las 20:00, la pantalla no) y cualquiera dejaba elegir el minuto
/// y la obra social de la lista completa. La disponibilidad se prueba contra la
/// reserva: lo que el servidor ofrece como libre tiene que poder reservarse.
/// </summary>
public class AgendaYCoberturaTurnoTests
{
    private const int Osde = 1, Particular = 2, Pami = 3;
    private const int ConOsde = 1, SinCobertura = 2;
    private const int Gomez = 1, Martinez = 2;

    private readonly TurnoService _service;
    private readonly VitalisDbContext _context;
    private readonly UsuarioActualDePrueba _usuarioActual = new();
    private readonly RelojDePrueba _reloj = new();

    public AgendaYCoberturaTurnoTests()
    {
        var options = new DbContextOptionsBuilder<VitalisDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        _context = new VitalisDbContext(options, new HttpContextAccessor());
        _service = new TurnoService(_context, new NoOpEmailService(), _usuarioActual, _reloj);

        _context.ObrasSociales.AddRange(
            new ObraSocial { Id = Osde, Nombre = "OSDE", Codigo = "OSDE", Activa = true },
            new ObraSocial { Id = Particular, Nombre = "Particular", Codigo = AgendaClinica.CodigoParticular, Activa = true },
            new ObraSocial { Id = Pami, Nombre = "PAMI", Codigo = "PAMI", Activa = true });
        _context.Pacientes.AddRange(
            new Paciente { Id = ConOsde, Nombre = "Sofía", Apellido = "Rodríguez", Dni = "30123456", FechaNacimiento = new DateTime(1990, 5, 12), ObraSocialId = Osde, NumeroAfiliado = "OSD-001", Activo = true },
            new Paciente { Id = SinCobertura, Nombre = "Alma", Apellido = "Gauto", Dni = "50907036", FechaNacimiento = new DateTime(2001, 3, 2), Activo = true });
        _context.Especialidades.Add(new Especialidad { Id = 1, Nombre = "Clínica Médica", Descripcion = "General" });
        _context.Profesionales.AddRange(
            new Profesional { Id = Gomez, Nombre = "Alejandro", Apellido = "Gómez", Matricula = "MP-1001", EspecialidadId = 1, Activo = true },
            new Profesional { Id = Martinez, Nombre = "Laura", Apellido = "Martínez", Matricula = "MP-1002", EspecialidadId = 1, Activo = true });
        _context.SaveChanges();
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>Un día hábil de la clínica, a partir de pasado mañana.</summary>
    private DateOnly DiaHabil(int saltos = 0)
    {
        var dia = DateOnly.FromDateTime(_reloj.AHoraDeLaClinica(DateTime.UtcNow)).AddDays(2);
        while (true)
        {
            if (AgendaClinica.EsDiaDeAtencion(dia.ToDateTime(TimeOnly.MinValue)))
            {
                if (saltos == 0) return dia;
                saltos--;
            }
            dia = dia.AddDays(1);
        }
    }

    private DateOnly ProximoSabado()
    {
        var dia = DiaHabil();
        while (dia.DayOfWeek != DayOfWeek.Saturday) dia = dia.AddDays(1);
        return dia;
    }

    /// <summary>Instante UTC de una hora de la clínica en ese día.</summary>
    private DateTime A(DateOnly dia, int hora, int minuto = 0) =>
        _reloj.DesdeHoraDeLaClinica(dia.ToDateTime(new TimeOnly(hora, minuto)));

    private Task<TurnoDto> Reservar(DateTime fechaUtc, int paciente = ConOsde, int obraSocial = Osde, int profesional = Gomez) =>
        _service.CrearAsync(new CrearTurnoDto { PacienteId = paciente, ProfesionalId = profesional, ObraSocialId = obraSocial, FechaHora = fechaUtc });

    private static EditarTurnoDto Edicion(TurnoDto t) => new()
    {
        PacienteId = t.PacienteId, ProfesionalId = t.ProfesionalId, ObraSocialId = t.ObraSocialId,
        FechaHora = t.FechaHora, Confirmado = t.Confirmado, Estado = t.Estado
    };

    // ------------------------------------------------ horario y grilla

    [Fact]
    public async Task Crear_UltimoTurnoDelDia_1930_SeAcepta()
    {
        var turno = await Reservar(A(DiaHabil(), 19, 30));
        turno.Should().NotBeNull();
    }

    [Fact]
    public async Task Crear_A_Las_2000_SeRechaza_PorqueTerminariaDespuesDelCierre()
    {
        // Antes la API lo aceptaba y la pantalla no: el turno quedaba creado y
        // después no se podía editar porque el botón de guardar no se activaba.
        var act = () => Reservar(A(DiaHabil(), 20, 0));
        await act.Should().ThrowAsync<ValidationException>().WithMessage("*8:00 a 19:30*");
    }

    [Theory]
    [InlineData(9, 15)]
    [InlineData(9, 47)]
    [InlineData(10, 1)]
    public async Task Crear_MinutoFueraDeLaGrilla_SeRechaza(int hora, int minuto)
    {
        var act = () => Reservar(A(DiaHabil(), hora, minuto));
        await act.Should().ThrowAsync<ValidationException>().WithMessage("*cada 30 minutos*");
    }

    [Fact]
    public async Task Crear_TurnosConsecutivosDeMediaHora_SeAceptan()
    {
        var dia = DiaHabil();
        await Reservar(A(dia, 9, 0));
        var siguiente = await Reservar(A(dia, 9, 30), paciente: SinCobertura, obraSocial: Particular);
        siguiente.Should().NotBeNull();
    }

    // ------------------------------------------------ cobertura

    [Fact]
    public async Task Crear_ConLaObraSocialDelPaciente_SeAcepta()
    {
        var turno = await Reservar(A(DiaHabil(), 10, 0), obraSocial: Osde);
        turno.ObraSocialId.Should().Be(Osde);
    }

    [Fact]
    public async Task Crear_ComoParticular_SeAceptaAunqueTengaCobertura()
    {
        var turno = await Reservar(A(DiaHabil(), 10, 0), obraSocial: Particular);
        turno.ObraSocialId.Should().Be(Particular);
    }

    [Fact]
    public async Task Crear_ConUnaObraSocialQueNoEsLaDelPaciente_SeRechaza()
    {
        // Es lo que permitía la pantalla vieja: afiliado a OSDE, turno "por PAMI".
        var act = () => Reservar(A(DiaHabil(), 10, 0), obraSocial: Pami);
        await act.Should().ThrowAsync<ValidationException>().WithMessage("*la del paciente o Particular*");
    }

    [Fact]
    public async Task Crear_PacienteSinCobertura_ConOtraObraSocial_SeRechazaYAvisaQueVaParticular()
    {
        var act = () => Reservar(A(DiaHabil(), 10, 0), paciente: SinCobertura, obraSocial: Osde);
        await act.Should().ThrowAsync<ValidationException>().WithMessage("*va como Particular*");
    }

    // ------------------------------------------------ qué se puede editar

    [Fact]
    public async Task Editar_CambiarElPaciente_SeRechaza()
    {
        var turno = await Reservar(A(DiaHabil(), 10, 0));
        var dto = Edicion(turno);
        dto.PacienteId = SinCobertura;
        dto.ObraSocialId = Particular;

        var act = () => _service.EditarAsync(turno.Id, dto);
        await act.Should().ThrowAsync<ValidationException>().WithMessage("*paciente de un turno no se cambia*");
    }

    [Fact]
    public async Task Editar_CambiarElMedico_SeRechaza()
    {
        var turno = await Reservar(A(DiaHabil(), 10, 0));
        var dto = Edicion(turno);
        dto.ProfesionalId = Martinez;

        var act = () => _service.EditarAsync(turno.Id, dto);
        await act.Should().ThrowAsync<ValidationException>().WithMessage("*médico de un turno no se cambia*");
    }

    [Fact]
    public async Task Editar_PasarAParticular_SeAcepta()
    {
        var turno = await Reservar(A(DiaHabil(), 10, 0));
        var dto = Edicion(turno);
        dto.ObraSocialId = Particular;

        var editado = await _service.EditarAsync(turno.Id, dto);
        editado!.ObraSocialId.Should().Be(Particular);
    }

    [Fact]
    public async Task Editar_CambiarAUnaObraSocialAjena_SeRechaza()
    {
        var turno = await Reservar(A(DiaHabil(), 10, 0));
        var dto = Edicion(turno);
        dto.ObraSocialId = Pami;

        var act = () => _service.EditarAsync(turno.Id, dto);
        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task Editar_ReprogramarAUnHorarioDeLaGrilla_SeAcepta()
    {
        var dia = DiaHabil();
        var turno = await Reservar(A(dia, 10, 0));
        var dto = Edicion(turno);
        dto.FechaHora = A(dia, 15, 30);

        var editado = await _service.EditarAsync(turno.Id, dto);
        editado!.FechaHora.Should().Be(A(dia, 15, 30));
    }

    [Fact]
    public async Task Editar_ReprogramarFueraDeLaGrilla_SeRechaza()
    {
        var dia = DiaHabil();
        var turno = await Reservar(A(dia, 10, 0));
        var dto = Edicion(turno);
        dto.FechaHora = A(dia, 15, 10);

        var act = () => _service.EditarAsync(turno.Id, dto);
        await act.Should().ThrowAsync<ValidationException>().WithMessage("*cada 30 minutos*");
    }

    [Theory]
    [InlineData(EstadosTurno.EnEspera)]
    [InlineData(EstadosTurno.EnAtencion)]
    public async Task Editar_ReprogramarUnPacienteQueYaLlego_SeRechaza(string estado)
    {
        var dia = DiaHabil();
        var turno = await Reservar(A(dia, 10, 0));
        var enDb = await _context.Turnos.FindAsync(turno.Id);
        enDb!.Estado = estado;
        await _context.SaveChangesAsync();

        var dto = Edicion(turno);
        dto.Estado = estado;
        dto.FechaHora = A(dia, 11, 0);

        var act = () => _service.EditarAsync(turno.Id, dto);
        await act.Should().ThrowAsync<ConflictException>().WithMessage("*ya no se reprograma*");
    }

    [Fact]
    public async Task Editar_MoverPorLaSalaDeEsperaSinCambiarFecha_SigueAndando()
    {
        // Las transiciones de la sala de espera mandan el turno entero sin tocar
        // la fecha: las reglas nuevas no pueden interferir con ellas.
        var reservado = await Reservar(A(DiaHabil(), 10, 0));
        // La sala de espera opera sobre los turnos del día (H-42).
        var enDb = await _context.Turnos.FindAsync(reservado.Id);
        enDb!.FechaHora = DateTime.UtcNow.AddMinutes(-5);
        await _context.SaveChangesAsync();
        var turno = (await _service.ObtenerPorIdAsync(reservado.Id))!;
        var dto = Edicion(turno);
        dto.Estado = EstadosTurno.EnEspera;

        var editado = await _service.EditarAsync(turno.Id, dto);
        editado!.Estado.Should().Be(EstadosTurno.EnEspera);
    }

    // ------------------------------------------------ disponibilidad

    [Fact]
    public async Task Disponibilidad_DiaHabil_Devuelve24HorariosDe0800a1930()
    {
        var d = await _service.ObtenerDisponibilidadAsync(Gomez, DiaHabil());

        d.DiaDeAtencion.Should().BeTrue();
        d.Horarios.Should().HaveCount(24);
        d.Horarios.First().Hora.Should().Be("08:00");
        d.Horarios.Last().Hora.Should().Be("19:30");
        d.Horarios.Should().OnlyContain(h => h.Estado == EstadosHorario.Libre);
    }

    [Fact]
    public async Task Disponibilidad_LaHoraMostradaEsLaDeLaClinica_YLaFechaEsUtc()
    {
        var dia = DiaHabil();
        var d = await _service.ObtenerDisponibilidadAsync(Gomez, dia);

        var nueve = d.Horarios.Single(h => h.Hora == "09:00");
        nueve.FechaHora.Should().Be(A(dia, 9, 0));
        nueve.FechaHora.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public async Task Feriado_NoSeDanTurnos_YLaDisponibilidadDiceQueEsFeriado()
    {
        // El 25/12 cae viernes en 2026: día hábil, pero feriado.
        var navidad = new DateOnly(2026, 12, 25);
        AgendaClinica.EsDiaDeAtencion(navidad.ToDateTime(TimeOnly.MinValue)).Should().BeFalse();

        var d = await _service.ObtenerDisponibilidadAsync(Gomez, navidad);
        d.DiaDeAtencion.Should().BeFalse();
        d.Motivo.Should().Contain("feriado");
        d.Horarios.Should().BeEmpty();

        if (navidad.ToDateTime(TimeOnly.MinValue) > _reloj.AHoraDeLaClinica(DateTime.UtcNow))
        {
            var act = () => Reservar(A(navidad, 10));
            await act.Should().ThrowAsync<ValidationException>().WithMessage("*feriado*");
        }
    }

    [Fact]
    public async Task Disponibilidad_FinDeSemana_NoTieneHorarios()
    {
        var d = await _service.ObtenerDisponibilidadAsync(Gomez, ProximoSabado());

        d.DiaDeAtencion.Should().BeFalse();
        d.Motivo.Should().NotBeNullOrWhiteSpace();
        d.Horarios.Should().BeEmpty();
    }

    [Fact]
    public async Task Disponibilidad_TurnoReservado_MarcaOcupadoSoloEseHorario()
    {
        var dia = DiaHabil();
        await Reservar(A(dia, 10, 0));

        var d = await _service.ObtenerDisponibilidadAsync(Gomez, dia);

        d.Horarios.Single(h => h.Hora == "10:00").Estado.Should().Be(EstadosHorario.Ocupado);
        d.Horarios.Single(h => h.Hora == "09:30").Estado.Should().Be(EstadosHorario.Libre);
        d.Horarios.Single(h => h.Hora == "10:30").Estado.Should().Be(EstadosHorario.Libre);
    }

    [Fact]
    public async Task Disponibilidad_TurnoViejoFueraDeGrilla_OcupaLosDosHorariosVecinos()
    {
        // Es el caso que justifica la grilla: un turno a las 09:15 (de antes de
        // esta regla) choca con el de las 09:00 y con el de las 09:30.
        var dia = DiaHabil();
        _context.Turnos.Add(new Turno { PacienteId = ConOsde, ProfesionalId = Gomez, ObraSocialId = Osde, FechaHora = A(dia, 9, 15), Estado = EstadosTurno.Confirmado });
        await _context.SaveChangesAsync();

        var d = await _service.ObtenerDisponibilidadAsync(Gomez, dia);

        d.Horarios.Single(h => h.Hora == "09:00").Estado.Should().Be(EstadosHorario.Ocupado);
        d.Horarios.Single(h => h.Hora == "09:30").Estado.Should().Be(EstadosHorario.Ocupado);
        d.Horarios.Single(h => h.Hora == "10:00").Estado.Should().Be(EstadosHorario.Libre);
    }

    [Fact]
    public async Task Disponibilidad_TurnoCancelado_NoOcupa()
    {
        var dia = DiaHabil();
        _context.Turnos.Add(new Turno { PacienteId = ConOsde, ProfesionalId = Gomez, ObraSocialId = Osde, FechaHora = A(dia, 11, 0), Estado = EstadosTurno.Cancelado });
        await _context.SaveChangesAsync();

        var d = await _service.ObtenerDisponibilidadAsync(Gomez, dia);

        d.Horarios.Single(h => h.Hora == "11:00").Estado.Should().Be(EstadosHorario.Libre);
    }

    [Fact]
    public async Task Disponibilidad_AgendaBloqueada_MarcaBloqueado()
    {
        var dia = DiaHabil();
        _context.BloqueosAgenda.Add(new BloqueoAgenda { ProfesionalId = Gomez, FechaHoraInicio = A(dia, 14, 0), FechaHoraFin = A(dia, 15, 0), Motivo = "Congreso" });
        await _context.SaveChangesAsync();

        var d = await _service.ObtenerDisponibilidadAsync(Gomez, dia);

        d.Horarios.Where(h => h.Hora is "14:00" or "14:30").Should().OnlyContain(h => h.Estado == EstadosHorario.Bloqueado);
        d.Horarios.Single(h => h.Hora == "13:30").Estado.Should().Be(EstadosHorario.Libre);
        d.Horarios.Single(h => h.Hora == "15:00").Estado.Should().Be(EstadosHorario.Libre);
    }

    [Fact]
    public async Task Disponibilidad_PacienteConTurnoConOtroMedico_MarcaPacienteOcupado()
    {
        var dia = DiaHabil();
        await Reservar(A(dia, 12, 0), profesional: Martinez);

        var d = await _service.ObtenerDisponibilidadAsync(Gomez, dia, pacienteId: ConOsde);

        d.Horarios.Single(h => h.Hora == "12:00").Estado.Should().Be(EstadosHorario.PacienteOcupado);
        d.Horarios.Single(h => h.Hora == "12:30").Estado.Should().Be(EstadosHorario.Libre);
    }

    [Fact]
    public async Task Disponibilidad_AlReprogramar_ElPropioTurnoNoCuentaComoOcupado()
    {
        var dia = DiaHabil();
        var turno = await Reservar(A(dia, 16, 0));

        var d = await _service.ObtenerDisponibilidadAsync(Gomez, dia, ConOsde, excluirTurnoId: turno.Id);

        d.Horarios.Single(h => h.Hora == "16:00").Estado.Should().Be(EstadosHorario.Libre);
    }

    [Fact]
    public async Task Disponibilidad_Medico_SoloConsultaSuPropiaAgenda()
    {
        _usuarioActual.Rol = Roles.Medico;
        _usuarioActual.ProfesionalId = Martinez;

        var d = await _service.ObtenerDisponibilidadAsync(Gomez, DiaHabil());

        d.ProfesionalId.Should().Be(Martinez);
    }

    [Fact]
    public async Task Disponibilidad_ProfesionalInexistente_NotFound()
    {
        var act = () => _service.ObtenerDisponibilidadAsync(999, DiaHabil());
        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Disponibilidad_TodoLoQueOfreceComoLibre_SePuedeReservar()
    {
        // Una sola fuente de verdad: la pantalla muestra estos horarios como
        // botones, así que cada uno marcado "Libre" tiene que pasar la misma
        // validación que se aplica al reservar.
        var dia = DiaHabil();
        await Reservar(A(dia, 9, 0));
        _context.BloqueosAgenda.Add(new BloqueoAgenda { ProfesionalId = Gomez, FechaHoraInicio = A(dia, 13, 0), FechaHoraFin = A(dia, 14, 0), Motivo = "Reunión" });
        await _context.SaveChangesAsync();

        var d = await _service.ObtenerDisponibilidadAsync(Gomez, dia, SinCobertura);
        var libres = d.Horarios.Where(h => h.Estado == EstadosHorario.Libre).ToList();
        libres.Should().NotBeEmpty();

        foreach (var h in libres)
        {
            var turno = await Reservar(h.FechaHora, paciente: SinCobertura, obraSocial: Particular);
            await _service.EditarAsync(turno.Id, new EditarTurnoDto
            {
                PacienteId = SinCobertura, ProfesionalId = Gomez, ObraSocialId = Particular,
                FechaHora = turno.FechaHora, Estado = EstadosTurno.Cancelado
            });
        }
    }
}
