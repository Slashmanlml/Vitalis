using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Vitalis.Application.DTOs.ObrasSociales;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Domain.Exceptions;
using Vitalis.Infrastructure.Data;
using Vitalis.Infrastructure.Services;
using Xunit;

namespace Vitalis.Tests;

/// <summary>
/// H-33: el código de la obra social no se guardaba ni se devolvía (y la base lo
/// exige único), y eliminar borraba aunque hubiera pacientes o turnos, o aunque
/// fuera "Particular".
/// </summary>
public class ObraSocialServiceTests
{
    private readonly VitalisDbContext _context;
    private readonly ObraSocialService _service;

    public ObraSocialServiceTests()
    {
        _context = new VitalisDbContext(new DbContextOptionsBuilder<VitalisDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new HttpContextAccessor());
        _service = new ObraSocialService(_context);
        _context.ObrasSociales.AddRange(
            new ObraSocial { Id = 1, Nombre = "OSDE", Codigo = "OSDE", Activa = true },
            new ObraSocial { Id = 2, Nombre = "Particular", Codigo = AgendaClinica.CodigoParticular, Activa = true });
        _context.SaveChanges();
    }

    [Fact]
    public async Task Listar_DevuelveElCodigo()
    {
        var lista = (await _service.ObtenerTodasAsync()).ToList();
        lista.Should().Contain(o => o.Nombre == "Particular" && o.Codigo == AgendaClinica.CodigoParticular);
    }

    [Fact]
    public async Task Crear_GuardaElCodigoNormalizado()
    {
        var creada = await _service.CrearAsync(new CrearObraSocialDto { Nombre = "Galeno", Codigo = " gal " });
        creada.Codigo.Should().Be("GAL");
        (await _context.ObrasSociales.FindAsync(creada.Id))!.Codigo.Should().Be("GAL");
    }

    [Fact]
    public async Task Crear_DosSeguidas_NoChocan()
    {
        // Antes la segunda fallaba: las dos quedaban con código vacío.
        await _service.CrearAsync(new CrearObraSocialDto { Nombre = "Galeno", Codigo = "GAL" });
        var segunda = await _service.CrearAsync(new CrearObraSocialDto { Nombre = "PAMI", Codigo = "PAMI" });
        segunda.Id.Should().BePositive();
    }

    [Fact]
    public async Task Crear_CodigoRepetido_Conflicto()
    {
        var act = () => _service.CrearAsync(new CrearObraSocialDto { Nombre = "OSDE bis", Codigo = "osde" });
        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Crear_SinCodigo_Rechaza()
    {
        var act = () => _service.CrearAsync(new CrearObraSocialDto { Nombre = "Sin código", Codigo = "" });
        await act.Should().ThrowAsync<ValidationException>();
    }

    [Theory]
    [InlineData("desactivar")]
    [InlineData("cambiar-codigo")]
    [InlineData("eliminar")]
    public async Task Particular_NoSeDesactivaNiCambiaDeCodigoNiSeElimina(string accion)
    {
        Func<Task> act = accion switch
        {
            "desactivar" => () => _service.EditarAsync(2, new EditarObraSocialDto { Activa = false }),
            "cambiar-codigo" => () => _service.EditarAsync(2, new EditarObraSocialDto { Codigo = "PRIV" }),
            _ => () => _service.EliminarAsync(2)
        };
        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Particular_SePuedeRenombrar()
    {
        var r = await _service.EditarAsync(2, new EditarObraSocialDto { Nombre = "Particular (sin cobertura)" });
        r!.Codigo.Should().Be(AgendaClinica.CodigoParticular);
    }

    [Fact]
    public async Task Eliminar_ConPacientesAsociados_ConflictoYSugiereDesactivar()
    {
        _context.Pacientes.Add(new Paciente { Nombre = "Sofía", Apellido = "Rodríguez", Dni = "30123456", ObraSocialId = 1, Activo = true });
        await _context.SaveChangesAsync();

        var act = () => _service.EliminarAsync(1);
        await act.Should().ThrowAsync<ConflictException>().WithMessage("*Desactivala*");
    }

    [Fact]
    public async Task Eliminar_SinUso_Borra()
    {
        var nueva = await _service.CrearAsync(new CrearObraSocialDto { Nombre = "Prueba", Codigo = "PRB" });
        (await _service.EliminarAsync(nueva.Id)).Should().BeTrue();
    }
}
