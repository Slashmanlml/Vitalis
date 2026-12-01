using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vitalis.Application.DTOs.Emails;
using Vitalis.Application.Interfaces;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Domain.Exceptions;
using Vitalis.Infrastructure.Configuracion;
using Vitalis.Infrastructure.Data;
using Vitalis.Infrastructure.Notificaciones;

namespace Vitalis.Infrastructure.Services;

public class EmailService : IEmailService
{
    private readonly VitalisDbContext _context;
    private readonly IClienteSmtp _smtpClient;
    private readonly NotificacionesOptions _options;
    private readonly ILogger<EmailService> _logger;
    private readonly string _urlPortal;

    public EmailService(
        VitalisDbContext context,
        IClienteSmtp smtpClient,
        IOptions<NotificacionesOptions> options,
        ILogger<EmailService> logger,
        IOptions<SeguridadOptions>? seguridad = null)
    {
        _context = context;
        _smtpClient = smtpClient;
        _options = options.Value;
        _logger = logger;
        var urlFrontend = seguridad?.Value.UrlFrontend ?? new SeguridadOptions().UrlFrontend;
        _urlPortal = $"{urlFrontend.TrimEnd('/')}/portal";
    }

    public async Task<bool> NotificarAsync(NotificacionRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Destinatario))
        {
            _logger.LogWarning("Se intentó enviar una notificación sin destinatario válido. Evento: {Evento}", request.Evento);
            return false;
        }

        // Las plantillas que mandan al paciente a ver algo en el portal (sus
        // indicaciones, su receta) necesitan la dirección del portal.
        var datos = new Dictionary<string, string>(request.Datos);
        datos.TryAdd("UrlPortal", _urlPortal);

        var (asunto, cuerpo) = PlantillasEmail.Generar(request.Evento, datos);

        // Cada sector escribe desde su casilla: turnos desde recepción,
        // consultas y recetas desde los médicos, la cuenta desde no-responder.
        var (remitenteNombre, remitenteEmail) = _options.RemitenteDe(SectorCorreo.DelEvento(request.Evento));

        var log = new EmailLog
        {
            Destinatario = request.Destinatario,
            Remitente = remitenteEmail,
            Asunto = asunto,
            Cuerpo = cuerpo,
            FechaEnvio = DateTime.UtcNow,
            Origen = OrigenNotificacion.Sistema,
            Evento = string.IsNullOrWhiteSpace(request.Evento) ? EventoNotificacion.Personalizado : request.Evento,
            TurnoId = request.TurnoId
        };

        if (!_options.Habilitado)
        {
            log.Estado = EstadoNotificacion.Simulado;
            log.MensajeError = "El módulo de notificaciones se encuentra deshabilitado por configuración.";
            _context.EmailLogs.Add(log);
            await _context.SaveChangesAsync();
            return true;
        }

        if (_options.ModoPrueba)
        {
            log.Estado = EstadoNotificacion.Simulado;
            _context.EmailLogs.Add(log);
            await _context.SaveChangesAsync();
            _logger.LogInformation("[MODO PRUEBA] Correo simulado para {Destinatario}. Evento: {Evento}", request.Destinatario, request.Evento);
            return true;
        }

        // Envío Real SMTP
        try
        {
            var (destinatarioReal, redirigido) = ResolverDestinatario(_options, request.Destinatario);

            string asuntoEnvio = redirigido
                ? $"[Para: {request.Destinatario}] {asunto}"
                : asunto;

            await _smtpClient.EnviarAsync(
                remitenteNombre,
                remitenteEmail,
                destinatarioReal,
                asuntoEnvio,
                cuerpo
            );

            log.Estado = EstadoNotificacion.Enviado;
            log.Cuerpo = OcultarDatosSensibles(cuerpo, request);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Fallo al enviar notificación por SMTP a {Destinatario}. Evento: {Evento}", request.Destinatario, request.Evento);
            log.Estado = EstadoNotificacion.Fallido;
            log.MensajeError = ex.Message.Length > 1000 ? ex.Message.Substring(0, 1000) : ex.Message;
        }

        _context.EmailLogs.Add(log);
        await _context.SaveChangesAsync();

        return log.Estado == EstadoNotificacion.Enviado;
    }

    /// <summary>
    /// A quién se manda de verdad un correo. Sin <c>RedirigirTodoA</c>, al
    /// destinatario. Con él y sin <c>RedirigirSoloDominios</c>, todo va a esa
    /// casilla. Con ambos, solo se redirigen los dominios de la lista (los de
    /// los datos de prueba) y el resto llega a su dueño.
    /// </summary>
    public static (string Destino, bool Redirigido) ResolverDestinatario(NotificacionesOptions opciones, string destinatario)
    {
        if (string.IsNullOrWhiteSpace(opciones.RedirigirTodoA))
            return (destinatario, false);

        var dominios = opciones.RedirigirSoloDominios
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(d => d.TrimStart('@').ToLowerInvariant())
            .ToList();

        if (dominios.Count == 0)
            return (opciones.RedirigirTodoA, true);

        var arroba = destinatario.LastIndexOf('@');
        var dominio = arroba >= 0 ? destinatario[(arroba + 1)..].Trim().ToLowerInvariant() : string.Empty;

        // Un destinatario sin dominio reconocible se redirige: ante la duda,
        // no se le escribe a nadie de afuera.
        return dominio.Length == 0 || dominios.Contains(dominio)
            ? (opciones.RedirigirTodoA, true)
            : (destinatario, false);
    }

    /// <summary>
    /// Saca del cuerpo que se GUARDA en el historial los valores marcados como
    /// sensibles (ej.: el enlace de confirmación, que lleva un token). El
    /// correo que recibe la persona no se modifica.
    ///
    /// Solo se aplica a los correos enviados de verdad. En modo prueba el
    /// correo no sale a ningún lado y el historial es la única forma de ver el
    /// enlace durante una demostración; ahí se deja tal cual.
    /// </summary>
    public static string OcultarDatosSensibles(string cuerpo, NotificacionRequest request)
    {
        foreach (var clave in request.DatosSensibles)
        {
            if (request.Datos.TryGetValue(clave, out var valor) && !string.IsNullOrEmpty(valor))
            {
                cuerpo = cuerpo
                    .Replace(System.Net.WebUtility.HtmlEncode(valor), "[enlace oculto por seguridad]")
                    .Replace(valor, "[enlace oculto por seguridad]");
            }
        }
        return cuerpo;
    }

    public async Task<IEnumerable<EmailLog>> GetEmailLogsAsync(string? origen = null, string? evento = null, string? estado = null)
    {
        var query = _context.EmailLogs
            .Include(e => e.Turno)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(origen))
        {
            query = query.Where(e => e.Origen == origen);
        }

        if (!string.IsNullOrWhiteSpace(evento))
        {
            query = query.Where(e => e.Evento == evento);
        }

        if (!string.IsNullOrWhiteSpace(estado))
        {
            query = query.Where(e => e.Estado == estado);
        }

        return await query
            .OrderByDescending(e => e.FechaEnvio)
            .ToListAsync();
    }

    public async Task<EmailLog> SimularEnvioAsync(string to, string tipoNotificacion, string? asuntoPersonalizado = null, string? cuerpoPersonalizado = null)
    {
        var datos = new Dictionary<string, string>
        {
            ["PacienteNombre"] = "Paciente de Prueba",
            ["ProfesionalNombre"] = "Dr. Alejandro Gómez",
            ["FechaHora"] = DateTime.Now.AddDays(1).ToString("dd/MM/yyyy HH:mm"),
            ["Especialidad"] = "Medicina General",
            ["HorasRestantes"] = "24",
            ["UrlPortal"] = _urlPortal,
            ["Asunto"] = asuntoPersonalizado ?? "Notificación de Prueba Simulada",
            ["Cuerpo"] = cuerpoPersonalizado ?? "Este es un correo emitido manualmente con fines de demostración y prueba de plantillas."
        };

        var (asunto, cuerpo) = PlantillasEmail.Generar(tipoNotificacion, datos);

        if (!string.IsNullOrWhiteSpace(asuntoPersonalizado)) asunto = asuntoPersonalizado;
        if (!string.IsNullOrWhiteSpace(cuerpoPersonalizado)) cuerpo = cuerpoPersonalizado;

        var log = new EmailLog
        {
            Destinatario = to,
            Remitente = _options.RemitenteDe(SectorCorreo.DelEvento(tipoNotificacion)).Email,
            Asunto = asunto,
            Cuerpo = cuerpo,
            FechaEnvio = DateTime.UtcNow,
            Origen = OrigenNotificacion.Simulado,
            Evento = string.IsNullOrWhiteSpace(tipoNotificacion) ? EventoNotificacion.Personalizado : tipoNotificacion,
            Estado = EstadoNotificacion.Simulado
        };

        _context.EmailLogs.Add(log);
        await _context.SaveChangesAsync();

        _logger.LogInformation("[SIMULACIÓN MANUAL] Registrada notificación para {Destinatario}. Evento: {Evento}", to, tipoNotificacion);
        return log;
    }

    public async Task<bool> EliminarLogAsync(int id)
    {
        var log = await _context.EmailLogs.FindAsync(id);
        if (log == null) return false;

        if (log.Origen == OrigenNotificacion.Sistema)
        {
            throw new ConflictException("No se pueden eliminar notificaciones emitidas por el sistema.");
        }

        _context.EmailLogs.Remove(log);
        await _context.SaveChangesAsync();
        return true;
    }
}
