namespace Vitalis.Application.DTOs.Emails;

/// <summary>Un correo del historial, como lo ve la pantalla Notificaciones.</summary>
public class EmailLogDto
{
    public int Id { get; set; }
    public string Destinatario { get; set; } = string.Empty;

    /// <summary>Casilla de la que salió. Null en registros anteriores a la
    /// sectorización de correos.</summary>
    public string? Remitente { get; set; }

    /// <summary>Sector al que pertenece (Sistema, Recepcion, Medicos).</summary>
    public string Sector { get; set; } = string.Empty;

    public string Asunto { get; set; } = string.Empty;

    /// <summary>HTML del correo. Solo viene al pedir UN correo: la lista lo
    /// omite, porque con meses de historial pesaba varios megas.</summary>
    public string? Cuerpo { get; set; }
    public DateTime FechaEnvio { get; set; }
    public string Origen { get; set; } = string.Empty;
    public string Evento { get; set; } = string.Empty;
    public int? TurnoId { get; set; }
    public string Estado { get; set; } = string.Empty;
    public string? MensajeError { get; set; }
}

/// <summary>
/// Qué parte del historial se pide. <see cref="Sector"/> y
/// <see cref="SoloDelProfesionalId"/> NO los elige el usuario: los pone el
/// controlador según el rol del token, para que cada sector vea solo lo suyo.
/// </summary>
public class FiltroHistorialCorreos
{
    public string? Origen { get; set; }
    public string? Evento { get; set; }
    public string? Estado { get; set; }

    /// <summary>Solo los correos de este sector. Null = todos (Administrador).</summary>
    public string? Sector { get; set; }

    /// <summary>Solo los correos de turnos de este profesional. Lo usa el
    /// médico: ve los avisos de sus pacientes, no los de otros médicos.</summary>
    public int? SoloDelProfesionalId { get; set; }

    /// <summary>Un correo puntual (detalle). Se le aplican igual las
    /// restricciones del rol: pedir un id ajeno devuelve "no encontrado".</summary>
    public int? Id { get; set; }

    /// <summary>Incluir el HTML del correo (solo para el detalle).</summary>
    public bool IncluirCuerpo { get; set; }
}
