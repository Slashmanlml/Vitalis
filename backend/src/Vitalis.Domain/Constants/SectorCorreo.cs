namespace Vitalis.Domain.Constants;

/// <summary>
/// A qué sector del consultorio pertenece cada correo que manda Vitalis.
///
/// El sector decide dos cosas:
///   1. De qué casilla sale el correo (y a quién le llega si el paciente
///      responde): los avisos de turnos salen de recepción, los de consultas y
///      recetas salen de los médicos, y los de la cuenta salen de una casilla
///      que no se responde.
///   2. Quién puede ver ese correo en la pantalla Notificaciones: cada rol ve
///      solo los de su sector; el Administrador ve todos.
///
/// Se deriva del evento, que ya se guarda en cada registro: no hace falta
/// guardar el sector aparte, y un evento nuevo cae siempre en algún sector.
/// </summary>
public static class SectorCorreo
{
    /// <summary>Cuenta y seguridad: confirmar el correo, bienvenida, recuperar
    /// la contraseña. Sale de una casilla que no se responde.</summary>
    public const string Sistema = "Sistema";

    /// <summary>Turnos: creado, confirmado, reprogramado, cancelado y
    /// recordatorio. Sale de la casilla de recepción.</summary>
    public const string Recepcion = "Recepcion";

    /// <summary>Atención médica: consultas y recetas. Sale de la casilla de los
    /// médicos.</summary>
    public const string Medicos = "Medicos";

    public static readonly IReadOnlyList<string> Todos = [Sistema, Recepcion, Medicos];

    private static readonly IReadOnlyDictionary<string, string> PorEvento = new Dictionary<string, string>
    {
        [EventoNotificacion.TurnoCreado] = Recepcion,
        [EventoNotificacion.TurnoConfirmado] = Recepcion,
        [EventoNotificacion.TurnoReprogramado] = Recepcion,
        [EventoNotificacion.TurnoCancelado] = Recepcion,
        [EventoNotificacion.RecordatorioTurno] = Recepcion,

        [EventoNotificacion.ResumenConsulta] = Medicos,
        [EventoNotificacion.NuevaPrescripcion] = Medicos,

        [EventoNotificacion.ConfirmacionEmail] = Sistema,
        [EventoNotificacion.BienvenidaPaciente] = Sistema,
        [EventoNotificacion.RecuperarPassword] = Sistema,
        [EventoNotificacion.PasswordCambiada] = Sistema,
        [EventoNotificacion.Personalizado] = Sistema,
    };

    /// <summary>El sector de un evento. Un evento desconocido va a Sistema: así
    /// nunca sale desde la casilla de un sector que no corresponde, y solo lo
    /// ve el Administrador.</summary>
    public static string DelEvento(string? evento) =>
        evento != null && PorEvento.TryGetValue(evento, out var sector) ? sector : Sistema;

    /// <summary>Los eventos que pertenecen a un sector.</summary>
    public static IReadOnlyList<string> EventosDe(string sector) =>
        PorEvento.Where(p => p.Value == sector).Select(p => p.Key).ToList();

    /// <summary>
    /// El sector cuyos correos puede ver un rol en Notificaciones. Null para el
    /// Administrador, que ve todos. Los roles sin sector (Facturación, Paciente)
    /// no tienen acceso: el controlador ni siquiera los deja entrar.
    /// </summary>
    public static string? QueVeElRol(string rol) => rol switch
    {
        Roles.Recepcionista => Recepcion,
        Roles.Medico => Medicos,
        _ => null
    };
}
