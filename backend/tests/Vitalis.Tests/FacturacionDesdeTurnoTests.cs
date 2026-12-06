using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Vitalis.Application.DTOs.Facturas;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Domain.Exceptions;
using Vitalis.Infrastructure.Data;
using Vitalis.Infrastructure.Services;
using Xunit;

namespace Vitalis.Tests;

/// <summary>
/// H-41: la factura nace de un turno atendido, una sola vez; paciente,
/// cobertura y precio salen de la base, no del pedido.
/// </summary>
public class FacturacionDesdeTurnoTests
{
    private readonly VitalisDbContext _context;
    private readonly FacturaService _service;

    public FacturacionDesdeTurnoTests()
    {
        _context = new VitalisDbContext(new DbContextOptionsBuilder<VitalisDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new HttpContextAccessor());
        _service = new FacturaService(_context);
        _context.ObrasSociales.AddRange(
            new ObraSocial { Id = 1, Nombre = "OSDE", Codigo = "OSDE", Activa = true },
            new ObraSocial { Id = 2, Nombre = "PAMI", Codigo = "PAMI", Activa = true });
        _context.Pacientes.AddRange(
            new Paciente { Id = 1, Nombre = "Sofía", Apellido = "Rodríguez", Dni = "30123456", ObraSocialId = 2, Activo = true },
            new Paciente { Id = 2, Nombre = "Alma", Apellido = "Gauto", Dni = "50907036", Activo = true });
        _context.Especialidades.Add(new Especialidad { Id = 1, Nombre = "Clínica Médica" });
        _context.Profesionales.Add(new Profesional { Id = 1, Nombre = "Laura", Apellido = "Martínez", Matricula = "MP-1002", EspecialidadId = 1, Activo = true });
        _context.Prestaciones.AddRange(
            new Prestacion { Id = 1, Nombre = "Consulta", Codigo = "CONS-GEN", ImporteBase = 25000m, Activa = true },
            new Prestacion { Id = 2, Nombre = "ECG", Codigo = "ECG", ImporteBase = 18000m, Activa = true },
            new Prestacion { Id = 3, Nombre = "Vieja", Codigo = "OLD", ImporteBase = 1m, Activa = false });
        _context.SaveChanges();
    }

    private Turno Turno(string estado, int pacienteId = 1, int obraSocialId = 1, int horasAtras = 2)
    {
        var t = new Turno { PacienteId = pacienteId, ProfesionalId = 1, ObraSocialId = obraSocialId, FechaHora = DateTime.UtcNow.AddHours(-horasAtras), Estado = estado, Confirmado = true };
        _context.Turnos.Add(t);
        _context.SaveChanges();
        return t;
    }

    private static CrearFacturaDto Pedido(int turnoId, params (int prestacion, int cantidad, decimal precio)[] items) => new()
    {
        TurnoId = turnoId,
        Detalles = items.Select(i => new CrearFacturaDetalleDto { PrestacionId = i.prestacion, Cantidad = i.cantidad, PrecioUnitario = i.precio }).ToList()
    };

    [Fact]
    public async Task Factura_TomaPacienteYCoberturaDelTurno()
    {
        // El paciente hoy es de PAMI, pero la atención fue por OSDE: se factura a OSDE.
        var t = Turno(EstadosTurno.Atendido, pacienteId: 1, obraSocialId: 1);
        var dto = Pedido(t.Id, (1, 1, 25000m));
        dto.PacienteId = 2; // el pedido miente: se ignora

        var f = await _service.CrearAsync(dto);

        f.PacienteId.Should().Be(1);
        f.TurnoId.Should().Be(t.Id);
        f.ObraSocialId.Should().Be(1);
        f.ObraSocialNombre.Should().Be("OSDE");
        f.ProfesionalNombre.Should().Be("Laura Martínez");
    }

    [Fact]
    public async Task Factura_ElPrecioEsElDeLaPrestacion_NoElDelPedido()
    {
        var t = Turno(EstadosTurno.Atendido);
        var f = await _service.CrearAsync(Pedido(t.Id, (1, 1, 1m), (2, 2, 0.5m)));

        f.Detalles.Single(d => d.PrestacionId == 1).PrecioUnitario.Should().Be(25000m);
        f.Total.Should().Be(25000m + 2 * 18000m);
    }

    [Theory]
    [InlineData(EstadosTurno.Confirmado)]
    [InlineData(EstadosTurno.EnAtencion)]
    [InlineData(EstadosTurno.Cancelado)]
    public async Task Factura_TurnoNoAtendido_Rechaza(string estado)
    {
        var t = Turno(estado);
        var act = () => _service.CrearAsync(Pedido(t.Id, (1, 1, 0)));
        await act.Should().ThrowAsync<ConflictException>().WithMessage("*no está atendido*");
    }

    [Fact]
    public async Task Factura_MismaAtencionDosVeces_Rechaza()
    {
        var t = Turno(EstadosTurno.Atendido);
        await _service.CrearAsync(Pedido(t.Id, (1, 1, 0)));

        var act = () => _service.CrearAsync(Pedido(t.Id, (1, 1, 0)));
        await act.Should().ThrowAsync<ConflictException>().WithMessage("*ya está facturada*");
        (await _context.Facturas.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Factura_TurnoInexistente_NotFound()
    {
        var act = () => _service.CrearAsync(Pedido(999, (1, 1, 0)));
        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Factura_PrestacionDadaDeBaja_Rechaza()
    {
        var t = Turno(EstadosTurno.Atendido);
        var act = () => _service.CrearAsync(Pedido(t.Id, (3, 1, 0)));
        await act.Should().ThrowAsync<ConflictException>().WithMessage("*dada de baja*");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public async Task Factura_CantidadFueraDeRango_Rechaza(int cantidad)
    {
        var t = Turno(EstadosTurno.Atendido);
        var act = () => _service.CrearAsync(Pedido(t.Id, (1, cantidad, 0)));
        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task Factura_SinPrestaciones_Rechaza()
    {
        var t = Turno(EstadosTurno.Atendido);
        var act = () => _service.CrearAsync(Pedido(t.Id));
        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task SinFacturar_ListaSoloAtendidosRecientesSinFactura()
    {
        var facturado = Turno(EstadosTurno.Atendido);
        var pendiente = Turno(EstadosTurno.Atendido, pacienteId: 2);
        Turno(EstadosTurno.Confirmado);
        Turno(EstadosTurno.Atendido, horasAtras: 24 * 90); // fuera de los 60 días
        await _service.CrearAsync(Pedido(facturado.Id, (1, 1, 0)));

        var lista = await _service.ObtenerTurnosSinFacturarAsync();

        lista.Select(x => x.TurnoId).Should().Equal(pendiente.Id);
        lista.Single().ObraSocialNombre.Should().Be("OSDE");
        lista.Single().PacienteNombre.Should().Be("Alma Gauto");
    }

    [Fact]
    public async Task SinFacturar_ProponeLaConsultaDeLaEspecialidad_OLaGeneral()
    {
        // Cardiología tiene su consulta en el catálogo; Clínica Médica usa la general.
        _context.Especialidades.Add(new Especialidad { Id = 2, Nombre = "Cardiología" });
        _context.Profesionales.Add(new Profesional { Id = 2, Nombre = "Alejandro", Apellido = "Gómez", Matricula = "MP-1001", EspecialidadId = 2, Activo = true });
        _context.Prestaciones.Add(new Prestacion { Id = 4, Nombre = "Consulta cardiológica", Codigo = "CONS-CAR", ImporteBase = 45000m, Activa = true });
        _context.SaveChanges();
        var clinica = Turno(EstadosTurno.Atendido);
        var cardio = new Turno { PacienteId = 2, ProfesionalId = 2, ObraSocialId = 1, FechaHora = DateTime.UtcNow.AddHours(-3), Estado = EstadosTurno.Atendido, Confirmado = true };
        _context.Turnos.Add(cardio);
        _context.SaveChanges();

        var lista = await _service.ObtenerTurnosSinFacturarAsync();

        lista.Single(t => t.TurnoId == cardio.Id).Should().Match<TurnoSinFacturarDto>(t =>
            t.PrestacionSugeridaId == 4 && t.EspecialidadNombre == "Cardiología" && t.ProfesionalId == 2);
        lista.Single(t => t.TurnoId == clinica.Id).PrestacionSugeridaId.Should().Be(1);
    }

    [Fact]
    public async Task Factura_ConConsultaYPracticas_GuardaCadaRenglon()
    {
        var t = Turno(EstadosTurno.Atendido);

        var f = await _service.CrearAsync(Pedido(t.Id, (1, 1, 0m), (2, 2, 0m)));

        f.Detalles.Should().HaveCount(2);
        f.Detalles.Single(d => d.PrestacionId == 2).Subtotal.Should().Be(36000m);
        f.Total.Should().Be(25000m + 36000m);
    }
}
