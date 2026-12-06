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
        [FromQuery] int? pacienteId = null,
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

        if (pacienteId is int pid)
            query = await FiltrarPorPacienteAsync(query, pid);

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
        await CompletarPacientesAsync(items);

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
        var dto = new AuditoriaDto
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
        };
        await CompletarPacientesAsync(new List<AuditoriaDto> { dto });
        return Ok(dto);
    }

    /// <summary>
    /// Auditoría de seguridad de las cuentas en un período (por defecto, los
    /// últimos 30 días): ingresos, intentos fallidos, bloqueos, cambios de
    /// contraseña, altas, bajas y cambios de rol. Los intentos con un correo que
    /// no existe no quedan acá (no hay cuenta a la cual atribuirlos): los
    /// registra el log de la aplicación.
    /// </summary>
    [HttpGet("seguridad")]
    public async Task<ActionResult<ResumenSeguridadDto>> Seguridad([FromQuery] DateTime? desde = null, [FromQuery] DateTime? hasta = null)
    {
        var fin = DateTime.SpecifyKind((hasta ?? DateTime.UtcNow.Date).Date.AddDays(1), DateTimeKind.Utc);
        var inicio = DateTime.SpecifyKind((desde ?? fin.AddDays(-30)).Date, DateTimeKind.Utc);
        if (inicio >= fin) return BadRequest(new { mensaje = "La fecha \"desde\" tiene que ser anterior a \"hasta\"." });

        var registros = await _context.Auditorias.AsNoTracking()
            .Where(a => a.Tabla == "usuarios" && a.Fecha >= inicio && a.Fecha < fin)
            .OrderByDescending(a => a.Fecha)
            .Select(a => new { a.Fecha, a.Accion, a.ClavePrimaria, a.UsuarioEmail, a.ValoresAnteriores, a.ValoresNuevos })
            .ToListAsync();
        var cuentas = await _context.Usuarios.AsNoTracking().ToDictionaryAsync(u => u.Id.ToString(), u => u.Email);

        var r = new ResumenSeguridadDto { Desde = inicio, Hasta = fin.AddDays(-1) };
        foreach (var a in registros)
        {
            var cuenta = cuentas.GetValueOrDefault(a.ClavePrimaria) ?? $"Cuenta N.º {a.ClavePrimaria}";
            foreach (var (tipo, detalle) in Vitalis.Infrastructure.Services.ClasificadorSeguridad.Clasificar(a.Accion, a.ValoresAnteriores, a.ValoresNuevos))
            {
                r.Eventos.Add(new EventoSeguridadDto
                {
                    Fecha = a.Fecha, Tipo = tipo, Cuenta = cuenta, Detalle = detalle,
                    Autor = tipo is "Ingreso" or "IntentoFallido" or "Bloqueo" ? null : a.UsuarioEmail
                });
            }
        }
        r.Ingresos = r.Eventos.Count(e => e.Tipo == "Ingreso");
        r.IntentosFallidos = r.Eventos.Count(e => e.Tipo == "IntentoFallido");
        r.CuentasBloqueadas = r.Eventos.Count(e => e.Tipo == "Bloqueo");
        r.CambiosDeContrasena = r.Eventos.Count(e => e.Tipo == "CambioDeContrasena");
        r.Desactivaciones = r.Eventos.Count(e => e.Tipo == "Desactivacion");
        r.Reactivaciones = r.Eventos.Count(e => e.Tipo == "Reactivacion");
        r.CambiosDeRol = r.Eventos.Count(e => e.Tipo == "CambioDeRol");
        r.Eventos = r.Eventos.Take(300).ToList();
        return Ok(r);
    }

    // ── Sobre qué paciente (H-29) ─────────────────────────────────────────
    // El registro guarda tabla + clave, no el paciente. Para responder "quién
    // tocó o miró los datos de este paciente" se resuelve por tabla. Las
    // lecturas de historia clínica (CONSULTAR) guardan como clave el id del
    // PACIENTE, no el de una consulta.

    private const string Lectura = "CONSULTAR";

    private async Task<IQueryable<Vitalis.Domain.Entities.Auditoria>> FiltrarPorPacienteAsync(
        IQueryable<Vitalis.Domain.Entities.Auditoria> query, int pacienteId)
    {
        var clave = pacienteId.ToString();
        var turnos = await _context.Turnos.Where(t => t.PacienteId == pacienteId).Select(t => t.Id.ToString()).ToListAsync();
        var consultas = await _context.ConsultasMedicas.Where(c => c.PacienteId == pacienteId).Select(c => c.Id.ToString()).ToListAsync();
        var recetas = await _context.Prescripciones.Where(r => r.PacienteId == pacienteId).Select(r => r.Id.ToString()).ToListAsync();
        var facturas = await _context.Facturas.Where(f => f.PacienteId == pacienteId).Select(f => f.Id.ToString()).ToListAsync();
        var alergias = await _context.Alergias.Where(a => a.PacienteId == pacienteId).Select(a => a.Id.ToString()).ToListAsync();
        var antecedentes = await _context.AntecedentesClinicos.Where(a => a.PacienteId == pacienteId).Select(a => a.Id.ToString()).ToListAsync();

        // Las lecturas (CONSULTAR) de consultas, recetas, alergias y antecedentes
        // guardan como clave el id del PACIENTE; el resto, el id del registro.
        return query.Where(a =>
            (a.Accion == Lectura && a.ClavePrimaria == clave) ||
            (a.Tabla == "pacientes" && a.ClavePrimaria == clave) ||
            (a.Tabla == "turnos" && turnos.Contains(a.ClavePrimaria)) ||
            (a.Accion != Lectura && a.Tabla == "consultas_medicas" && consultas.Contains(a.ClavePrimaria)) ||
            (a.Accion != Lectura && a.Tabla == "prescripciones" && recetas.Contains(a.ClavePrimaria)) ||
            (a.Tabla == "facturas" && facturas.Contains(a.ClavePrimaria)) ||
            (a.Accion != Lectura && a.Tabla == "alergias" && alergias.Contains(a.ClavePrimaria)) ||
            (a.Accion != Lectura && a.Tabla == "antecedentes_clinicos" && antecedentes.Contains(a.ClavePrimaria)));
    }

    /// <summary>Completa paciente (id y nombre) en los registros donde se puede
    /// saber. Una consulta por tabla, no una por registro.</summary>
    private async Task CompletarPacientesAsync(List<AuditoriaDto> items)
    {
        static List<int> Ids(IEnumerable<AuditoriaDto> xs) =>
            xs.Select(x => int.TryParse(x.ClavePrimaria, out var n) ? n : (int?)null).Where(n => n.HasValue).Select(n => n!.Value).Distinct().ToList();

        var paciente = new Dictionary<AuditoriaDto, int>();
        void Asignar(IEnumerable<AuditoriaDto> xs, Dictionary<int, int> mapa)
        {
            foreach (var x in xs)
                if (int.TryParse(x.ClavePrimaria, out var id) && mapa.TryGetValue(id, out var p)) paciente[x] = p;
        }

        var porTabla = items.GroupBy(i => i.Accion == Lectura ? "lectura" : i.Tabla).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var (tabla, xs) in porTabla)
        {
            var ids = Ids(xs);
            if (ids.Count == 0) continue;
            Dictionary<int, int>? mapa = tabla switch
            {
                "lectura" or "pacientes" => ids.ToDictionary(i => i, i => i),
                "turnos" => await _context.Turnos.Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.PacienteId),
                "consultas_medicas" => await _context.ConsultasMedicas.Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.PacienteId),
                "prescripciones" => await _context.Prescripciones.Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.PacienteId),
                "facturas" => await _context.Facturas.Where(f => ids.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.PacienteId),
                // Los renglones y los pagos llevan al paciente por su factura (06/12).
                // Se proyecta en la consulta: el selector de ToDictionaryAsync corre en
                // memoria, donde la navegación no está cargada (daba un 500, 06/12).
                "factura_detalles" => await _context.FacturaDetalles.Where(d => ids.Contains(d.Id))
                    .Select(d => new { d.Id, d.Factura.PacienteId }).ToDictionaryAsync(x => x.Id, x => x.PacienteId),
                "pagos" => await _context.Pagos.Where(pg => ids.Contains(pg.Id))
                    .Select(pg => new { pg.Id, pg.Factura.PacienteId }).ToDictionaryAsync(x => x.Id, x => x.PacienteId),
                "prescripcion_detalles" => await _context.PrescripcionDetalles.Where(d => ids.Contains(d.Id))
                    .Select(d => new { d.Id, d.Prescripcion.PacienteId }).ToDictionaryAsync(x => x.Id, x => x.PacienteId),
                "alergias" => await _context.Alergias.Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.PacienteId),
                "antecedentes_clinicos" => await _context.AntecedentesClinicos.Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.PacienteId),
                _ => null
            };
            if (mapa != null) Asignar(xs, mapa);
        }

        var pacienteIds = paciente.Values.Distinct().ToList();
        if (pacienteIds.Count == 0) return;
        var nombres = await _context.Pacientes.Where(p => pacienteIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Apellido + ", " + p.Nombre);
        foreach (var (item, pid) in paciente)
        {
            // Si el paciente ya no existe (baja), se informa el id igual.
            item.PacienteId = pid;
            item.PacienteNombre = nombres.GetValueOrDefault(pid);
        }
    }
}
