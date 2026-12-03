namespace Vitalis.Application.DTOs.Turnos;

/// <summary>
/// Una fila de la pantalla pública de la sala de espera (H-47). Lleva solo lo
/// que se ve en la tele: el primer nombre y la inicial del apellido, el
/// profesional, la hora y el estado. Ni el apellido completo, ni el DNI, ni la
/// obra social salen del servidor: lo que no se envía no se puede filtrar
/// (Ley 25.326, art. 4: los datos tratados deben ser los adecuados y no
/// excesivos para la finalidad).
/// </summary>
public class LlamadoSalaDto
{
    /// <summary>Identificador del turno, para detectar cuándo cambia de estado.</summary>
    public int TurnoId { get; set; }
    public string Paciente { get; set; } = string.Empty;
    public string Profesional { get; set; } = string.Empty;
    public DateTime FechaHora { get; set; }
    public string Estado { get; set; } = string.Empty;

    /// <summary>"Felipe Kowalski" → "Felipe K."; "María José Pérez Gil" → "María G.".</summary>
    public static string NombrePublico(string? nombre, string? apellido)
    {
        var primero = (nombre ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        var ultimoApellido = (apellido ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        if (string.IsNullOrEmpty(primero)) return "Paciente";
        return string.IsNullOrEmpty(ultimoApellido) ? primero : $"{primero} {char.ToUpperInvariant(ultimoApellido[0])}.";
    }
}
