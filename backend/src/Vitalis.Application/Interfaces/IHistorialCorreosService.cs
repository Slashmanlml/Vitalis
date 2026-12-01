using Vitalis.Application.DTOs.Emails;

namespace Vitalis.Application.Interfaces;

/// <summary>
/// Consulta del historial de correos (pantalla Notificaciones). Separado de
/// IEmailService, que envía: leer el historial no necesita saber mandar mails.
/// </summary>
public interface IHistorialCorreosService
{
    Task<IReadOnlyList<EmailLogDto>> ObtenerAsync(FiltroHistorialCorreos filtro, CancellationToken ct = default);
}
