using System.Net;
using Vitalis.Domain.Constants;

namespace Vitalis.Infrastructure.Notificaciones;

public static class PlantillasEmail
{
    public static (string Asunto, string CuerpoHtml) Generar(string evento, Dictionary<string, string> datos)
    {
        string pacNombre = ObtenerDato(datos, "PacienteNombre", "paciente");
        string profNombre = ObtenerDato(datos, "ProfesionalNombre", "tu profesional");
        string fechaHora = ObtenerDato(datos, "FechaHora", "");
        // Para el asunto: ": 14/12 09:30" si hay fecha; nada si no la hay.
        string cuando = string.IsNullOrWhiteSpace(fechaHora) ? "" : $": {fechaHora}";
        string especialidad = ObtenerDato(datos, "Especialidad", "");

        switch (evento)
        {
            // Turnos: textos sobrios, en voseo como el resto del sistema, con
            // los datos que el paciente necesita para actuar (día, hora,
            // profesional) y sin datos que Vitalis no registra (por ejemplo,
            // la dirección del consultorio: no se inventa).
            case EventoNotificacion.TurnoCreado:
            {
                string asunto = $"Turno solicitado{cuando} - Vitalis";
                string cuerpo = FormatearContenedor(
                    "Turno solicitado",
                    "#0f766e",
                    $@"<p>Hola <strong>{WebUtility.HtmlEncode(pacNombre)}</strong>,</p>
                    <p>Registramos tu turno. El consultorio te va a avisar cuando quede confirmado.</p>
                    {DatosDelTurno(profNombre, especialidad, fechaHora)}
                    <p style='font-size: 13px; color: #475569;'>Si no podés asistir, avisale a recepción respondiendo este correo, así el horario queda para otra persona.</p>"
                );
                return (asunto, cuerpo);
            }

            case EventoNotificacion.TurnoReprogramado:
            {
                string fechaAnterior = ObtenerDato(datos, "FechaAnterior", "");
                string asunto = $"Tu turno cambió de horario{cuando} - Vitalis";
                string bloqueAnterior = string.IsNullOrWhiteSpace(fechaAnterior)
                    ? ""
                    : $@"<p style='color:#64748b;'>Horario anterior: <s>{WebUtility.HtmlEncode(fechaAnterior)}</s></p>";
                string cuerpo = FormatearContenedor(
                    "Turno reprogramado",
                    "#b45309",
                    $@"<p>Hola <strong>{WebUtility.HtmlEncode(pacNombre)}</strong>,</p>
                    <p>Tu turno pasó a un nuevo horario.</p>
                    {bloqueAnterior}
                    {DatosDelTurno(profNombre, especialidad, fechaHora)}
                    <p style='font-size: 13px; color: #475569;'>Si el nuevo horario no te sirve, comunicate con recepción.</p>"
                );
                return (asunto, cuerpo);
            }

            case EventoNotificacion.TurnoConfirmado:
            {
                string asunto = $"Turno confirmado{cuando} - Vitalis";
                string cuerpo = FormatearContenedor(
                    "Turno confirmado",
                    "#0f766e",
                    $@"<p>Hola <strong>{WebUtility.HtmlEncode(pacNombre)}</strong>,</p>
                    <p>Tu turno quedó confirmado.</p>
                    {DatosDelTurno(profNombre, especialidad, fechaHora)}
                    <p style='font-size: 13px; color: #475569;'>Te pedimos llegar unos minutos antes, con tu DNI y la credencial de tu cobertura.</p>"
                );
                return (asunto, cuerpo);
            }

            case EventoNotificacion.RecordatorioTurno:
            {
                string asunto = $"Recordatorio de tu turno{cuando} - Vitalis";
                string cuerpo = FormatearContenedor(
                    "Recordatorio de turno",
                    "#0f766e",
                    $@"<p>Hola <strong>{WebUtility.HtmlEncode(pacNombre)}</strong>,</p>
                    <p>Te recordamos tu próximo turno.</p>
                    {DatosDelTurno(profNombre, especialidad, fechaHora)}
                    <p style='font-size: 13px; color: #475569;'>Si no podés asistir, avisale a recepción respondiendo este correo.</p>"
                );
                return (asunto, cuerpo);
            }

            case EventoNotificacion.TurnoCancelado:
            {
                string motivo = ObtenerDato(datos, "Motivo", "");
                string motivoHtml = string.IsNullOrWhiteSpace(motivo) ? "" : $"<p>Motivo: {WebUtility.HtmlEncode(motivo)}</p>";
                string asunto = $"Turno cancelado{cuando} - Vitalis";
                string cuerpo = FormatearContenedor(
                    "Turno cancelado",
                    "#9f1239",
                    $@"<p>Hola <strong>{WebUtility.HtmlEncode(pacNombre)}</strong>,</p>
                    <p>Se canceló el siguiente turno:</p>
                    {DatosDelTurno(profNombre, especialidad, fechaHora)}
                    {motivoHtml}
                    <p style='font-size: 13px; color: #475569;'>Podés pedir otro turno desde el portal de pacientes o comunicándote con recepción.</p>"
                );
                return (asunto, cuerpo);
            }

            // Consultas y recetas: el correo AVISA, no muestra. Las indicaciones
            // y los medicamentos son datos de salud (Ley 26.529 y Ley 25.326):
            // un correo se reenvía, queda abierto en una compu compartida o lo
            // lee otra persona en el celular. El contenido se ve en el portal,
            // después de iniciar sesión.
            case EventoNotificacion.ResumenConsulta:
            {
                string asunto = "Tus indicaciones de la consulta ya están en el portal - Vitalis";
                string cuerpo = FormatearContenedor(
                    "Tu consulta quedó registrada",
                    "#0f766e",
                    $@"<p>Hola <strong>{WebUtility.HtmlEncode(pacNombre)}</strong>,</p>
                    <p><strong>{WebUtility.HtmlEncode(profNombre)}</strong> registró tu consulta del <strong>{WebUtility.HtmlEncode(fechaHora)}</strong> y te dejó indicaciones.</p>
                    {BotonPortal(datos, "Ver mis indicaciones")}
                    <hr style='border:0; border-top:1px solid #e2e8f0; margin: 15px 0;'/>
                    <p style='font-size: 12px; color: #64748b;'>Por tu privacidad, los datos de salud no se envían por correo: los ves solo vos, en el portal, después de iniciar sesión.</p>"
                );
                return (asunto, cuerpo);
            }

            case EventoNotificacion.NuevaPrescripcion:
            {
                string asunto = "Tenés una receta nueva en el portal - Vitalis";
                string cuerpo = FormatearContenedor(
                    "Tenés una receta nueva",
                    "#0f766e",
                    $@"<p>Hola <strong>{WebUtility.HtmlEncode(pacNombre)}</strong>,</p>
                    <p><strong>{WebUtility.HtmlEncode(profNombre)}</strong> te emitió una receta. Los medicamentos, las dosis y las indicaciones están en el portal.</p>
                    {BotonPortal(datos, "Ver mi receta")}
                    <hr style='border:0; border-top:1px solid #e2e8f0; margin: 15px 0;'/>
                    <p style='font-size: 12px; color: #64748b;'>Por tu privacidad, los datos de salud no se envían por correo: los ves solo vos, en el portal, después de iniciar sesión.</p>"
                );
                return (asunto, cuerpo);
            }

            case EventoNotificacion.BienvenidaPaciente:
            {
                string asunto = "Tu cuenta en el portal de pacientes - Vitalis";
                string cuerpo = FormatearContenedor(
                    "Te damos la bienvenida",
                    "#0f766e",
                    $@"<p>Hola <strong>{WebUtility.HtmlEncode(pacNombre)}</strong>,</p>
                    <p>Ya tenés tu cuenta en el portal de pacientes. Desde ahí ves tus turnos, tus indicaciones y tus recetas. Para pedir o cancelar un turno, comunicate con recepción.</p>
                    <p style='font-size: 13px; color: #475569;'>Si no fuiste vos quien creó esta cuenta, avisale a recepción.</p>"
                );
                return (asunto, cuerpo);
            }

            case EventoNotificacion.ConfirmacionEmail:
            {
                string url = ObtenerDato(datos, "UrlConfirmacion", "");
                string horas = ObtenerDato(datos, "HorasValidez", "24");
                string urlHtml = WebUtility.HtmlEncode(url);
                string asunto = "Confirmá tu correo para activar tu cuenta - Vitalis";
                string cuerpo = FormatearContenedor(
                    "Confirmá tu correo electrónico",
                    "#0284c7",
                    $@"<p>Hola <strong>{WebUtility.HtmlEncode(pacNombre)}</strong>,</p>
                    <p>Recibimos un pedido para crear una cuenta en el portal de pacientes de Vitalis con este correo.</p>
                    <p>Para activarla, hacé clic en el botón:</p>
                    <p style='text-align:center; margin: 24px 0;'>
                        <a href='{urlHtml}' style='background:#0284c7; color:#ffffff; padding:12px 22px; border-radius:6px; text-decoration:none; font-weight:700; display:inline-block;'>Confirmar mi correo</a>
                    </p>
                    <p style='font-size: 13px; color: #475569;'>Si el botón no funciona, copiá y pegá este enlace en el navegador:<br/><span style='word-break:break-all;'>{urlHtml}</span></p>
                    <hr style='border:0; border-top:1px solid #e2e8f0; margin: 15px 0;'/>
                    <p style='font-size: 13px; color: #475569;'>El enlace vence en {WebUtility.HtmlEncode(horas)} horas y sirve una sola vez.</p>
                    <p style='font-size: 13px; color: #475569;'><strong>¿No fuiste vos?</strong> Ignorá este mensaje: sin confirmar, la cuenta no se activa y se descarta sola.</p>"
                );
                return (asunto, cuerpo);
            }

            case EventoNotificacion.RecuperarPassword:
            {
                string url = ObtenerDato(datos, "UrlRecuperacion", "");
                string minutos = ObtenerDato(datos, "MinutosValidez", "60");
                string urlHtml = WebUtility.HtmlEncode(url);
                string asunto = "Elegí una contraseña nueva - Vitalis";
                string cuerpo = FormatearContenedor(
                    "Cambiar tu contraseña",
                    "#0b6b66",
                    $@"<p>Hola <strong>{WebUtility.HtmlEncode(pacNombre)}</strong>,</p>
                    <p>Recibimos un pedido para cambiar la contraseña de tu cuenta de Vitalis.</p>
                    <p style='text-align:center; margin: 24px 0;'>
                        <a href='{urlHtml}' style='background:#0b6b66; color:#ffffff; padding:12px 22px; border-radius:6px; text-decoration:none; font-weight:700; display:inline-block;'>Elegir una contraseña nueva</a>
                    </p>
                    <p style='font-size: 13px; color: #475569;'>Si el botón no funciona, copiá y pegá este enlace en el navegador:<br/><span style='word-break:break-all;'>{urlHtml}</span></p>
                    <hr style='border:0; border-top:1px solid #e2e8f0; margin: 15px 0;'/>
                    <p style='font-size: 13px; color: #475569;'>El enlace vence en {WebUtility.HtmlEncode(minutos)} minutos y sirve una sola vez.</p>
                    <p style='font-size: 13px; color: #475569;'><strong>¿No lo pediste vos?</strong> Ignorá este mensaje: tu contraseña actual sigue funcionando.</p>"
                );
                return (asunto, cuerpo);
            }

            case EventoNotificacion.PasswordCambiada:
            {
                string asunto = "Tu contraseña fue cambiada - Vitalis";
                string cuerpo = FormatearContenedor(
                    "Tu contraseña fue cambiada",
                    "#0b6b66",
                    $@"<p>Hola <strong>{WebUtility.HtmlEncode(pacNombre)}</strong>,</p>
                    <p>Te avisamos que la contraseña de tu cuenta de Vitalis se cambió recién.</p>
                    <hr style='border:0; border-top:1px solid #e2e8f0; margin: 15px 0;'/>
                    <p style='font-size: 13px; color: #475569;'><strong>¿No fuiste vos?</strong> Comunicate con el consultorio cuanto antes para bloquear el acceso.</p>"
                );
                return (asunto, cuerpo);
            }

            default:
            {
                string asunto = ObtenerDato(datos, "Asunto", "Aviso del consultorio - Vitalis");
                string contenido = ObtenerDato(datos, "Cuerpo", "");
                string cuerpo = FormatearContenedor(
                    "Aviso del consultorio",
                    "#0f766e",
                    $@"<p>Hola <strong>{WebUtility.HtmlEncode(pacNombre)}</strong>,</p>
                    <p>{WebUtility.HtmlEncode(contenido)}</p>"
                );
                return (asunto, cuerpo);
            }
        }
    }

    /// <summary>Bloque con los datos del turno, igual en todos los avisos de turnos.</summary>
    private static string DatosDelTurno(string profesional, string especialidad, string fechaHora) =>
        $@"<table style='border-collapse:collapse; margin: 16px 0; font-size: 15px;'>
                    <tr><td style='padding:4px 16px 4px 0; color:#64748b;'>Día y hora</td><td style='padding:4px 0;'><strong>{WebUtility.HtmlEncode(fechaHora)}</strong></td></tr>
                    <tr><td style='padding:4px 16px 4px 0; color:#64748b;'>Profesional</td><td style='padding:4px 0;'>{WebUtility.HtmlEncode(profesional)}</td></tr>
                    {(string.IsNullOrWhiteSpace(especialidad) ? "" : $"<tr><td style='padding:4px 16px 4px 0; color:#64748b;'>Especialidad</td><td style='padding:4px 0;'>{WebUtility.HtmlEncode(especialidad)}</td></tr>")}
                </table>";

    /// <summary>Botón al portal del paciente (la dirección la agrega EmailService).</summary>
    private static string BotonPortal(Dictionary<string, string> datos, string texto)
    {
        string url = ObtenerDato(datos, "UrlPortal", "");
        if (string.IsNullOrWhiteSpace(url))
            return "<p>Ingresá al portal de pacientes de Vitalis para verlas.</p>";

        string urlHtml = WebUtility.HtmlEncode(url);
        return $@"<p style='text-align:center; margin: 24px 0;'>
                        <a href='{urlHtml}' style='background:#0f766e; color:#ffffff; padding:12px 22px; border-radius:6px; text-decoration:none; font-weight:700; display:inline-block;'>{WebUtility.HtmlEncode(texto)}</a>
                    </p>";
    }

    private static string ObtenerDato(Dictionary<string, string> datos, string clave, string valorPorDefecto)
    {
        return datos != null && datos.TryGetValue(clave, out var val) && !string.IsNullOrWhiteSpace(val) 
            ? val 
            : valorPorDefecto;
    }

    private static string FormatearContenedor(string titulo, string colorCabecera, string contenidoHtml)
    {
        return $@"<div lang='es' style='font-family: Arial, sans-serif; max-width: 600px; margin: 0 auto; color: #1e293b; background: #f8fafc; border-radius: 8px; overflow: hidden; border: 1px solid #e2e8f0;'>
            <div style='background: {colorCabecera}; color: #ffffff; padding: 20px; text-align: center;'>
                <h2 style='margin: 0; font-size: 20px; font-weight: 700;'>{WebUtility.HtmlEncode(titulo)}</h2>
            </div>
            <div style='padding: 24px; background: #ffffff;'>
                {contenidoHtml}
            </div>
            <div style='background: #f1f5f9; padding: 14px 20px; text-align: center; font-size: 12px; color: #64748b; border-top: 1px solid #e2e8f0;'>
                <strong>Vitalis</strong> · Gestión de consultorio médico<br/>Sistema desarrollado como trabajo final de la carrera de Analista de Sistemas.
            </div>
        </div>";
    }
}
