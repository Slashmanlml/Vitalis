using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vitalis.Application.DTOs.Turnos;
using Vitalis.Application.Interfaces;
using Vitalis.Domain.Constants;

namespace Vitalis.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = Roles.Administrador + "," + Roles.Recepcionista + "," + Roles.Medico)]
public class TurnosController : ControllerBase
{
    private readonly ITurnoService _turnoService;

    public TurnosController(ITurnoService turnoService)
    {
        _turnoService = turnoService;
    }

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var turnos = await _turnoService.ObtenerTodosAsync();
        return Ok(turnos);
    }

    /// <summary>Turnos de hoy, con el filtro por rol de la agenda (sala de espera).</summary>
    [HttpGet("hoy")]
    public async Task<IActionResult> Hoy() => Ok(await _turnoService.ObtenerDeHoyAsync());

    /// <summary>
    /// Pantalla pública de la sala (la tele): solo hoy, solo en espera o en
    /// consulta, con el nombre ya reducido en el servidor (H-47). La abre
    /// recepción o administración en la computadora conectada a la tele.
    /// </summary>
    [HttpGet("pantalla-sala")]
    [Authorize(Roles = Roles.Administrador + "," + Roles.Recepcionista)]
    public async Task<IActionResult> PantallaSala() => Ok(await _turnoService.ObtenerParaPantallaSalaAsync());

    /// <summary>
    /// Horarios de un día para un profesional: libres, ocupados, bloqueados o ya
    /// pasados. Con pacienteId marca además los horarios en que ese paciente ya
    /// tiene otro turno; con excluirTurnoId (al reprogramar) el propio turno no
    /// cuenta como ocupado.
    /// </summary>
    [HttpGet("disponibilidad")]
    public async Task<IActionResult> Disponibilidad(
        [FromQuery] int profesionalId, [FromQuery] DateOnly fecha,
        [FromQuery] int? pacienteId, [FromQuery] int? excluirTurnoId)
    {
        var disponibilidad = await _turnoService.ObtenerDisponibilidadAsync(profesionalId, fecha, pacienteId, excluirTurnoId);
        return Ok(disponibilidad);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var turno = await _turnoService.ObtenerPorIdAsync(id);
        if (turno == null) return NotFound();
        return Ok(turno);
    }

    [HttpPost]
    public async Task<IActionResult> Post([FromBody] CrearTurnoDto dto)
    {
        var turno = await _turnoService.CrearAsync(dto);
        return CreatedAtAction(nameof(GetById), new { id = turno.Id }, turno);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Put(int id, [FromBody] EditarTurnoDto dto)
    {
        var turno = await _turnoService.EditarAsync(id, dto);
        if (turno == null) return NotFound();
        return Ok(turno);
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        var eliminado = await _turnoService.EliminarAsync(id);
        if (!eliminado) return NotFound();
        return NoContent();
    }
}
