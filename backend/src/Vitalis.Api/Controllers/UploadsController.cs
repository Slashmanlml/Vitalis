using Vitalis.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Vitalis.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = Roles.PersonalClinica)]
public class UploadsController : ControllerBase
{
    private const long TamanioMaximoBytes = 5 * 1024 * 1024; // 5 MB

    private readonly IWebHostEnvironment _env;

    public UploadsController(IWebHostEnvironment env)
    {
        _env = env;
    }

    [HttpPost]
    [RequestSizeLimit(TamanioMaximoBytes)]
    public async Task<IActionResult> SubirImagen(IFormFile? file)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest(new { mensaje = "No se ha enviado ningún archivo." });
        }

        if (file.Length > TamanioMaximoBytes)
        {
            return BadRequest(new { mensaje = "El archivo no puede superar los 5 MB." });
        }

        var extensionesPermitidas = new[] { ".jpg", ".jpeg", ".png", ".webp" };
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();

        if (!extensionesPermitidas.Contains(extension))
        {
            return BadRequest(new { mensaje = "El archivo enviado no es una imagen válida (.jpg, .jpeg, .png, .webp)." });
        }

        // La extensión la elige quien sube el archivo, así que no prueba nada:
        // un .exe renombrado a .png pasaría. Se mira además la "firma" del
        // archivo (los primeros bytes), que corresponde al formato real.
        if (!await TieneFirmaDeImagenAsync(file, extension))
        {
            return BadRequest(new { mensaje = "El contenido del archivo no corresponde a una imagen válida." });
        }

        var webRoot = _env.WebRootPath;
        if (string.IsNullOrEmpty(webRoot))
        {
            webRoot = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
        }

        var uploadsFolder = Path.Combine(webRoot, "uploads");
        if (!Directory.Exists(uploadsFolder))
        {
            Directory.CreateDirectory(uploadsFolder);
        }

        var nombreUnico = $"{Guid.NewGuid()}{extension}";
        var filePath = Path.Combine(uploadsFolder, nombreUnico);

        using (var stream = new FileStream(filePath, FileMode.Create))
        {
            await file.CopyToAsync(stream);
        }

        var relativeUrl = $"/uploads/{nombreUnico}";
        return Ok(new { url = relativeUrl });
    }

    /// <summary>
    /// Devuelve un archivo subido. Los adjuntos son estudios clínicos y fotos
    /// de personas: antes se servían como archivos estáticos en /uploads y
    /// cualquiera con el enlace podía abrirlos sin iniciar sesión. Ahora pasan
    /// por acá, con el mismo control de acceso que el resto de la API.
    /// </summary>
    [HttpGet("{nombre}")]
    public IActionResult Obtener(string nombre)
    {
        // Solo nombres generados por el sistema (GUID + extensión de imagen):
        // nada de rutas, puntos dobles ni barras (recorrido de directorios).
        var coincide = NombreDeArchivo.Match(nombre);
        if (!coincide.Success) return NotFound();

        var ruta = Path.Combine(CarpetaDeArchivos(), nombre);
        if (!System.IO.File.Exists(ruta)) return NotFound();

        var tipo = coincide.Groups[1].Value.ToLowerInvariant() switch
        {
            "png" => "image/png",
            "webp" => "image/webp",
            _ => "image/jpeg"
        };
        // Como toda respuesta de /api, sale con "Cache-Control: no-store"
        // (CabecerasSeguridadMiddleware): un estudio clínico no queda guardado
        // en cachés intermedias.
        return PhysicalFile(ruta, tipo);
    }

    private static readonly System.Text.RegularExpressions.Regex NombreDeArchivo = new(
        @"^[0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}\.(jpg|jpeg|png|webp)$",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private string CarpetaDeArchivos()
    {
        var webRoot = string.IsNullOrEmpty(_env.WebRootPath)
            ? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot")
            : _env.WebRootPath;
        return Path.Combine(webRoot, "uploads");
    }

    private static async Task<bool> TieneFirmaDeImagenAsync(IFormFile file, string extension)
    {
        var cabecera = new byte[12];
        await using var stream = file.OpenReadStream();
        var leidos = await stream.ReadAsync(cabecera.AsMemory(0, cabecera.Length));
        if (leidos < 4) return false;

        return extension switch
        {
            ".jpg" or ".jpeg" => cabecera[0] == 0xFF && cabecera[1] == 0xD8 && cabecera[2] == 0xFF,
            ".png" => cabecera[0] == 0x89 && cabecera[1] == 0x50 && cabecera[2] == 0x4E && cabecera[3] == 0x47,
            // RIFF....WEBP
            ".webp" => leidos >= 12
                       && cabecera[0] == 0x52 && cabecera[1] == 0x49 && cabecera[2] == 0x46 && cabecera[3] == 0x46
                       && cabecera[8] == 0x57 && cabecera[9] == 0x45 && cabecera[10] == 0x42 && cabecera[11] == 0x50,
            _ => false
        };
    }
}
