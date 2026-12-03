using Microsoft.EntityFrameworkCore;
using Vitalis.Application.DTOs.ObrasSociales;
using Vitalis.Application.Interfaces;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Domain.Exceptions;
using Vitalis.Infrastructure.Data;

namespace Vitalis.Infrastructure.Services;

/// <summary>
/// Catálogo de obras sociales.
///
/// Hallazgo H-33 (02/12/2026): el código de la obra social nunca se guardaba ni
/// se devolvía. La base lo exige único, así que la segunda obra social creada
/// desde la pantalla chocaba con el código vacío de la primera; y la pantalla de
/// turnos no podía reconocer "Particular" por su código. Además, eliminar
/// borraba la fila: con pacientes o turnos asociados fallaba con un error de
/// base de datos, y sin ellos dejaba borrar "Particular", de la que depende la
/// regla de cobertura de los turnos.
/// </summary>
public class ObraSocialService : IObraSocialService
{
    private readonly VitalisDbContext _context;

    public ObraSocialService(VitalisDbContext context)
    {
        _context = context;
    }

    private static ObraSocialDto ADto(ObraSocial o) => new()
    {
        Id = o.Id,
        Nombre = o.Nombre,
        Codigo = o.Codigo,
        Activa = o.Activa
    };

    private static string NormalizarCodigo(string? codigo) => (codigo ?? string.Empty).Trim().ToUpperInvariant();

    private static bool EsParticular(ObraSocial o) => o.Codigo == AgendaClinica.CodigoParticular;

    public async Task<IEnumerable<ObraSocialDto>> ObtenerTodasAsync()
    {
        return await _context.ObrasSociales
            .OrderBy(o => o.Nombre)
            .Select(o => new ObraSocialDto { Id = o.Id, Nombre = o.Nombre, Codigo = o.Codigo, Activa = o.Activa })
            .ToListAsync();
    }

    public async Task<ObraSocialDto?> ObtenerPorIdAsync(int id)
    {
        var obra = await _context.ObrasSociales.FindAsync(id);
        return obra == null ? null : ADto(obra);
    }

    public async Task<ObraSocialDto> CrearAsync(CrearObraSocialDto dto)
    {
        var nombre = (dto.Nombre ?? string.Empty).Trim();
        var codigo = NormalizarCodigo(dto.Codigo);
        if (nombre.Length == 0) throw new ValidationException("El nombre de la obra social es obligatorio.");
        if (codigo.Length == 0) throw new ValidationException("El código de la obra social es obligatorio (por ejemplo OSDE o PAMI).");
        await VerificarCodigoLibreAsync(codigo, null);

        var obra = new ObraSocial { Nombre = nombre, Codigo = codigo, Activa = true };
        _context.ObrasSociales.Add(obra);
        await _context.SaveChangesAsync();
        return ADto(obra);
    }

    public async Task<ObraSocialDto?> EditarAsync(int id, EditarObraSocialDto dto)
    {
        var obra = await _context.ObrasSociales.FindAsync(id);
        if (obra == null) return null;

        if (dto.Nombre is not null)
        {
            var nombre = dto.Nombre.Trim();
            if (nombre.Length == 0) throw new ValidationException("El nombre de la obra social es obligatorio.");
            obra.Nombre = nombre;
        }

        if (dto.Codigo is not null)
        {
            var codigo = NormalizarCodigo(dto.Codigo);
            if (codigo.Length == 0) throw new ValidationException("El código de la obra social es obligatorio.");
            if (codigo != obra.Codigo)
            {
                if (EsParticular(obra))
                    throw new ConflictException("El código de \"Particular\" no se cambia: la regla de cobertura de los turnos lo usa.");
                await VerificarCodigoLibreAsync(codigo, obra.Id);
                obra.Codigo = codigo;
            }
        }

        if (dto.Activa is not null)
        {
            if (dto.Activa == false && EsParticular(obra))
                throw new ConflictException("\"Particular\" no se desactiva: es la cobertura de quien paga la consulta.");
            obra.Activa = dto.Activa.Value;
        }

        await _context.SaveChangesAsync();
        return ADto(obra);
    }

    public async Task<bool> EliminarAsync(int id)
    {
        var obra = await _context.ObrasSociales.FindAsync(id);
        if (obra == null) return false;

        if (EsParticular(obra))
            throw new ConflictException("\"Particular\" no se elimina: es la cobertura de quien paga la consulta.");

        // Una obra social con historia (pacientes afiliados o turnos dados por
        // ella) no se borra: se desactiva, y los registros viejos la conservan.
        var pacientes = await _context.Pacientes.CountAsync(p => p.ObraSocialId == id);
        var turnos = await _context.Turnos.CountAsync(t => t.ObraSocialId == id);
        if (pacientes > 0 || turnos > 0)
            throw new ConflictException(
                $"{obra.Nombre} tiene {pacientes} paciente(s) y {turnos} turno(s) asociados: no se puede eliminar. Desactivala para que no se ofrezca más.");

        _context.ObrasSociales.Remove(obra);
        await _context.SaveChangesAsync();
        return true;
    }

    private async Task VerificarCodigoLibreAsync(string codigo, int? excepto)
    {
        if (await _context.ObrasSociales.AnyAsync(o => o.Codigo == codigo && o.Id != excepto))
            throw new ConflictException($"Ya existe una obra social con el código {codigo}.");
    }
}
