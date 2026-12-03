using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Domain.Exceptions;
using Vitalis.Infrastructure.Data;
using Vitalis.Infrastructure.Services;
using Xunit;

namespace Vitalis.Tests;

/// <summary>
/// Reporte de agenda por período (H-25). Semana de prueba: lunes 2 a viernes
/// 6 de noviembre de 2026, clínica en UTC−3. Período anterior: 28/10 al 1/11.
/// </summary>
public class ReporteAgendaServiceTests
{
    private readonly VitalisDbContext _ctx;
    private readonly ReporteAgendaService _servicio;
    private static readonly DateOnly Lunes = new(2026, 11, 2);
    private static readonly DateOnly Viernes = new(2026, 11, 6);

    public ReporteAgendaServiceTests()
    {
        var opciones = new DbContextOptionsBuilder<VitalisDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        _ctx = new VitalisDbContext(opciones, new HttpContextAccessor());
        _servicio = new ReporteAgendaService(_ctx, new RelojDePrueba());

        _ctx.Especialidades.Add(new Especialidad { Id = 1, Nombre = "Clínica Médica" });
        _ctx.ObrasSociales.AddRange(new ObraSocial { Id = 1, Nombre = "OSDE", Codigo = "OSDE", Activa = true },
                                    new ObraSocial { Id = 2, Nombre = "Particular", Codigo = "PART", Activa = true });
        _ctx.Profesionales.Add(new Profesional { Id = 1, Nombre = "Laura", Apellido = "Martínez", Matricula = "MN1", EspecialidadId = 1, Activo = true });
        _ctx.Pacientes.AddRange(
            new Paciente { Id = 1, Nombre = "Ana", Apellido = "Pérez", Dni = "1" },
            new Paciente { Id = 2, Nombre = "Beto", Apellido = "Gómez", Dni = "2" },
            new Paciente { Id = 3, Nombre = "Carla", Apellido = "Ruiz", Dni = "3" });
        _ctx.SaveChanges();
    }

    /// <summary>Turno a una hora de la clínica (UTC−3).</summary>
    private void Turno(int paciente, DateOnly dia, int hora, string estado, int obraSocial = 1) =>
        _ctx.Turnos.Add(new Turno
        {
            PacienteId = paciente, ProfesionalId = 1, ObraSocialId = obraSocial, Estado = estado,
            FechaHora = DateTime.SpecifyKind(dia.ToDateTime(new TimeOnly(hora, 0)).AddHours(3), DateTimeKind.Utc)
        });

    private void SemanaTipo()
    {
        Turno(1, Lunes, 9, EstadosTurno.Atendido);
        Turno(2, Lunes, 10, EstadosTurno.Atendido, obraSocial: 2);
        Turno(3, Lunes.AddDays(1), 9, EstadosTurno.Cancelado);
        Turno(3, Lunes.AddDays(2), 9, EstadosTurno.Confirmado); // pasó y nadie lo cerró
        Turno(1, new DateOnly(2026, 10, 28), 9, EstadosTurno.Atendido); // período anterior: Ana ya venía
        _ctx.SaveChanges();
    }

    [Fact]
    public async Task Cuenta_atendidos_sin_atender_y_cancelados_del_periodo()
    {
        SemanaTipo();

        var r = await _servicio.ObtenerAsync(Lunes, Viernes);

        r.Actual.TurnosDados.Should().Be(3);
        r.Actual.Atendidos.Should().Be(2);
        r.Actual.SinAtender.Should().Be(1);
        r.Actual.Cancelados.Should().Be(1);
        r.Actual.TasaSinAtender.Should().Be(Math.Round(1m / 3m, 4));
    }

    [Fact]
    public async Task La_capacidad_es_la_grilla_de_los_dias_habiles_y_la_ocupacion_sale_de_ahi()
    {
        SemanaTipo();

        var r = await _servicio.ObtenerAsync(Lunes, Viernes);

        r.Actual.HorariosDisponibles.Should().Be(5 * 24, "lunes a viernes, de 08:00 a 19:30 cada 30 minutos");
        r.Actual.Ocupacion.Should().Be(Math.Round(3m / 120m, 4));
        r.PorProfesional.Should().ContainSingle().Which.HorariosDisponibles.Should().Be(120);
    }

    [Fact]
    public async Task Un_dia_bloqueado_no_cuenta_como_capacidad()
    {
        _ctx.BloqueosAgenda.Add(new BloqueoAgenda
        {
            ProfesionalId = 1, Motivo = "Congreso",
            FechaHoraInicio = DateTime.SpecifyKind(Viernes.ToDateTime(new TimeOnly(8, 0)).AddHours(3), DateTimeKind.Utc),
            FechaHoraFin = DateTime.SpecifyKind(Viernes.ToDateTime(new TimeOnly(20, 0)).AddHours(3), DateTimeKind.Utc)
        });
        _ctx.SaveChanges();

        var r = await _servicio.ObtenerAsync(Lunes, Viernes);

        r.Actual.HorariosDisponibles.Should().Be(4 * 24);
    }

    [Fact]
    public async Task Compara_con_el_periodo_anterior_de_igual_duracion()
    {
        SemanaTipo();

        var r = await _servicio.ObtenerAsync(Lunes, Viernes);

        r.AnteriorDesde.Should().Be(new DateOnly(2026, 10, 28));
        r.AnteriorHasta.Should().Be(new DateOnly(2026, 11, 1));
        r.Anterior.Atendidos.Should().Be(1);
    }

    [Fact]
    public async Task Paciente_nuevo_es_el_que_no_tenia_atenciones_antes_del_periodo()
    {
        SemanaTipo();

        var r = await _servicio.ObtenerAsync(Lunes, Viernes);

        r.Actual.PacientesAtendidos.Should().Be(2);
        r.Actual.PacientesNuevos.Should().Be(1, "Ana ya se había atendido en octubre; Beto es nuevo");
    }

    [Fact]
    public async Task Un_turno_de_la_noche_del_viernes_es_del_viernes_aunque_en_UTC_sea_sabado()
    {
        Turno(1, Viernes, 21, EstadosTurno.Atendido); // 00:00 UTC del sábado
        _ctx.SaveChanges();

        var r = await _servicio.ObtenerAsync(Lunes, Viernes);

        r.Actual.Atendidos.Should().Be(1);
        r.DemandaPorDia.Single(d => d.Etiqueta == "Viernes").Cantidad.Should().Be(1);
    }

    [Fact]
    public async Task Atenciones_por_cobertura_y_fin_de_semana_sin_capacidad()
    {
        SemanaTipo();

        var r = await _servicio.ObtenerAsync(Lunes, Viernes);
        r.AtendidosPorObraSocial.Select(c => c.Etiqueta).Should().BeEquivalentTo(new[] { "OSDE", "Particular" });

        var finde = await _servicio.ObtenerAsync(new DateOnly(2026, 11, 7), new DateOnly(2026, 11, 8));
        finde.Actual.HorariosDisponibles.Should().Be(0);
        finde.Actual.Ocupacion.Should().BeNull("sin capacidad no hay porcentaje que calcular");
    }

    [Theory]
    [InlineData("2026-11-06", "2026-11-02")]
    [InlineData("2025-01-01", "2026-11-02")]
    public async Task Rechaza_periodos_invertidos_o_de_mas_de_un_anio(string desde, string hasta)
    {
        var act = () => _servicio.ObtenerAsync(DateOnly.Parse(desde), DateOnly.Parse(hasta));

        await act.Should().ThrowAsync<ValidationException>();
    }
}
