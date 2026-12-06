using Vitalis.Domain.Exceptions;
using System;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Vitalis.Application.DTOs.Liquidaciones;
using Vitalis.Application.Interfaces;
using Vitalis.Domain.Entities;
using Vitalis.Infrastructure.Data;
using Vitalis.Infrastructure.Services;
using Xunit;

namespace Vitalis.Tests;

public class LiquidacionServiceTests
{
    private readonly ILiquidacionService _service;
    private readonly VitalisDbContext _context;

    // Códigos de obra social usados por LiquidacionService.CrearAsync para calcular el
    // honorario del profesional (ver el switch en LiquidacionService.cs).
    private const int ObraSocialOsdeId = 1;   // $14000 base, 80% -> 11200
    private const int ObraSocialPamiId = 2;   // $7000 base, 70% -> 4900
    private const int ObraSocialSinMapeoId = 3; // código no contemplado -> cae al caso "Particular": $45000 base, 90% -> 40500

    private static readonly DateTime PeriodoDesde = new(2026, 1, 1);
    private static readonly DateTime PeriodoHasta = new(2026, 1, 31);

    public LiquidacionServiceTests()
    {
        var options = new DbContextOptionsBuilder<VitalisDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        _context = new VitalisDbContext(options, new HttpContextAccessor());
        _service = new LiquidacionService(_context);

        SeedRelatedEntities();
    }

    private void SeedRelatedEntities()
    {
        _context.ObrasSociales.AddRange(
            new ObraSocial { Id = ObraSocialOsdeId, Nombre = "OSDE", Codigo = "OSDE", Activa = true },
            new ObraSocial { Id = ObraSocialPamiId, Nombre = "PAMI", Codigo = "PAMI", Activa = true },
            new ObraSocial { Id = ObraSocialSinMapeoId, Nombre = "Particular", Codigo = "PARTICULAR", Activa = true }
        );

        var esp = new Especialidad { Id = 1, Nombre = "Cardiologia", Descripcion = "Cardio" };
        _context.Especialidades.Add(esp);

        _context.Profesionales.AddRange(
            new Profesional { Id = 1, Nombre = "Alejandro", Apellido = "Gomez", Matricula = "MP-1001", EspecialidadId = 1, Activo = true },
            new Profesional { Id = 2, Nombre = "Laura", Apellido = "Martinez", Matricula = "MP-1002", EspecialidadId = 1, Activo = true }
        );

        _context.Pacientes.Add(new Paciente
        {
            Id = 1,
            Nombre = "Juan",
            Apellido = "Perez",
            Dni = "12345678",
            FechaNacimiento = new DateTime(1990, 1, 1),
            ObraSocialId = ObraSocialOsdeId,
            Activo = true,
            FechaCreacion = DateTime.UtcNow
        });

        _context.SaveChanges();
    }

    private static Turno NuevoTurno(int id, int profesionalId, int obraSocialId, DateTime fechaHora, string estado)
    {
        return new Turno
        {
            Id = id,
            PacienteId = 1,
            ProfesionalId = profesionalId,
            ObraSocialId = obraSocialId,
            FechaHora = DateTime.SpecifyKind(fechaHora, DateTimeKind.Utc),
            Estado = estado,
            Confirmado = true
        };
    }

    [Fact]
    public async Task CrearAsync_Should_Apply_ObraSocial_Rate_From_Codigo()
    {
        _context.Turnos.Add(NuevoTurno(1, profesionalId: 1, obraSocialId: ObraSocialOsdeId, new DateTime(2026, 1, 15), "Atendido"));
        await _context.SaveChangesAsync();

        var result = await _service.CrearAsync(new CrearLiquidacionDto
        {
            ProfesionalId = 1,
            PeriodoDesde = PeriodoDesde,
            PeriodoHasta = PeriodoHasta
        });

        // OSDE: $14000 base * 80% = 11200
        result.Total.Should().Be(11200m);
        result.Estado.Should().Be("Pendiente");
        result.ProfesionalNombre.Should().Be("Alejandro Gomez");
    }

    [Fact]
    public async Task CrearAsync_Should_Sum_Turnos_With_Distintas_Obras_Sociales()
    {
        _context.Turnos.AddRange(
            NuevoTurno(1, profesionalId: 1, obraSocialId: ObraSocialOsdeId, new DateTime(2026, 1, 10), "Atendido"),
            NuevoTurno(2, profesionalId: 1, obraSocialId: ObraSocialPamiId, new DateTime(2026, 1, 20), "Atendido")
        );
        await _context.SaveChangesAsync();

        var result = await _service.CrearAsync(new CrearLiquidacionDto
        {
            ProfesionalId = 1,
            PeriodoDesde = PeriodoDesde,
            PeriodoHasta = PeriodoHasta
        });

        // OSDE (11200) + PAMI ($2000 * 70% = 4900)
        result.Total.Should().Be(16100m);
    }

    [Fact]
    public async Task CrearAsync_Should_Apply_Tarifa_Particular_When_Codigo_No_Mapeado()
    {
        _context.Turnos.Add(NuevoTurno(1, profesionalId: 1, obraSocialId: ObraSocialSinMapeoId, new DateTime(2026, 1, 15), "Atendido"));
        await _context.SaveChangesAsync();

        var result = await _service.CrearAsync(new CrearLiquidacionDto
        {
            ProfesionalId = 1,
            PeriodoDesde = PeriodoDesde,
            PeriodoHasta = PeriodoHasta
        });

        // Codigo "PARTICULAR" no está en el switch: cae al caso default ($4000 * 90% = 40500)
        result.Total.Should().Be(40500m);
    }

    [Fact]
    public async Task CrearAsync_Should_Excluir_Turnos_Fuera_Del_Periodo()
    {
        _context.Turnos.AddRange(
            NuevoTurno(1, profesionalId: 1, obraSocialId: ObraSocialOsdeId, new DateTime(2026, 1, 15), "Atendido"),
            NuevoTurno(2, profesionalId: 1, obraSocialId: ObraSocialOsdeId, new DateTime(2026, 2, 15), "Atendido") // fuera de enero
        );
        await _context.SaveChangesAsync();

        var result = await _service.CrearAsync(new CrearLiquidacionDto
        {
            ProfesionalId = 1,
            PeriodoDesde = PeriodoDesde,
            PeriodoHasta = PeriodoHasta
        });

        result.Total.Should().Be(11200m); // solo el turno de enero
    }

    [Fact]
    public async Task CrearAsync_Should_Excluir_Turnos_De_Otro_Profesional()
    {
        _context.Turnos.AddRange(
            NuevoTurno(1, profesionalId: 1, obraSocialId: ObraSocialOsdeId, new DateTime(2026, 1, 15), "Atendido"),
            NuevoTurno(2, profesionalId: 2, obraSocialId: ObraSocialOsdeId, new DateTime(2026, 1, 16), "Atendido")
        );
        await _context.SaveChangesAsync();

        var result = await _service.CrearAsync(new CrearLiquidacionDto
        {
            ProfesionalId = 1,
            PeriodoDesde = PeriodoDesde,
            PeriodoHasta = PeriodoHasta
        });

        result.Total.Should().Be(11200m); // no debe incluir el turno del profesional 2
    }

    [Fact]
    public async Task CrearAsync_Should_Excluir_Turnos_No_Atendidos()
    {
        // Nota: la condición real del servicio también incluye turnos con
        // ConsultaMedica != null aunque el estado no sea "Atendido"/"En Consulta". Ese
        // camino no se cubre acá porque depende de cómo el provider InMemory de EF Core
        // resuelve una navegación no incluida explícitamente (Include); se deja como
        // pendiente para una prueba de integración contra PostgreSQL real, siguiendo el
        // mismo criterio que ya usó el hardening previo (ver docs/07, sección 4).
        _context.Turnos.AddRange(
            NuevoTurno(1, profesionalId: 1, obraSocialId: ObraSocialOsdeId, new DateTime(2026, 1, 10), "Solicitado"),
            NuevoTurno(2, profesionalId: 1, obraSocialId: ObraSocialOsdeId, new DateTime(2026, 1, 20), "Atendido")
        );
        await _context.SaveChangesAsync();

        var result = await _service.CrearAsync(new CrearLiquidacionDto
        {
            ProfesionalId = 1,
            PeriodoDesde = PeriodoDesde,
            PeriodoHasta = PeriodoHasta
        });

        result.Total.Should().Be(11200m); // solo cuenta el turno "Atendido"
    }

    [Fact]
    public async Task CrearAsync_Should_Throw_When_Profesional_No_Existe()
    {
        var act = async () => await _service.CrearAsync(new CrearLiquidacionDto
        {
            ProfesionalId = 999,
            PeriodoDesde = PeriodoDesde,
            PeriodoHasta = PeriodoHasta
        });

        await act.Should().ThrowAsync<Exception>().WithMessage("Profesional no encontrado");
    }

    [Fact]
    public async Task LiquidarAsync_Should_Cambiar_Estado_A_Liquidada()
    {
        _context.Turnos.Add(NuevoTurno(1, profesionalId: 1, obraSocialId: ObraSocialOsdeId, new DateTime(2026, 1, 15), "Atendido"));
        await _context.SaveChangesAsync();

        var creada = await _service.CrearAsync(new CrearLiquidacionDto
        {
            ProfesionalId = 1,
            PeriodoDesde = PeriodoDesde,
            PeriodoHasta = PeriodoHasta
        });
        creada.Estado.Should().Be("Pendiente");

        var liquidada = await _service.LiquidarAsync(creada.Id);

        liquidada.Should().NotBeNull();
        liquidada!.Estado.Should().Be("Liquidada");
    }

    private Task<LiquidacionDto> LiquidarEnero(int profesionalId = 1) => _service.CrearAsync(new CrearLiquidacionDto
    {
        ProfesionalId = profesionalId, PeriodoDesde = PeriodoDesde, PeriodoHasta = PeriodoHasta
    });

    [Fact]
    public async Task LiquidarAsync_DosVeces_Rechaza()
    {
        _context.Turnos.Add(NuevoTurno(1, profesionalId: 1, obraSocialId: ObraSocialOsdeId, new DateTime(2026, 1, 15), "Atendido"));
        await _context.SaveChangesAsync();
        var creada = await LiquidarEnero();
        await _service.LiquidarAsync(creada.Id);

        var otraVez = () => _service.LiquidarAsync(creada.Id);

        await otraVez.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task LiquidarAsync_Inexistente_DevuelveNull()
    {
        (await _service.LiquidarAsync(999)).Should().BeNull("el controlador lo convierte en 404, no en un error 500");
    }

    [Fact]
    public async Task CrearAsync_PeriodoSuperpuesto_Rechaza()
    {
        _context.Turnos.Add(NuevoTurno(1, profesionalId: 1, obraSocialId: ObraSocialOsdeId, new DateTime(2026, 1, 15), "Atendido"));
        await _context.SaveChangesAsync();
        await LiquidarEnero();

        // Del 10 al 20 de enero ya está dentro de la liquidación de enero.
        var superpuesta = () => _service.CrearAsync(new CrearLiquidacionDto
        {
            ProfesionalId = 1, PeriodoDesde = new DateTime(2026, 1, 10), PeriodoHasta = new DateTime(2026, 1, 20)
        });

        await superpuesta.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task CrearAsync_OtroProfesionalMismoPeriodo_Permite()
    {
        _context.Turnos.AddRange(
            NuevoTurno(1, profesionalId: 1, obraSocialId: ObraSocialOsdeId, new DateTime(2026, 1, 15), "Atendido"),
            NuevoTurno(2, profesionalId: 2, obraSocialId: ObraSocialOsdeId, new DateTime(2026, 1, 16), "Atendido"));
        await _context.SaveChangesAsync();
        await LiquidarEnero(1);

        var segunda = await LiquidarEnero(2);

        segunda.Total.Should().Be(11200m);
    }

    [Fact]
    public async Task CrearAsync_SinTurnosAtendidos_Rechaza()
    {
        var vacia = () => LiquidarEnero();
        await vacia.Should().ThrowAsync<ValidationException>().WithMessage("*nada para liquidar*");
    }

    [Fact]
    public async Task CrearAsync_PeriodoInvertido_Rechaza()
    {
        var invertida = () => _service.CrearAsync(new CrearLiquidacionDto
        {
            ProfesionalId = 1, PeriodoDesde = PeriodoHasta, PeriodoHasta = PeriodoDesde
        });
        await invertida.Should().ThrowAsync<ValidationException>();
    }

    // ── Revisión pre-mesa (H-46) ─────────────────────────────────────────

    [Fact]
    public async Task CrearAsync_No_Paga_Turnos_En_Atencion_Sin_Cerrar()
    {
        _context.Turnos.AddRange(
            NuevoTurno(1, profesionalId: 1, obraSocialId: ObraSocialOsdeId, new DateTime(2026, 1, 15), "Atendido"),
            NuevoTurno(2, profesionalId: 1, obraSocialId: ObraSocialOsdeId, new DateTime(2026, 1, 16), "En Atencion"),
            NuevoTurno(3, profesionalId: 1, obraSocialId: ObraSocialOsdeId, new DateTime(2026, 1, 17), "En Espera"));
        await _context.SaveChangesAsync();

        var r = await _service.CrearAsync(new CrearLiquidacionDto { ProfesionalId = 1, PeriodoDesde = PeriodoDesde, PeriodoHasta = PeriodoHasta });

        r.Total.Should().Be(11200m, "solo el turno atendido; los otros todavía no terminaron");
    }

    [Fact]
    public async Task CrearAsync_Rechaza_Un_Periodo_Que_Llega_Hasta_Hoy()
    {
        var hoy = DateTime.UtcNow.Date;
        _context.Turnos.Add(NuevoTurno(1, profesionalId: 1, obraSocialId: ObraSocialOsdeId, hoy.AddDays(-1).AddHours(12), "Atendido"));
        await _context.SaveChangesAsync();

        var act = () => _service.CrearAsync(new CrearLiquidacionDto { ProfesionalId = 1, PeriodoDesde = hoy.AddDays(-5), PeriodoHasta = hoy });

        await act.Should().ThrowAsync<Vitalis.Domain.Exceptions.ValidationException>().WithMessage("*períodos cerrados*");
    }

    [Fact]
    public async Task CrearAsync_Usa_Los_Dias_De_La_Clinica()
    {
        var servicio = new LiquidacionService(_context, new RelojDePrueba());
        // 22:00 del 31/1 en la clínica = 01:00 UTC del 1/2: es de enero.
        _context.Turnos.Add(NuevoTurno(1, profesionalId: 1, obraSocialId: ObraSocialOsdeId, new DateTime(2026, 2, 1, 1, 0, 0), "Atendido"));
        // 23:00 UTC del 31/12 = 20:00 del 31/12 en la clínica: es de diciembre, no de enero.
        _context.Turnos.Add(NuevoTurno(2, profesionalId: 1, obraSocialId: ObraSocialOsdeId, new DateTime(2025, 12, 31, 23, 0, 0), "Atendido"));
        await _context.SaveChangesAsync();

        var r = await servicio.CrearAsync(new CrearLiquidacionDto { ProfesionalId = 1, PeriodoDesde = PeriodoDesde, PeriodoHasta = PeriodoHasta });

        r.Total.Should().Be(11200m);
    }

    [Theory]
    [InlineData("OSDE", 11200)]
    [InlineData("PAMI", 4900)]
    [InlineData("IOMA", 6750)]
    [InlineData("PART", 40500)]
    [InlineData(null, 40500)]
    public void La_tabla_de_honorarios_es_una_sola(string? codigo, int esperado)
    {
        Vitalis.Domain.Constants.TarifasHonorarios.HonorarioPorConsulta(codigo).Should().Be(esperado);
    }
}
