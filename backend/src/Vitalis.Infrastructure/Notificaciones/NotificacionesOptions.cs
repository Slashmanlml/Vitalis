using Vitalis.Domain.Constants;

namespace Vitalis.Infrastructure.Notificaciones;

public class NotificacionesOptions
{
    public const string SectionName = "Notificaciones";

    public bool Habilitado { get; set; } = true;
    public string Host { get; set; } = "smtp-relay.brevo.com";
    public int Puerto { get; set; } = 587;
    public string Usuario { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string RemitenteNombre { get; set; } = "Vitalis";
    public string RemitenteEmail { get; set; } = "no-responder@vitalis.local";
    public bool ModoPrueba { get; set; } = false;
    public string RedirigirTodoA { get; set; } = string.Empty;

    /// <summary>
    /// Dominios (separados por coma) cuyos correos se redirigen a
    /// <see cref="RedirigirTodoA"/>. Vacío = se redirige todo. Ejemplo para la
    /// demo: "email.com,vitalis.local" — los pacientes y usuarios de prueba
    /// nunca le escriben a nadie real, y quien se registra con su propio
    /// correo recibe el mail en su casilla.
    /// </summary>
    public string RedirigirSoloDominios { get; set; } = string.Empty;
    public int HorasAntesDelRecordatorio { get; set; } = 24;
    public int MinutosEntreBarridos { get; set; } = 30;

    /// <summary>
    /// La casilla de cada sector (ver <see cref="SectorCorreo"/>). Los avisos
    /// de turnos salen de recepción, los de consultas y recetas de los
    /// médicos: si el paciente responde, le llega a quien corresponde. Un
    /// sector sin casilla configurada usa el remitente general
    /// (<see cref="RemitenteEmail"/>), así que nada se rompe mientras no se
    /// configuren. En appsettings o user-secrets:
    /// Notificaciones:Remitentes:Recepcion:Email = recepcion@vitalis-salud.com
    /// </summary>
    public Dictionary<string, RemitenteSector> Remitentes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Nombre y casilla de los que sale un correo del sector dado.</summary>
    public (string Nombre, string Email) RemitenteDe(string sector)
    {
        if (Remitentes.TryGetValue(sector, out var propio) && !string.IsNullOrWhiteSpace(propio.Email))
        {
            var nombre = string.IsNullOrWhiteSpace(propio.Nombre) ? RemitenteNombre : propio.Nombre;
            return (nombre, propio.Email.Trim());
        }
        return (RemitenteNombre, RemitenteEmail);
    }
}

public class RemitenteSector
{
    public string Email { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
}
