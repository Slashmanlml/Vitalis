using Microsoft.EntityFrameworkCore;
using Vitalis.Application.DTOs.Facturas;
using Vitalis.Application.Interfaces;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Domain.Exceptions;
using Vitalis.Infrastructure.Data;

namespace Vitalis.Infrastructure.Services;

public class FacturaService : IFacturaService
{
    private readonly VitalisDbContext _context;

    public FacturaService(VitalisDbContext context) => _context = context;

    /// <summary>Una sola proyección para las tres lecturas (antes había tres copias).</summary>
    private static readonly System.Linq.Expressions.Expression<Func<Factura, FacturaDto>> ADto = f => new FacturaDto
    {
        Id = f.Id,
        PacienteId = f.PacienteId,
        PacienteNombre = f.Paciente.Nombre + " " + f.Paciente.Apellido,
        TurnoId = f.TurnoId,
        TurnoFechaHora = f.Turno != null ? f.Turno.FechaHora : null,
        ProfesionalNombre = f.Turno != null ? f.Turno.Profesional!.Nombre + " " + f.Turno.Profesional.Apellido : null,
        ObraSocialId = f.ObraSocialId,
        ObraSocialNombre = f.ObraSocial != null ? f.ObraSocial.Nombre : null,
        Fecha = f.Fecha,
        Total = f.Total,
        Estado = f.Estado,
        Observaciones = f.Observaciones,
        Detalles = f.Detalles.Select(d => new FacturaDetalleDto
        {
            Id = d.Id, PrestacionId = d.PrestacionId,
            PrestacionNombre = d.Prestacion.Nombre,
            Cantidad = d.Cantidad, PrecioUnitario = d.PrecioUnitario, Subtotal = d.Subtotal
        }).ToList(),
        Pagos = f.Pagos.Select(p => new PagoDto
        {
            Id = p.Id, Fecha = p.Fecha, MedioPago = p.MedioPago,
            Importe = p.Importe, Observaciones = p.Observaciones
        }).ToList()
    };

    public async Task<List<FacturaDto>> ObtenerTodasAsync() =>
        await _context.Facturas.OrderByDescending(f => f.Fecha).Select(ADto).ToListAsync();

    public async Task<List<FacturaDto>> ObtenerPorPacienteAsync(int pacienteId) =>
        await _context.Facturas.Where(f => f.PacienteId == pacienteId).OrderByDescending(f => f.Fecha).Select(ADto).ToListAsync();

    public async Task<FacturaDto?> ObtenerPorIdAsync(int id) =>
        await _context.Facturas.Where(f => f.Id == id).Select(ADto).FirstOrDefaultAsync();

    /// <summary>
    /// Factura una atención.
    ///
    /// Hallazgo H-41 (02/12/2026): la factura solo se vinculaba al paciente. No
    /// se sabía qué atención se cobraba, se podía facturar dos veces la misma, la
    /// obra social salía del paciente de hoy y no de la del turno, y el precio
    /// unitario lo mandaba el navegador. Ahora la factura nace de un turno
    /// atendido; paciente, cobertura y precio salen de la base.
    /// </summary>
    public async Task<FacturaDto> CrearAsync(CrearFacturaDto dto)
    {
        var turno = await _context.Turnos.FirstOrDefaultAsync(t => t.Id == dto.TurnoId)
            ?? throw new NotFoundException("El turno a facturar no existe.");
        if (turno.Estado != EstadosTurno.Atendido)
        {
            throw new ConflictException("Solo se factura una atención realizada: el turno no está atendido.");
        }
        if (await _context.Facturas.AnyAsync(f => f.TurnoId == turno.Id))
        {
            throw new ConflictException("Esta atención ya está facturada.");
        }
        if (dto.Detalles.Count == 0)
        {
            throw new ValidationException("La factura lleva al menos una prestación.");
        }

        var detalles = new List<FacturaDetalle>();
        foreach (var d in dto.Detalles)
        {
            if (d.Cantidad < 1 || d.Cantidad > 99)
            {
                throw new ValidationException("La cantidad de cada prestación va de 1 a 99.");
            }
            var prestacion = await _context.Prestaciones.FindAsync(d.PrestacionId)
                ?? throw new NotFoundException("Prestación no encontrada.");
            if (!prestacion.Activa)
            {
                throw new ConflictException($"La prestación {prestacion.Nombre} está dada de baja.");
            }
            // El precio es el de la prestación, no el que mande el navegador.
            detalles.Add(new FacturaDetalle
            {
                PrestacionId = prestacion.Id,
                Cantidad = d.Cantidad,
                PrecioUnitario = prestacion.ImporteBase,
                Subtotal = d.Cantidad * prestacion.ImporteBase
            });
        }

        var factura = new Factura
        {
            PacienteId = turno.PacienteId,
            TurnoId = turno.Id,
            ObraSocialId = turno.ObraSocialId,
            Fecha = DateTime.UtcNow,
            Total = detalles.Sum(x => x.Subtotal),
            Estado = "Pendiente",
            Observaciones = dto.Observaciones,
            Detalles = detalles
        };

        _context.Facturas.Add(factura);
        await _context.SaveChangesAsync();

        return await ObtenerPorIdAsync(factura.Id) ?? throw new NotFoundException("No se pudo recuperar la factura recién creada.");
    }

    public async Task<List<TurnoSinFacturarDto>> ObtenerTurnosSinFacturarAsync(int dias = 60)
    {
        var desde = DateTime.UtcNow.AddDays(-Math.Clamp(dias, 1, 365));
        var pendientes = await _context.Turnos
            .Where(t => t.Estado == EstadosTurno.Atendido && t.FechaHora >= desde
                        && !_context.Facturas.Any(f => f.TurnoId == t.Id))
            .OrderByDescending(t => t.FechaHora)
            .Select(t => new TurnoSinFacturarDto
            {
                TurnoId = t.Id,
                FechaHora = t.FechaHora,
                PacienteId = t.PacienteId,
                PacienteNombre = t.Paciente!.Nombre + " " + t.Paciente.Apellido,
                ProfesionalId = t.ProfesionalId,
                ProfesionalNombre = t.Profesional!.Nombre + " " + t.Profesional.Apellido,
                EspecialidadNombre = t.Profesional.Especialidad != null ? t.Profesional.Especialidad.Nombre : string.Empty,
                ObraSocialId = t.ObraSocialId,
                ObraSocialNombre = t.ObraSocial!.Nombre
            })
            .ToListAsync();

        // Cada atención propone la consulta de su especialidad (06/12); si el
        // catálogo no la tiene activa, la consulta general. Facturación la puede
        // cambiar y sumar prácticas: es una sugerencia, el precio lo pone el servidor al crear.
        var activas = await _context.Prestaciones.Where(p => p.Activa)
            .Select(p => new { p.Id, p.Codigo }).ToListAsync();
        var porCodigo = activas.GroupBy(p => p.Codigo, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);
        foreach (var t in pendientes)
        {
            t.PrestacionSugeridaId =
                porCodigo.TryGetValue(CatalogoPrestaciones.ConsultaDe(t.EspecialidadNombre), out var id) ? id
                : porCodigo.TryGetValue(CatalogoPrestaciones.ConsultaGeneral, out var general) ? general
                : null;
        }
        return pendientes;
    }

    public async Task<FacturaDto> RegistrarPagoAsync(RegistrarPagoDto dto)
    {
        var factura = await _context.Facturas
            .Include(f => f.Pagos)
            .FirstOrDefaultAsync(f => f.Id == dto.FacturaId)
            ?? throw new NotFoundException("Factura no encontrada.");

        // El importe no tenía ninguna validación. Un importe negativo se aceptaba y
        // se sumaba tal cual, de modo que bastaba registrar un pago en negativo
        // para hacer que una factura ya cobrada volviera al estado "Pago Parcial".
        // En un módulo de facturación eso no es un detalle: es corromper el
        // registro de lo cobrado.
        if (dto.Importe <= 0)
        {
            throw new ValidationException("El importe del pago debe ser mayor a cero.");
        }

        // Una factura saldada no admite pagos nuevos. Antes se aceptaban y quedaba
        // un pago colgado que no correspondía a ninguna deuda.
        if (factura.Estado == "Pagada")
        {
            throw new ConflictException("La factura ya se encuentra saldada; no admite nuevos pagos.");
        }

        // Se calcula ANTES de agregar el nuevo pago: EF Core hace fixup automático
        // de la relación (por FacturaId) y ya suma el pago nuevo a factura.Pagos en
        // cuanto se llama Add(), así que sumar después duplicaría el importe.
        var totalPagadoPrevio = factura.Pagos.Sum(p => p.Importe);

        // Un pago no puede superar lo que falta cobrar: si no, la factura queda
        // "Pagada" con plata de más registrada que no corresponde a ninguna deuda.
        var saldo = factura.Total - totalPagadoPrevio;
        if (dto.Importe > saldo)
        {
            throw new ValidationException($"El pago supera el saldo pendiente de la factura ({saldo:N2}).");
        }

        var pago = new Pago
        {
            FacturaId = dto.FacturaId,
            Fecha = DateTime.UtcNow,
            MedioPago = dto.MedioPago,
            Importe = dto.Importe,
            Observaciones = dto.Observaciones
        };

        _context.Pagos.Add(pago);

        var totalPagado = totalPagadoPrevio + dto.Importe;
        if (totalPagado >= factura.Total)
            factura.Estado = "Pagada";
        else
            factura.Estado = "Pago Parcial";

        await _context.SaveChangesAsync();

        return await ObtenerPorIdAsync(factura.Id) ?? throw new NotFoundException("No se pudo recuperar la factura luego de registrar el pago.");
    }
}
