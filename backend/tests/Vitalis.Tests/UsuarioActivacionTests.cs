using System;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Domain.Exceptions;
using Vitalis.Infrastructure.Data;
using Vitalis.Infrastructure.Services;
using Xunit;

namespace Vitalis.Tests;

/// <summary>Activar y desactivar cuentas sin dejar el sistema sin administrador.</summary>
public class UsuarioActivacionTests
{
    private readonly VitalisDbContext _context;
    private readonly UsuarioActualDePrueba _actual = new() { UsuarioId = 1 };
    private readonly UsuarioService _service;

    public UsuarioActivacionTests()
    {
        _context = new VitalisDbContext(new DbContextOptionsBuilder<VitalisDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new HttpContextAccessor());
        _service = new UsuarioService(_context, _actual);
        _context.Roles.AddRange(new Rol { Id = 1, Nombre = Roles.Administrador }, new Rol { Id = 2, Nombre = Roles.Recepcionista });
        _context.Usuarios.AddRange(
            new Usuario { Id = 1, Nombre = "José", Apellido = "Machado", Email = "admin@test.com", PasswordHash = "x", RolId = 1, Activo = true },
            new Usuario { Id = 2, Nombre = "Marta", Apellido = "Benítez", Email = "recepcion@test.com", PasswordHash = "x", RolId = 2, Activo = true },
            new Usuario { Id = 3, Nombre = "Otro", Apellido = "Admin", Email = "otro@test.com", PasswordHash = "x", RolId = 1, Activo = false });
        _context.SaveChanges();
    }

    [Fact]
    public async Task Desactivar_LaPropiaCuenta_Rechaza()
    {
        var act = () => _service.DesactivarAsync(1);
        await act.Should().ThrowAsync<ConflictException>().WithMessage("*propia cuenta*");
    }

    [Fact]
    public async Task Desactivar_AlUltimoAdministradorActivo_Rechaza()
    {
        _actual.UsuarioId = 2; // lo intenta otra cuenta
        var act = () => _service.DesactivarAsync(1);
        await act.Should().ThrowAsync<ConflictException>().WithMessage("*único administrador*");
    }

    [Fact]
    public async Task Reactivar_YDespuesDesactivarAlOtroAdmin_Funciona()
    {
        (await _service.ReactivarAsync(3)).Should().BeTrue();
        (await _context.Usuarios.FindAsync(3))!.Activo.Should().BeTrue();

        // Con dos administradores activos, uno puede desactivar al otro.
        (await _service.DesactivarAsync(3)).Should().BeTrue();
    }

    [Fact]
    public async Task Desactivar_UnaCuentaComun_Funciona()
    {
        (await _service.DesactivarAsync(2)).Should().BeTrue();
        (await _context.Usuarios.FindAsync(2))!.Activo.Should().BeFalse();
    }

    [Fact]
    public async Task Reactivar_Inexistente_DevuelveFalse()
    {
        (await _service.ReactivarAsync(999)).Should().BeFalse();
    }
}
