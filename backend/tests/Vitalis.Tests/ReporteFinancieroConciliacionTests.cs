using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Infrastructure.Data;
using Vitalis.Infrastructure.Services;
using Xunit;

namespace Vitalis.Tests;

/// <summary>
/// H-23: el resumen financiero mezclaba la caja del período con lo facturado en
/// el período y las liquidaciones creadas (no las del período). Daba cobrado
/// mayor que facturado, tasa del 100 % y margen negativo. Escenario de
/// noviembre: se cobran facturas de octubre, quedan facturas de noviembre sin
/// cobrar y se liquida octubre en noviembre.
/// </summary>
public class ReporteFinancieroConciliacionTests
{
    private readonly VitalisDbContext _context;
    private readonly ReporteFacturacionService _service;
    private static DateTime D(int mes, int dia) => new(2026, mes, dia, 12, 0, 0, DateTimeKind.Utc);

    public ReporteFinancieroConciliacionTests()
    {
        _context = new VitalisDbContext(new DbContextOptionsBuilder<VitalisDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new HttpContextAccessor());
        _service = new ReporteFacturacionService(_context);

        _context.ObrasSociales.AddRange(
            new ObraSocial { Id = 1, Nombre = "OSDE", Codigo = "OSDE", Activa = true },
            new ObraSocial { Id = 2, Nombre = "PAMI", Codigo = "PAMI", Activa = true });
        _context.Pacientes.Add(new Paciente { Id = 1, Nombre = "Sofía", Apellido = "Rodríguez", Dni = "1", ObraSocialId = 2, Activo = true });
        _context.Especialidades.Add(new Especialidad { Id = 1, Nombre = "Clínica" });
        _context.Profesionales.Add(new Profesional { Id = 1, Nombre = "Laura", Apellido = "Martínez", Matricula = "1", EspecialidadId = 1, Activo = true });

        // Octubre: 50.000 facturados, se cobran en noviembre.
        var oct = new Factura { Id = 1, PacienteId = 1, ObraSocialId = 1, Fecha = D(10, 20), Total = 50000m, Estado = "Pagada" };
        oct.Pagos.Add(new Pago { Id = 1, Fecha = D(11, 5), Importe = 50000m, MedioPago = "Transferencia" });
        // Noviembre: 30.000 por OSDE (cobrado 10.000) y 20.000 por PAMI (sin cobrar).
        var nov1 = new Factura { Id = 2, PacienteId = 1, ObraSocialId = 1, Fecha = D(11, 10), Total = 30000m, Estado = "Pago Parcial" };
        nov1.Pagos.Add(new Pago { Id = 2, Fecha = D(11, 10), Importe = 10000m, MedioPago = "Efectivo" });
        var nov2 = new Factura { Id = 3, PacienteId = 1, ObraSocialId = 2, Fecha = D(11, 20), Total = 20000m, Estado = "Pendiente" };
        _context.Facturas.AddRange(oct, nov1, nov2);

        // Liquidación de octubre creada en noviembre, y la de noviembre.
        _context.Liquidaciones.AddRange(
            new Liquidacion { Id = 1, ProfesionalId = 1, PeriodoDesde = D(10, 1).Date, PeriodoHasta = D(10, 31).Date, FechaCreacion = D(11, 3), Total = 35000m, Estado = "Liquidada" },
            new Liquidacion { Id = 2, ProfesionalId = 1, PeriodoDesde = D(11, 1).Date, PeriodoHasta = D(11, 30).Date, FechaCreacion = D(12, 1), Total = 20000m, Estado = "Pendiente" });

        // Un turno atendido de noviembre sin factura.
        _context.Turnos.Add(new Turno { Id = 9, PacienteId = 1, ProfesionalId = 1, ObraSocialId = 1, FechaHora = D(11, 25), Estado = EstadosTurno.Atendido });
        _context.SaveChanges();
    }

    private Task<Vitalis.Application.DTOs.Reportes.ResumenFinancieroDto> Noviembre() =>
        _service.ObtenerResumenFinancieroAsync(new DateTime(2026, 11, 1), new DateTime(2026, 11, 30));

    [Fact]
    public async Task Devengado_LoCobradoNuncaSuperaLoFacturado_YConcilia()
    {
        var r = await Noviembre();

        r.TotalFacturado.Should().Be(50000m);
        r.CobradoDeLoFacturado.Should().Be(10000m);
        r.SaldoPendiente.Should().Be(40000m);
        (r.CobradoDeLoFacturado + r.SaldoPendiente).Should().Be(r.TotalFacturado);
        r.TasaCobranzaPorcentaje.Should().Be(20.0);
    }

    [Fact]
    public async Task Caja_IncluyeLoCobradoDeFacturasAnteriores_YLoInformaAparte()
    {
        var r = await Noviembre();

        r.IngresosDeCaja.Should().Be(60000m);              // 50.000 de octubre + 10.000 de noviembre
        r.IngresosDeFacturasAnteriores.Should().Be(50000m);
        r.CantidadPagos.Should().Be(2);
    }

    [Fact]
    public async Task Honorarios_SonLosDelPeriodoLiquidado_NoLosCreadosEnElPeriodo()
    {
        var r = await Noviembre();

        r.TotalLiquidado.Should().Be(20000m); // la de octubre (creada en noviembre) no cuenta
        r.ResultadoDelPeriodo.Should().Be(30000m);
    }

    [Fact]
    public async Task CuentaPorObraSocial_UsaLaCoberturaDeLaFactura_YOrdenaPorDeuda()
    {
        var r = await Noviembre();

        // El paciente hoy es de PAMI, pero la factura 2 fue a OSDE.
        // Las dos deben 20.000: a igual deuda, primero la que más facturó.
        r.PorObraSocial.Select(o => o.ObraSocialNombre).Should().Equal("OSDE", "PAMI");
        var osde = r.PorObraSocial.Single(o => o.ObraSocialNombre == "OSDE");
        osde.Facturado.Should().Be(30000m);
        osde.Cobrado.Should().Be(10000m);
        osde.Pendiente.Should().Be(20000m);
    }

    [Fact]
    public async Task InformaLasAtencionesSinFacturar()
    {
        (await Noviembre()).AtencionesSinFacturar.Should().Be(1);
    }
}
