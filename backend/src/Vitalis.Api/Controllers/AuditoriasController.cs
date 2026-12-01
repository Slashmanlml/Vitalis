using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Threading.Tasks;
using Vitalis.Application.DTOs.Auditorias;
using Vitalis.Domain.Constants;
using Vitalis.Infrastructure.Data;

namespace Vitalis.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = Roles.Administrador)]
public class AuditoriasController : ControllerBase
{
    private readonly VitalisDbContext _context;

    public AuditoriasController(VitalisDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Tablas cuyo contenido es materia de secreto profesional. De sus registros
    /// de auditoría se informa QUIÉN hizo QUÉ y CUÁNDO, pero no el detalle.
    ///
    /// El administrador no tiene acceso a la historia clínica. Sin este filtro
    /// la tendría igual: el registro de auditoría guarda el JSON completo de la
    /// fila modificada, diagnóstico incluido. Restringir la puerta principal y
    /// dejar abierta la ventana no restringe nada.
    /// </summary>
    private static readonly HashSet<string> TablasClinicas = new(StringComparer.OrdinalIgnoreCase)
    {
        "consultas_medicas",
        "prescripciones",
        "prescripcion_detalles",
        "antecedentes_clinicos",
        "alergias"
    };

    /// <summary>
    /// Registro de auditoría paginado y filtrado en la base. La lista no trae
    /// el detalle de los cambios (el JSON de cada fila): se pide registro por
    /// registro al abrirlo.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<PaginaAuditoriaDto>> ObtenerPagina(
        [FromQuery] string? texto = null,
        [FromQuery] string? accion = null,
        [FromQuery] string? tabla = null,
        [FromQuery] DateTime? desde = null,
        [FromQuery] DateTime? hasta = null,
        [FromQuery] int pagina = 1,
        [FromQuery] int tamanio = 50)
    {
        pagina = Math.Max(1, pagina);
        tamanio = Math.Clamp(tamanio, 10, 200);

        var query = _context.Auditorias.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(accion)) query = query.Where(a => a.Accion == accion);
        if (!string.IsNullOrWhiteSpace(tabla)) query = query.Where(a => a.Tabla == tabla);
        if (desde is DateTime d) query = query.Where(a => a.Fecha >= DateTime.SpecifyKind(d, DateTimeKind.Utc));
        if (hasta is DateTime h) query = query.Where(a => a.Fecha < DateTime.SpecifyKind(h.Date.AddDays(1), DateTimeKind.Utc));
        if (!string.IsNullOrWhiteSpace(texto))
        {
            var t = texto.Trim().ToLower();
            query = query.Where(a => (a.UsuarioEmail != null && a.UsuarioEmail.ToLower().Contains(t)) || a.ClavePrimaria == t);
        }

        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(a => a.Fecha).ThenByDescending(a => a.Id)
            .Skip((pagina - 1) * tamanio).Take(tamanio)
            .Select(a => new AuditoriaDto
            {
                Id = a.Id,
                UsuarioEmail = a.UsuarioEmail,
                Accion = a.Accion,
                Tabla = a.Tabla,
                ClavePrimaria = a.ClavePrimaria,
                Fecha = a.Fecha
            })
            .ToListAsync();
        foreach (var i in items) i.ContenidoClinicoOculto = TablasClinicas.Contains(i.Tabla);

        var tablas = await _context.Auditorias.Select(a => a.Tabla).Distinct().OrderBy(x => x).ToListAsync();

        return Ok(new PaginaAuditoriaDto { Items = items, Total = total, Pagina = pagina, Tamanio = tamanio, Tablas = tablas });
    }

    /// <summary>Un registro con el detalle de los cambios (salvo tablas clínicas).</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<AuditoriaDto>> ObtenerPorId(int id)
    {
        var a = await _context.Auditorias.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (a == null) return NotFound();

        var esClinica = TablasClinicas.Contains(a.Tabla);
        return Ok(new AuditoriaDto
        {
            Id = a.Id,
            UsuarioEmail = a.UsuarioEmail,
            Accion = a.Accion,
            Tabla = a.Tabla,
            ClavePrimaria = a.ClavePrimaria,
            Fecha = a.Fecha,
            // La trazabilidad se conserva entera: se sigue viendo que tal
            // usuario modificó tal registro de tal tabla en tal momento. Lo
            // único que no se devuelve es el contenido clínico.
            ValoresAnteriores = esClinica ? null : a.ValoresAnteriores,
            ValoresNuevos = esClinica ? null : a.ValoresNuevos,
            ContenidoClinicoOculto = esClinica
        });
    }
}
