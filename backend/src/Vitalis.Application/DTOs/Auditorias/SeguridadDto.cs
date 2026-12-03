namespace Vitalis.Application.DTOs.Auditorias;

/// <summary>
/// Auditoría de seguridad de las cuentas (03/12): qué pasó con los accesos en
/// un período. Sale del mismo registro de auditoría (cada cambio en la tabla de
/// usuarios queda con su antes y después), clasificado por tipo de evento.
/// </summary>
public class ResumenSeguridadDto
{
    public DateTime Desde { get; set; }
    public DateTime Hasta { get; set; }
    public int Ingresos { get; set; }
    public int IntentosFallidos { get; set; }
    public int CuentasBloqueadas { get; set; }
    public int CambiosDeContrasena { get; set; }
    public int Desactivaciones { get; set; }
    public int Reactivaciones { get; set; }
    public int CambiosDeRol { get; set; }
    public List<EventoSeguridadDto> Eventos { get; set; } = new();
}

public class EventoSeguridadDto
{
    public DateTime Fecha { get; set; }
    /// <summary>Ingreso, IntentoFallido, Bloqueo, CambioDeContrasena, Desactivacion, Reactivacion, CambioDeRol, AltaDeCuenta.</summary>
    public string Tipo { get; set; } = string.Empty;
    /// <summary>Cuenta afectada.</summary>
    public string Cuenta { get; set; } = string.Empty;
    /// <summary>Quién hizo el cambio (para un ingreso o un intento fallido, la misma cuenta o "sin sesión").</summary>
    public string? Autor { get; set; }
    public string? Detalle { get; set; }
}
