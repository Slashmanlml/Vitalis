using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Domain.Exceptions;
using Vitalis.Infrastructure.Data;
using Vitalis.Infrastructure.Services;
using Xunit;

namespace Vitalis.Tests;

public class PortalPacienteServiceTests
{
    private readonly VitalisDbContext _context;
    private readonly UsuarioActualDePrueba _usuarioActual = new() { UsuarioId = 10, Rol = Roles.Paciente };
    private readonly PortalPacienteService _service;

    public PortalPacienteServiceTests()
    {
        var options = new DbContextOptionsBuilder<VitalisDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        _context = new VitalisDbContext(options, new Microsoft.AspNetCore.Http.HttpContextAccessor());

        _context.Roles.Add(new Rol { Id = 5, Nombre = Roles.Paciente });
        _context.Usuarios.AddRange(
            new Usuario { Id = 10, Nombre = "Juana", Apellido = "Pérez", Email = "juana@example.com", PasswordHash = "x", RolId = 5 },
            new Usuario { Id = 11, Nombre = "Otro", Apellido = "Paciente", Email = "otro@example.com", PasswordHash = "x", RolId = 5 });
        var esp = new Especialidad { Id = 1, Nombre = "Cardiología" };
        _context.Especialidades.Add(esp);
        _context.Profesionales.Add(new Profesional { Id = 1, Nombre = "Laura", Apellido = "Martínez", Matricula = "MP-1", EspecialidadId = 1 });
        _context.ObrasSociales.Add(new ObraSocial { Id = 1, Nombre = "OSDE", Codigo = "OSDE" });
        _context.Pacientes.AddRange(
            new Paciente { Id = 100, Nombre = "Juana", Apellido = "Pérez", Dni = "1", UsuarioId = 10, Activo = true },
            new Paciente { Id = 101, Nombre = "Otro", Apellido = "Paciente", Dni = "2", UsuarioId = 11, Activo = true });
        _context.Turnos.AddRange(
            new Turno { Id = 1, PacienteId = 100, ProfesionalId = 1, ObraSocialId = 1, FechaHora = DateTime.UtcNow.AddDays(2), Estado = "Confirmado" },
            new Turno { Id = 2, PacienteId = 100, ProfesionalId = 1, ObraSocialId = 1, FechaHora = DateTime.UtcNow.AddDays(-5), Estado = "Atendido" },
            new Turno { Id = 3, PacienteId = 101, ProfesionalId = 1, ObraSocialId = 1, FechaHora = DateTime.UtcNow.AddDays(1), Estado = "Solicitado" });
        _context.SaveChanges();

        _service = new PortalPacienteService(_context, _usuarioActual);
    }

    [Fact]
    public async Task Solo_devuelve_los_turnos_de_la_ficha_del_token()
    {
        var turnos = (await _service.ObtenerMisTurnosAsync()).ToList();

        turnos.Select(t => t.Id).Should().BeEquivalentTo(new[] { 1, 2 });
        turnos.First().Id.Should().Be(1, "el más reciente primero");
        turnos.First().Especialidad.Should().Be("Cardiología");
    }

    [Fact]
    public async Task Otro_usuario_ve_solo_lo_suyo()
    {
        _usuarioActual.UsuarioId = 11;
        var turnos = (await _service.ObtenerMisTurnosAsync()).ToList();
        turnos.Select(t => t.Id).Should().BeEquivalentTo(new[] { 3 });
    }

    [Fact]
    public async Task Mi_perfil_devuelve_la_ficha_vinculada()
    {
        var perfil = await _service.ObtenerMiPerfilAsync();
        perfil.Nombre.Should().Be("Juana");
        perfil.Dni.Should().Be("1");
    }

    [Fact]
    public async Task Sin_ficha_vinculada_responde_no_encontrado()
    {
        _usuarioActual.UsuarioId = 999;
        var pedir = () => _service.ObtenerMisTurnosAsync();
        await pedir.Should().ThrowAsync<NotFoundException>();
    }

    // Indicaciones y recetas: lo que antes viajaba por correo y ahora se ve acá.

    private async Task SembrarAtencionesAsync()
    {
        _context.Medicamentos.Add(new Medicamento { Id = 1, Nombre = "Amoxicilina 500 mg" });
        _context.ConsultasMedicas.AddRange(
            new ConsultaMedica { Id = 1, PacienteId = 100, ProfesionalId = 1, TurnoId = 2, Fecha = DateTime.UtcNow.AddDays(-5), MotivoConsulta = "Control", Diagnostico = "Dato reservado", Indicaciones = "Reposo 48 horas" },
            new ConsultaMedica { Id = 2, PacienteId = 100, ProfesionalId = 1, TurnoId = 1, Fecha = DateTime.UtcNow.AddDays(-1), MotivoConsulta = "Control", Indicaciones = null },
            new ConsultaMedica { Id = 3, PacienteId = 101, ProfesionalId = 1, TurnoId = 3, Fecha = DateTime.UtcNow, MotivoConsulta = "Control", Indicaciones = "Indicación de OTRO paciente" });
        _context.Prescripciones.AddRange(
            new Prescripcion
            {
                Id = 1, ConsultaMedicaId = 1, PacienteId = 100, ProfesionalId = 1, Fecha = DateTime.UtcNow.AddDays(-5), Observaciones = "Con comida",
                Detalles = { new PrescripcionDetalle { MedicamentoId = 1, Dosis = "1 comprimido", Frecuencia = "cada 8 h", Duracion = "7 días" } }
            },
            new Prescripcion { Id = 2, ConsultaMedicaId = 3, PacienteId = 101, ProfesionalId = 1, Fecha = DateTime.UtcNow });
        await _context.SaveChangesAsync();
    }

    [Fact]
    public async Task Mis_indicaciones_trae_solo_las_propias_y_sin_el_diagnostico()
    {
        await SembrarAtencionesAsync();

        var indicaciones = (await _service.ObtenerMisIndicacionesAsync()).ToList();

        indicaciones.Should().ContainSingle("la consulta sin indicaciones no se muestra y la del otro paciente tampoco");
        indicaciones[0].Indicaciones.Should().Be("Reposo 48 horas");
        indicaciones[0].ProfesionalNombre.Should().Be("Laura Martínez");
        indicaciones[0].Especialidad.Should().Be("Cardiología");
        typeof(Vitalis.Application.DTOs.Portal.MiIndicacionDto).GetProperty("Diagnostico")
            .Should().BeNull("el diagnóstico queda en la historia clínica, no en el portal");
    }

    [Fact]
    public async Task Mis_recetas_trae_solo_las_propias_con_sus_medicamentos()
    {
        await SembrarAtencionesAsync();

        var recetas = (await _service.ObtenerMisRecetasAsync()).ToList();

        recetas.Select(r => r.Id).Should().BeEquivalentTo(new[] { 1 });
        recetas[0].Observaciones.Should().Be("Con comida");
        recetas[0].Medicamentos.Should().ContainSingle();
        recetas[0].Medicamentos[0].Nombre.Should().Be("Amoxicilina 500 mg");
        recetas[0].Medicamentos[0].Frecuencia.Should().Be("cada 8 h");
    }

    [Fact]
    public async Task Otro_paciente_ve_solo_su_receta()
    {
        await SembrarAtencionesAsync();
        _usuarioActual.UsuarioId = 11;

        (await _service.ObtenerMisRecetasAsync()).Select(r => r.Id).Should().BeEquivalentTo(new[] { 2 });
        (await _service.ObtenerMisIndicacionesAsync()).Single().Indicaciones.Should().Be("Indicación de OTRO paciente");
    }
}
