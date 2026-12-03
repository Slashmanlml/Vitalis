using System.Text.Json;

namespace Vitalis.Infrastructure.Services;

/// <summary>
/// Traduce un registro de auditoría de la tabla de usuarios a eventos de
/// seguridad legibles. El registro guarda solo los campos que cambiaron
/// (antes y después); de ahí sale qué ocurrió:
///   UltimoAcceso nuevo                → Ingreso
///   IntentosFallidos sube             → IntentoFallido
///   BloqueadoHasta pasa a tener fecha → Bloqueo (por intentos fallidos)
///   PasswordHash cambia               → CambioDeContrasena (el valor se guarda oculto)
///   Activo true→false / false→true    → Desactivacion / Reactivacion
///   RolId cambia                      → CambioDeRol
/// </summary>
public static class ClasificadorSeguridad
{
    public static List<(string Tipo, string? Detalle)> Clasificar(string accion, string? anteriores, string? nuevos)
    {
        var eventos = new List<(string, string?)>();
        if (accion == "CREAR") { eventos.Add(("AltaDeCuenta", null)); return eventos; }
        if (accion != "MODIFICAR") return eventos;

        var antes = Leer(anteriores);
        var despues = Leer(nuevos);

        if (despues.TryGetValue("UltimoAcceso", out var acceso) && acceso.ValueKind == JsonValueKind.String)
            eventos.Add(("Ingreso", null));

        if (despues.TryGetValue("IntentosFallidos", out var intentosNuevos) && intentosNuevos.ValueKind == JsonValueKind.Number)
        {
            var previos = antes.TryGetValue("IntentosFallidos", out var ip) && ip.ValueKind == JsonValueKind.Number ? ip.GetInt32() : 0;
            if (intentosNuevos.GetInt32() > previos)
                eventos.Add(("IntentoFallido", $"Intento N.º {intentosNuevos.GetInt32()}"));
        }

        if (despues.TryGetValue("BloqueadoHasta", out var bloqueo) && bloqueo.ValueKind == JsonValueKind.String)
        {
            // Al bloquear, el contador vuelve a 0: ese intento también fue fallido.
            if (!eventos.Any(e => e.Item1 == "IntentoFallido")) eventos.Add(("IntentoFallido", "Último intento antes del bloqueo"));
            eventos.Add(("Bloqueo", bloqueo.TryGetDateTime(out var hasta) ? $"Hasta {hasta:dd/MM/yyyy HH:mm} UTC" : null));
        }

        if (despues.ContainsKey("PasswordHash"))
            eventos.Add(("CambioDeContrasena", null));

        if (despues.TryGetValue("Activo", out var activo) && (activo.ValueKind is JsonValueKind.True or JsonValueKind.False))
            eventos.Add((activo.GetBoolean() ? "Reactivacion" : "Desactivacion", null));

        if (despues.ContainsKey("RolId"))
            eventos.Add(("CambioDeRol", null));

        return eventos;
    }

    private static Dictionary<string, JsonElement> Leer(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try { return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json) ?? new(); }
        catch (JsonException) { return new(); }
    }
}
