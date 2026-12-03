using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Vitalis.Application.DTOs.Consultas;
using Vitalis.Application.DTOs.Prescripciones;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Domain.Exceptions;
using Vitalis.Infrastructure.Data;
using Vitalis.Infrastructure.Services;
using Xunit;

namespace Vitalis.Tests;

/// <summary>
/// La atención como un solo paso (H-36, H-37, H-38): la consulta, la receta y
/// el cierre del turno se guardan juntos o no se guarda nada; solo se atiende a
/// quien llegó; una atención por turno; y lo asentado se corrige solo dentro
/// del plazo.
/// </summary>
public class AtencionCompletaTests
{
    private readonly VitalisDbContext _context;
    private readonly ConsultaMedicaService _service;
    private readonly NoOpEmailService _correo = new();

    public AtencionCompletaTests()
    {
        _context = new VitalisDbContext(new DbContextOptionsBuilder<VitalisDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new HttpContextAccessor());
        _service = new ConsultaMedicaService(_context, _correo, new UsuarioActualDePrueba(), new RelojDePrueba());

        _context.ObrasSociales.Add(new ObraSocial { Id = 1, Nombre = "OSDE", Codigo = "OSDE", Activa = true });
        _context.Especialidades.Add(new Especialidad { Id = 1, Nombre = "Clínica Médica" });
        _context.Profesionales.Add(new Profesional { Id = 1, Nombre = "Laura", Apellido = "Martínez", Matricula = "MP-1002", EspecialidadId = 1, Activo = true });
        _context.Pacientes.Add(new Paciente { Id = 1, Nombre = "Sofía", Apellido = "Rodríguez", Dni = "30123456", Email = "sofia@test.com", ObraSocialId = 1, Activo = true });
        _context.Medicamentos.AddRange(
            new Medicamento { Id = 1, Nombre = "Ibuprofeno", Presentacion = "400 mg comprimidos x 20", Activo = true },
            new Medicamento { Id = 2, Nombre = "Amoxicilina", Presentacion = "500 mg cápsulas x 16", Activo = true },
            new Medicamento { Id = 3, Nombre = "Dipirona", Presentacion = "500 mg", Activo = false });
        _context.SaveChanges();
    }

    private async Task<Turno> TurnoEn(string estado)
    {
        var t = new Turno { PacienteId = 1, ProfesionalId = 1, ObraSocialId = 1, FechaHora = DateTime.UtcNow.AddMinutes(-10), Estado = estado, Confirmado = true };
        _context.Turnos.Add(t);
        await _context.SaveChangesAsync();
        return t;
    }

    private static CrearConsultaDto Atencion(int turnoId, RecetaDeLaAtencionDto? receta = null) => new()
    {
        TurnoId = turnoId,
        MotivoConsulta = "Dolor lumbar de tres días",
        Diagnostico = "Lumbalgia mecánica",
        Indicaciones = "Reposo relativo, calor local",
        Receta = receta
    };

    private static CrearPrescripcionDetalleDto Item(int medicamentoId, int? cantidad = 1) => new()
    {
        MedicamentoId = medicamentoId, Dosis = "1 comprimido", Frecuencia = "cada 8 horas", Duracion = "5 días", Cantidad = cantidad
    };

    [Theory]
    [InlineData(EstadosTurno.Solicitado, "todavía no llegó")]
    [InlineData(EstadosTurno.Confirmado, "todavía no llegó")]
    [InlineData(EstadosTurno.Cancelado, "cancelado")]
    [InlineData(EstadosTurno.Atendido, "ya tiene su atención")]
    public async Task Crear_ConElPacienteFueraDeLaSalaOElTurnoCerrado_Rechaza(string estado, string mensaje)
    {
        var t = await TurnoEn(estado);
        var act = () => _service.CrearAsync(Atencion(t.Id));
        await act.Should().ThrowAsync<ConflictException>().WithMessage($"*{mensaje}*");
        (await _context.ConsultasMedicas.CountAsync()).Should().Be(0);
    }

    [Theory]
    [InlineData(EstadosTurno.EnEspera)]
    [InlineData(EstadosTurno.EnAtencion)]
    public async Task Crear_ConElPacienteEnLaSalaOEnElConsultorio_RegistraYCierraElTurno(string estado)
    {
        var t = await TurnoEn(estado);
        await _service.CrearAsync(Atencion(t.Id));
        (await _context.Turnos.FindAsync(t.Id))!.Estado.Should().Be(EstadosTurno.Atendido);
    }

    [Fact]
    public async Task Crear_SegundaAtencionDelMismoTurno_Rechaza()
    {
        var t = await TurnoEn(EstadosTurno.EnAtencion);
        await _service.CrearAsync(Atencion(t.Id));

        // Aunque alguien vuelva el turno atrás, el turno ya tiene su consulta.
        t.Estado = EstadosTurno.EnAtencion;
        await _context.SaveChangesAsync();

        var act = () => _service.CrearAsync(Atencion(t.Id));
        await act.Should().ThrowAsync<ConflictException>();
        (await _context.ConsultasMedicas.CountAsync(c => c.TurnoId == t.Id)).Should().Be(1);
    }

    [Fact]
    public async Task Crear_SinMotivo_Rechaza()
    {
        var t = await TurnoEn(EstadosTurno.EnAtencion);
        var dto = Atencion(t.Id);
        dto.MotivoConsulta = "   ";
        var act = () => _service.CrearAsync(dto);
        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task Crear_ConReceta_GuardaConsultaRecetaYTurnoJuntos()
    {
        var t = await TurnoEn(EstadosTurno.EnAtencion);
        var receta = new RecetaDeLaAtencionDto { Observaciones = "Control en 7 días", Detalles = new() { Item(1, 2), Item(2, 1) } };

        var consulta = await _service.CrearAsync(Atencion(t.Id, receta));

        var guardada = await _context.Prescripciones.Include(p => p.Detalles).SingleAsync();
        guardada.ConsultaMedicaId.Should().Be(consulta.Id);
        guardada.PacienteId.Should().Be(1);
        guardada.ProfesionalId.Should().Be(1);
        guardada.Detalles.Should().HaveCount(2);
        guardada.Detalles.Single(d => d.MedicamentoId == 1).Cantidad.Should().Be(2);
        (await _context.Turnos.FindAsync(t.Id))!.Estado.Should().Be(EstadosTurno.Atendido);
    }

    [Fact]
    public async Task Crear_ConRecetaInvalida_NoGuardaNada()
    {
        // Atomicidad: si la receta falla, tampoco queda la consulta ni se cierra el turno.
        var t = await TurnoEn(EstadosTurno.EnAtencion);
        var receta = new RecetaDeLaAtencionDto { Detalles = new() { Item(1), Item(999) } };

        var act = () => _service.CrearAsync(Atencion(t.Id, receta));

        await act.Should().ThrowAsync<NotFoundException>();
        (await _context.ConsultasMedicas.CountAsync()).Should().Be(0);
        (await _context.Prescripciones.CountAsync()).Should().Be(0);
        (await _context.Turnos.AsNoTracking().SingleAsync(x => x.Id == t.Id)).Estado.Should().Be(EstadosTurno.EnAtencion);
    }

    [Fact]
    public async Task Crear_ConMedicamentoDadoDeBaja_Rechaza()
    {
        var t = await TurnoEn(EstadosTurno.EnAtencion);
        var act = () => _service.CrearAsync(Atencion(t.Id, new RecetaDeLaAtencionDto { Detalles = new() { Item(3) } }));
        await act.Should().ThrowAsync<NotFoundException>().WithMessage("*dado de baja*");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public async Task Crear_ConCantidadFueraDeRango_Rechaza(int cantidad)
    {
        var t = await TurnoEn(EstadosTurno.EnAtencion);
        var act = () => _service.CrearAsync(Atencion(t.Id, new RecetaDeLaAtencionDto { Detalles = new() { Item(1, cantidad) } }));
        await act.Should().ThrowAsync<ValidationException>().WithMessage("*1 a 99*");
    }

    [Fact]
    public async Task Crear_ConReceta_AvisaAlPacienteSinDatosDeSalud()
    {
        var t = await TurnoEn(EstadosTurno.EnAtencion);
        await _service.CrearAsync(Atencion(t.Id, new RecetaDeLaAtencionDto { Detalles = new() { Item(1) } }));

        _correo.NotificacionesEnviadas.Select(n => n.Evento).Should()
            .BeEquivalentTo(new[] { EventoNotificacion.ResumenConsulta, EventoNotificacion.NuevaPrescripcion });
        var textos = _correo.NotificacionesEnviadas.SelectMany(n => n.Datos?.Values ?? Enumerable.Empty<string>());
        textos.Should().NotContain(v => v.Contains("Ibuprofeno") || v.Contains("Lumbalgia"));
    }

    [Fact]
    public async Task Editar_DentroDelPlazo_Permite()
    {
        var t = await TurnoEn(EstadosTurno.EnAtencion);
        var c = await _service.CrearAsync(Atencion(t.Id));
        var editada = await _service.EditarAsync(c.Id, new EditarConsultaDto { MotivoConsulta = "Dolor lumbar de cuatro días", Diagnostico = "Lumbalgia mecánica" });
        editada!.MotivoConsulta.Should().Be("Dolor lumbar de cuatro días");
    }

    [Fact]
    public async Task Editar_PasadoElPlazo_LaConsultaQuedaCerrada()
    {
        var t = await TurnoEn(EstadosTurno.EnAtencion);
        var c = await _service.CrearAsync(Atencion(t.Id));
        var enDb = await _context.ConsultasMedicas.FindAsync(c.Id);
        enDb!.Fecha = DateTime.UtcNow.AddHours(-25);
        await _context.SaveChangesAsync();

        var act = () => _service.EditarAsync(c.Id, new EditarConsultaDto { MotivoConsulta = "Cambio tardío" });
        await act.Should().ThrowAsync<ConflictException>().WithMessage("*26.529*");
    }
}
