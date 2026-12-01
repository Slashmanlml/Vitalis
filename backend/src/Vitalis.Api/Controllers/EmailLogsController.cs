using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vitalis.Application.DTOs.Emails;
using Vitalis.Application.Interfaces;
using Vitalis.Domain.Constants;

namespace Vitalis.Api.Controllers;

/// <summary>
/// Historial de correos (pantalla Notificaciones), sectorizado por rol:
///   - Administrador: todos los correos.
///   - Recepcionista: los de turnos (sector Recepción).
///   - Médico: los de consultas y recetas (sector Médicos), y solo de SUS
///     pacientes.
///   - Facturación y Paciente: sin acceso.
/// El sector se decide con el rol del token, nunca con un parámetro del
/// pedido: si no, cualquiera podría pedir los correos de otro sector.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = Roles.Administrador + "," + Roles.Recepcionista + "," + Roles.Medico)]
public class EmailLogsController : ControllerBase
{
    private readonly IEmailService _emailService;
    private readonly IHistorialCorreosService _historial;
    private readonly IUsuarioActual _usuarioActual;

    public EmailLogsController(IEmailService emailService, IHistorialCorreosService historial, IUsuarioActual usuarioActual)
    {
        _emailService = emailService;
        _historial = historial;
        _usuarioActual = usuarioActual;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<EmailLogDto>>> Get(
        [FromQuery] string? origen = null,
        [FromQuery] string? evento = null,
        [FromQuery] string? estado = null,
        [FromQuery] string? sector = null,
        CancellationToken ct = default)
    {
        var filtro = new FiltroHistorialCorreos { Origen = origen, Evento = evento, Estado = estado };
        var resultado = await AplicarRestriccionesDelRolAsync(filtro, sector, ct);
        if (resultado is not null) return resultado;

        return Ok(await _historial.ObtenerAsync(filtro, ct));
    }

    /// <summary>
    /// Un correo con su contenido. Pasa por las mismas restricciones que la
    /// lista: pedir el id de un correo de otro sector (o del paciente de otro
    /// médico) responde 404, como si no existiera.
    /// </summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<EmailLogDto>> GetPorId(int id, CancellationToken ct = default)
    {
        var filtro = new FiltroHistorialCorreos { Id = id, IncluirCuerpo = true };
        var resultado = await AplicarRestriccionesDelRolAsync(filtro, null, ct);
        if (resultado is not null) return resultado;

        var correo = (await _historial.ObtenerAsync(filtro, ct)).FirstOrDefault();
        return correo is null ? NotFound() : Ok(correo);
    }

    /// <summary>
    /// Completa el filtro con lo que impone el rol del token. Devuelve una
    /// respuesta cuando el pedido termina ahí (sin acceso o sin pacientes).
    /// </summary>
    private async Task<ActionResult?> AplicarRestriccionesDelRolAsync(
        FiltroHistorialCorreos filtro, string? sectorPedido, CancellationToken ct)
    {
        if (User.IsInRole(Roles.Administrador))
        {
            // El Administrador puede acotar por sector si quiere; no es un permiso.
            filtro.Sector = string.IsNullOrWhiteSpace(sectorPedido) ? null : sectorPedido;
            return null;
        }

        // Recepcionista o Médico: su sector, diga lo que diga el pedido.
        filtro.Sector = SectorCorreo.QueVeElRol(_usuarioActual.Rol ?? string.Empty);
        if (filtro.Sector == null)
            return Forbid();

        if (User.IsInRole(Roles.Medico))
        {
            var profesionalId = await _usuarioActual.ObtenerProfesionalIdAsync(ct);
            // Un médico sin ficha de profesional no tiene pacientes propios.
            if (profesionalId == null)
                return filtro.Id is null ? Ok(Array.Empty<EmailLogDto>()) : NotFound();
            filtro.SoloDelProfesionalId = profesionalId;
        }
        return null;
    }

    /// <summary>Registra un correo de prueba sin enviarlo. Solo Administrador.</summary>
    [HttpPost("simular")]
    [Authorize(Roles = Roles.Administrador)]
    public async Task<IActionResult> Simular([FromBody] SimularEmailDto dto)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var log = await _emailService.SimularEnvioAsync(
            dto.Destinatario,
            dto.TipoNotificacion,
            dto.Asunto,
            dto.Cuerpo
        );

        return Ok(log);
    }

    /// <summary>Borra un correo simulado (los del sistema no se borran). Solo Administrador.</summary>
    [HttpDelete("{id}")]
    [Authorize(Roles = Roles.Administrador)]
    public async Task<IActionResult> Delete(int id)
    {
        var result = await _emailService.EliminarLogAsync(id);
        if (!result) return NotFound();
        return NoContent();
    }
}
