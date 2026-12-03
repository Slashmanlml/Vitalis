using Microsoft.EntityFrameworkCore;
using Vitalis.Application.DTOs.Reportes;
using Vitalis.Application.Interfaces;
using Vitalis.Domain.Constants;
using Vitalis.Infrastructure.Data;

namespace Vitalis.Infrastructure.Services;

public class ReporteFacturacionService : IReporteFacturacionService
{
    private readonly VitalisDbContext _context;

    public ReporteFacturacionService(VitalisDbContext context)
    {
        _context = context;
    }

    public async Task<ReporteFacturacionPorPeriodoDto> ObtenerFacturacionPorPeriodoAsync(DateTime desde, DateTime hasta)
    {
        var (desdeUtc, hastaUtc) = NormalizarRangoFechas(desde, hasta);

        var facturas = await _context.Facturas
            .Include(f => f.ObraSocial)
            .Include(f => f.Paciente)
                .ThenInclude(p => p.ObraSocial)
            .Where(f => f.Fecha >= desdeUtc && f.Fecha <= hastaUtc)
            .ToListAsync();

        decimal totalFacturado = facturas.Sum(f => f.Total);
        int cantidadFacturas = facturas.Count;
        decimal promedio = cantidadFacturas > 0 ? Math.Round(totalFacturado / cantidadFacturas, 2) : 0m;

        var porObraSocial = facturas
            .GroupBy(f => new { Id = ObraSocialIdDe(f), Nombre = ObraSocialNombreDe(f) })
            .Select(g =>
            {
                decimal subtotal = g.Sum(f => f.Total);
                double porcentaje = totalFacturado > 0 
                    ? (double)Math.Round((subtotal / totalFacturado) * 100, 2) 
                    : 0;

                return new FacturacionPorObraSocialItemDto
                {
                    ObraSocialId = g.Key.Id,
                    ObraSocialNombre = g.Key.Nombre,
                    TotalFacturado = subtotal,
                    CantidadFacturas = g.Count(),
                    PorcentajeDelTotal = porcentaje
                };
            })
            .OrderByDescending(x => x.TotalFacturado)
            .ToList();

        return new ReporteFacturacionPorPeriodoDto
        {
            PeriodoDesde = desdeUtc,
            PeriodoHasta = hastaUtc,
            TotalFacturado = totalFacturado,
            CantidadFacturas = cantidadFacturas,
            PromedioPorFactura = promedio,
            PorObraSocial = porObraSocial
        };
    }

    /// <summary>
    /// Cobranzas del período. Antes se dividía la CAJA del período (pagos
    /// recibidos, aunque fueran de facturas de meses anteriores) por lo FACTURADO
    /// en el período: daba "cobrado mayor que facturado" y una tasa del 100 %
    /// (H-23). Ahora la tasa y el pendiente salen de las facturas del período y de
    /// sus propios pagos; la caja se informa aparte.
    /// </summary>
    public async Task<ReporteCobranzasDto> ObtenerCobranzasAsync(DateTime desde, DateTime hasta)
    {
        var (desdeUtc, hastaUtc) = NormalizarRangoFechas(desde, hasta);

        var facturas = await _context.Facturas
            .Include(f => f.Pagos)
            .Where(f => f.Fecha >= desdeUtc && f.Fecha <= hastaUtc)
            .ToListAsync();

        decimal totalFacturado = facturas.Sum(f => f.Total);
        decimal cobradoDeLoFacturado = facturas.Sum(f => f.Pagos.Sum(p => p.Importe));
        decimal saldoPendiente = totalFacturado - cobradoDeLoFacturado;

        var pagos = await _context.Pagos
            .Include(p => p.Factura)
            .Where(p => p.Fecha >= desdeUtc && p.Fecha <= hastaUtc)
            .ToListAsync();

        decimal caja = pagos.Sum(p => p.Importe);
        decimal deAnteriores = pagos.Where(p => p.Factura.Fecha < desdeUtc).Sum(p => p.Importe);

        double tasaCobranza = totalFacturado > 0
            ? (double)Math.Round(cobradoDeLoFacturado / totalFacturado * 100, 2)
            : 0.0;

        var porMedioPago = pagos
            .GroupBy(p => string.IsNullOrWhiteSpace(p.MedioPago) ? "Sin especificar" : p.MedioPago)
            .Select(g =>
            {
                decimal subtotal = g.Sum(p => p.Importe);
                return new CobranzaPorMedioPagoItemDto
                {
                    MedioPago = g.Key,
                    TotalCobrado = subtotal,
                    CantidadPagos = g.Count(),
                    PorcentajeDelTotal = caja > 0 ? (double)Math.Round(subtotal / caja * 100, 2) : 0
                };
            })
            .OrderByDescending(x => x.TotalCobrado)
            .ToList();

        return new ReporteCobranzasDto
        {
            PeriodoDesde = desdeUtc,
            PeriodoHasta = hastaUtc,
            TotalFacturado = totalFacturado,
            TotalCobrado = caja,
            CobradoDeLoFacturado = cobradoDeLoFacturado,
            CobradoDeFacturasAnteriores = deAnteriores,
            SaldoPendiente = saldoPendiente,
            TasaCobranzaPorcentaje = tasaCobranza,
            CantidadPagos = pagos.Count,
            PorMedioPago = porMedioPago
        };
    }

    public async Task<ReporteLiquidacionesPorPeriodoDto> ObtenerLiquidacionesPorPeriodoAsync(DateTime desde, DateTime hasta)
    {
        var (desdeUtc, hastaUtc) = NormalizarRangoFechas(desde, hasta);

        var liquidaciones = await _context.Liquidaciones
            .Include(l => l.Profesional)
                .ThenInclude(p => p.Especialidad)
            // Los honorarios de un período son los de las liquidaciones de ESE
            // período, no las creadas en él: antes se mezclaban y el resultado
            // comparaba facturación de un mes con honorarios de otro (H-23).
            .Where(l => l.PeriodoDesde >= desdeUtc && l.PeriodoHasta <= hastaUtc)
            .ToListAsync();

        decimal totalLiquidado = liquidaciones.Sum(l => l.Total);
        int cantidadLiquidaciones = liquidaciones.Count;

        var porProfesional = liquidaciones
            .GroupBy(l => new
            {
                l.ProfesionalId,
                Nombre = l.Profesional != null ? $"{l.Profesional.Nombre} {l.Profesional.Apellido}" : "Médico Desconocido",
                Especialidad = l.Profesional?.Especialidad?.Nombre ?? "General"
            })
            .Select(g =>
            {
                decimal subtotal = g.Sum(l => l.Total);
                double porcentaje = totalLiquidado > 0
                    ? (double)Math.Round((subtotal / totalLiquidado) * 100, 2)
                    : 0;

                // Estado más frecuente
                string estadoPredominante = g
                    .GroupBy(l => l.Estado)
                    .OrderByDescending(eg => eg.Count())
                    .Select(eg => eg.Key)
                    .FirstOrDefault() ?? "Pendiente";

                return new LiquidacionProfesionalItemDto
                {
                    ProfesionalId = g.Key.ProfesionalId,
                    ProfesionalNombre = g.Key.Nombre,
                    Especialidad = g.Key.Especialidad,
                    TotalLiquidado = subtotal,
                    CantidadLiquidaciones = g.Count(),
                    Estado = estadoPredominante,
                    PorcentajeDelTotal = porcentaje
                };
            })
            .OrderByDescending(x => x.TotalLiquidado)
            .ToList();

        return new ReporteLiquidacionesPorPeriodoDto
        {
            PeriodoDesde = desdeUtc,
            PeriodoHasta = hastaUtc,
            TotalLiquidado = totalLiquidado,
            CantidadLiquidaciones = cantidadLiquidaciones,
            PorProfesional = porProfesional
        };
    }

    public async Task<ResumenFinancieroDto> ObtenerResumenFinancieroAsync(DateTime desde, DateTime hasta)
    {
        var (desdeUtc, hastaUtc) = NormalizarRangoFechas(desde, hasta);
        var facturacion = await ObtenerFacturacionPorPeriodoAsync(desde, hasta);
        var cobranzas = await ObtenerCobranzasAsync(desde, hasta);
        var liquidaciones = await ObtenerLiquidacionesPorPeriodoAsync(desde, hasta);

        // Cuenta por obra social: lo facturado en el período, lo cobrado de eso y lo que se debe.
        var facturas = await _context.Facturas
            .Include(f => f.Pagos)
            .Include(f => f.ObraSocial)
            .Include(f => f.Paciente).ThenInclude(p => p.ObraSocial)
            .Where(f => f.Fecha >= desdeUtc && f.Fecha <= hastaUtc)
            .ToListAsync();
        var porObraSocial = facturas
            .GroupBy(f => new { Id = ObraSocialIdDe(f), Nombre = ObraSocialNombreDe(f) })
            .Select(g =>
            {
                var facturado = g.Sum(f => f.Total);
                var cobrado = g.Sum(f => f.Pagos.Sum(p => p.Importe));
                return new CuentaObraSocialItemDto
                {
                    ObraSocialId = g.Key.Id,
                    ObraSocialNombre = g.Key.Nombre,
                    CantidadFacturas = g.Count(),
                    Facturado = facturado,
                    Cobrado = cobrado,
                    Pendiente = facturado - cobrado
                };
            })
            .OrderByDescending(x => x.Pendiente).ThenByDescending(x => x.Facturado)
            .ToList();

        var atendidosSinFacturar = await _context.Turnos.CountAsync(t =>
            t.Estado == EstadosTurno.Atendido && t.FechaHora >= desdeUtc && t.FechaHora <= hastaUtc
            && !_context.Facturas.Any(f => f.TurnoId == t.Id));

        decimal resultado = facturacion.TotalFacturado - liquidaciones.TotalLiquidado;

        return new ResumenFinancieroDto
        {
            PeriodoDesde = facturacion.PeriodoDesde,
            PeriodoHasta = facturacion.PeriodoHasta,
            TotalFacturado = facturacion.TotalFacturado,
            CantidadFacturas = facturacion.CantidadFacturas,
            CobradoDeLoFacturado = cobranzas.CobradoDeLoFacturado,
            SaldoPendiente = cobranzas.SaldoPendiente,
            TasaCobranzaPorcentaje = cobranzas.TasaCobranzaPorcentaje,
            IngresosDeCaja = cobranzas.TotalCobrado,
            IngresosDeFacturasAnteriores = cobranzas.CobradoDeFacturasAnteriores,
            CantidadPagos = cobranzas.CantidadPagos,
            TotalLiquidado = liquidaciones.TotalLiquidado,
            CantidadLiquidaciones = liquidaciones.CantidadLiquidaciones,
            ResultadoDelPeriodo = resultado,
            AtencionesSinFacturar = atendidosSinFacturar,
            TotalCobrado = cobranzas.TotalCobrado,
            MargenBruto = resultado,
            PorObraSocial = porObraSocial,
            TopObrasSociales = facturacion.PorObraSocial.Take(5).ToList(),
            MediosPago = cobranzas.PorMedioPago,
            TopLiquidacionesProfesionales = liquidaciones.PorProfesional.Take(5).ToList()
        };
    }

    /// <summary>La cobertura facturada: la de la factura; en las anteriores al vínculo con el turno, la del paciente.</summary>
    private static int? ObraSocialIdDe(Domain.Entities.Factura f) => f.ObraSocialId ?? f.Paciente?.ObraSocialId;

    private static string ObraSocialNombreDe(Domain.Entities.Factura f) =>
        f.ObraSocial?.Nombre ?? f.Paciente?.ObraSocial?.Nombre ?? "Particular / Sin Obra Social";

    private static (DateTime DesdeUtc, DateTime HastaUtc) NormalizarRangoFechas(DateTime desde, DateTime hasta)
    {
        var d = DateTime.SpecifyKind(desde.Date, DateTimeKind.Utc);
        var h = DateTime.SpecifyKind(hasta.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc);
        return (d, h);
    }
}
