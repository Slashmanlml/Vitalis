using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Vitalis.Application.DTOs.Prescripciones;
using Vitalis.Application.Interfaces;
using Vitalis.Domain.Entities;
using Vitalis.Domain.Exceptions;
using Vitalis.Infrastructure.Data;
using Vitalis.Infrastructure.Services;
using Xunit;

namespace Vitalis.Tests;

public class PrescripcionServiceTests
{
    private readonly IPrescripcionService _service;
    private readonly VitalisDbContext _context;
    private readonly UsuarioActualDePrueba _usuarioActual = new();

    public PrescripcionServiceTests()
    {
        var options = new DbContextOptionsBuilder<VitalisDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        _context = new VitalisDbContext(options, new HttpContextAccessor());
        _service = new PrescripcionService(_context, new NoOpEmailService(), _usuarioActual);

        SeedRelatedEntities();
    }

    private void SeedRelatedEntities()
    {
        _context.ObrasSociales.Add(new ObraSocial { Id = 1, Nombre = "OSDE", Codigo = "OSDE", Activa = true });

        _context.Especialidades.Add(new Especialidad { Id = 1, Nombre = "Cardiologia", Descripcion = "Cardio" });

        _context.Profesionales.Add(new Profesional
        {
            Id = 1,
            Nombre = "Alejandro",
            Apellido = "Gomez",
            Matricula = "MP-1001",
            EspecialidadId = 1,
            Activo = true
        });

        _context.Pacientes.AddRange(
            new Paciente { Id = 1, Nombre = "Juan", Apellido = "Perez", Dni = "12345678", FechaNacimiento = new DateTime(1990, 1, 1), ObraSocialId = 1, Activo = true, FechaCreacion = DateTime.UtcNow },
            new Paciente { Id = 2, Nombre = "Maria", Apellido = "Lopez", Dni = "87654321", FechaNacimiento = new DateTime(1985, 5, 5), ObraSocialId = 1, Activo = true, FechaCreacion = DateTime.UtcNow }
        );

        _context.Medicamentos.AddRange(
            new Medicamento { Id = 1, Nombre = "Ibuprofeno", Presentacion = "600mg comprimidos", Activo = true },
            new Medicamento { Id = 2, Nombre = "Amoxicilina", Presentacion = "500mg comprimidos", Activo = true }
        );

        // Turno + ConsultaMedica de referencia: CrearAsync exige que la consulta de origen
        // exista, y de ella toma el paciente y el profesional de la receta (el pedido del
        // cliente ya no decide esos campos). Por eso los tests que llaman a CrearAsync
        // necesitan una ConsultaMedica real.
        _context.Turnos.Add(new Turno
        {
            Id = 1,
            PacienteId = 1,
            ProfesionalId = 1,
            ObraSocialId = 1,
            FechaHora = DateTime.SpecifyKind(new DateTime(2026, 1, 15, 10, 0, 0), DateTimeKind.Utc),
            Estado = "Atendido",
            Confirmado = true
        });

        _context.ConsultasMedicas.Add(new ConsultaMedica
        {
            Id = 1,
            PacienteId = 1,
            ProfesionalId = 1,
            TurnoId = 1,
            Fecha = DateTime.UtcNow,
            MotivoConsulta = "Control de rutina"
        });

        _context.SaveChanges();
    }

    [Fact]
    public async Task CrearAsync_Should_Add_Prescripcion_Con_Un_Medicamento()
    {
        var dto = new CrearPrescripcionDto
        {
            ConsultaMedicaId = 1,
            PacienteId = 1,
            ProfesionalId = 1,
            Observaciones = "Tomar con alimentos",
            Detalles =
            {
                new CrearPrescripcionDetalleDto { MedicamentoId = 1, Dosis = "1 comprimido", Frecuencia = "cada 8hs", Duracion = "5 dias" }
            }
        };

        var result = await _service.CrearAsync(dto);

        result.Should().NotBeNull();
        result.PacienteNombre.Should().Be("Juan Perez");
        result.ProfesionalNombre.Should().Be("Alejandro Gomez");
        result.Detalles.Should().ContainSingle();
        result.Detalles[0].MedicamentoNombre.Should().Be("Ibuprofeno");
        result.Detalles[0].Dosis.Should().Be("1 comprimido");
    }

    [Fact]
    public async Task CrearAsync_Should_Permitir_Varios_Medicamentos_En_La_Misma_Prescripcion()
    {
        // Regla de negocio documentada en docs/02 y docs/04: una prescripción puede incluir
        // varios medicamentos, cada uno con su propia dosis/frecuencia/duración.
        var dto = new CrearPrescripcionDto
        {
            ConsultaMedicaId = 1,
            PacienteId = 1,
            ProfesionalId = 1,
            Detalles =
            {
                new CrearPrescripcionDetalleDto { MedicamentoId = 1, Dosis = "1 comprimido", Frecuencia = "cada 8hs", Duracion = "5 dias" },
                new CrearPrescripcionDetalleDto { MedicamentoId = 2, Dosis = "1 comprimido", Frecuencia = "cada 12hs", Duracion = "7 dias" }
            }
        };

        var result = await _service.CrearAsync(dto);

        result.Detalles.Should().HaveCount(2);
        result.Detalles.Select(d => d.MedicamentoNombre).Should().BeEquivalentTo(new[] { "Ibuprofeno", "Amoxicilina" });
    }

    [Fact]
    public async Task ObtenerPorPacienteAsync_Should_Ordenar_Por_Fecha_Descendente()
    {
        _context.Prescripciones.AddRange(
            new Prescripcion { Id = 1, ConsultaMedicaId = 1, PacienteId = 1, ProfesionalId = 1, Fecha = new DateTime(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc), Observaciones = "Más antigua" },
            new Prescripcion { Id = 2, ConsultaMedicaId = 1, PacienteId = 1, ProfesionalId = 1, Fecha = new DateTime(2026, 1, 20, 9, 0, 0, DateTimeKind.Utc), Observaciones = "Más reciente" }
        );
        await _context.SaveChangesAsync();

        var result = await _service.ObtenerPorPacienteAsync(1);

        result.Should().HaveCount(2);
        result.First().Observaciones.Should().Be("Más reciente");
        result.Last().Observaciones.Should().Be("Más antigua");
    }

    [Fact]
    public async Task ObtenerPorPacienteAsync_Should_Filtrar_Por_Paciente()
    {
        _context.Prescripciones.AddRange(
            new Prescripcion { Id = 1, ConsultaMedicaId = 1, PacienteId = 1, ProfesionalId = 1, Fecha = DateTime.UtcNow },
            new Prescripcion { Id = 2, ConsultaMedicaId = 1, PacienteId = 2, ProfesionalId = 1, Fecha = DateTime.UtcNow }
        );
        await _context.SaveChangesAsync();

        var result = await _service.ObtenerPorPacienteAsync(1);

        result.Should().ContainSingle();
        result.Single().PacienteId.Should().Be(1);
    }

    [Fact]
    public async Task ObtenerPorIdAsync_Should_Return_Null_Cuando_No_Existe()
    {
        var result = await _service.ObtenerPorIdAsync(9999);

        result.Should().BeNull();
    }

    [Fact]
    public async Task CrearAsync_Should_Throw_NotFoundException_Cuando_La_Consulta_No_Existe()
    {
        var dto = new CrearPrescripcionDto
        {
            ConsultaMedicaId = 9999, // no existe
            PacienteId = 1,
            ProfesionalId = 1,
            Detalles = { new CrearPrescripcionDetalleDto { MedicamentoId = 1, Dosis = "1 comprimido", Frecuencia = "cada 8hs", Duracion = "5 dias" } }
        };

        var act = async () => await _service.CrearAsync(dto);

        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage("Consulta médica no encontrada.");
    }

    // Mismo razonamiento que en ConsultaMedicaServiceTests: el paciente y el
    // profesional de una receta ya no se leen del pedido sino de la consulta que
    // le da origen. Una receta no puede quedar firmada por un medico que no
    // atendio, ni emitida a nombre de otro paciente, aunque el cliente lo pida.

    [Fact]
    public async Task CrearAsync_PacienteInexistenteEnElPedido_UsaElDeLaConsulta()
    {
        var dto = new CrearPrescripcionDto
        {
            ConsultaMedicaId = 1,
            PacienteId = 9999, // no existe
            ProfesionalId = 1,
            Detalles = { new CrearPrescripcionDetalleDto { MedicamentoId = 1, Dosis = "1 comprimido", Frecuencia = "cada 8hs", Duracion = "5 dias" } }
        };

        var resultado = await _service.CrearAsync(dto);

        var consulta = await _context.ConsultasMedicas.AsNoTracking().SingleAsync(c => c.Id == 1);
        resultado.PacienteId.Should().Be(consulta.PacienteId);
        (await _context.Pacientes.AnyAsync(p => p.Id == resultado.PacienteId)).Should().BeTrue();
    }

    [Fact]
    public async Task CrearAsync_ProfesionalInexistenteEnElPedido_UsaElDeLaConsulta()
    {
        var dto = new CrearPrescripcionDto
        {
            ConsultaMedicaId = 1,
            PacienteId = 1,
            ProfesionalId = 9999, // no existe
            Detalles = { new CrearPrescripcionDetalleDto { MedicamentoId = 1, Dosis = "1 comprimido", Frecuencia = "cada 8hs", Duracion = "5 dias" } }
        };

        var resultado = await _service.CrearAsync(dto);

        var consulta = await _context.ConsultasMedicas.AsNoTracking().SingleAsync(c => c.Id == 1);
        resultado.ProfesionalId.Should().Be(consulta.ProfesionalId,
            "una receta la firma el medico que atendio, no el que declare el cliente");
        (await _context.Profesionales.AnyAsync(p => p.Id == resultado.ProfesionalId)).Should().BeTrue();
    }

    [Fact]
    public async Task CrearAsync_Should_Throw_NotFoundException_Cuando_El_Medicamento_No_Existe()
    {
        var dto = new CrearPrescripcionDto
        {
            ConsultaMedicaId = 1,
            PacienteId = 1,
            ProfesionalId = 1,
            Detalles = { new CrearPrescripcionDetalleDto { MedicamentoId = 9999, Dosis = "1 comprimido", Frecuencia = "cada 8hs", Duracion = "5 dias" } }
        };

        var act = async () => await _service.CrearAsync(dto);

        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage("Medicamento con id 9999 no encontrado.");
    }

    [Fact]
    public async Task MisRecientes_Trae_Solo_Las_Del_Medico_De_La_Sesion_De_La_Mas_Nueva_A_La_Mas_Vieja()
    {
        _context.Prescripciones.AddRange(
            new Prescripcion { Id = 1, ConsultaMedicaId = 1, PacienteId = 1, ProfesionalId = 1, Fecha = new DateTime(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc) },
            new Prescripcion { Id = 2, ConsultaMedicaId = 1, PacienteId = 1, ProfesionalId = 1, Fecha = new DateTime(2026, 1, 20, 9, 0, 0, DateTimeKind.Utc) },
            new Prescripcion { Id = 3, ConsultaMedicaId = 1, PacienteId = 1, ProfesionalId = 99, Fecha = new DateTime(2026, 1, 25, 9, 0, 0, DateTimeKind.Utc) });
        var otro = await _context.Profesionales.FirstAsync();
        _context.Profesionales.Add(new Profesional { Id = 99, Nombre = "Otro", Apellido = "Médico", Matricula = "MP-99", EspecialidadId = otro.EspecialidadId, Activo = true });
        await _context.SaveChangesAsync();
        _usuarioActual.Rol = Vitalis.Domain.Constants.Roles.Medico;
        _usuarioActual.ProfesionalId = 1;

        var recetas = await _service.ObtenerMisRecientesAsync();

        recetas.Select(r => r.Id).Should().Equal(2, 1);
    }

    [Fact]
    public async Task MisRecientes_Sin_Ficha_Profesional_Devuelve_Vacio()
    {
        _usuarioActual.Rol = Vitalis.Domain.Constants.Roles.Medico;
        _usuarioActual.ProfesionalId = null;

        (await _service.ObtenerMisRecientesAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Leer_Las_Recetas_De_Un_Paciente_Queda_Registrado_Y_Las_Recientes_No()
    {
        _usuarioActual.Rol = Vitalis.Domain.Constants.Roles.Medico;
        _usuarioActual.ProfesionalId = 1;

        await _service.ObtenerMisRecientesAsync();
        (await _context.Auditorias.CountAsync(a => a.Accion == "CONSULTAR")).Should().Be(0, "la lista propia no abre la historia de nadie");

        await _service.ObtenerPorPacienteAsync(1);
        (await _context.Auditorias.CountAsync(a => a.Accion == "CONSULTAR" && a.Tabla == "prescripciones" && a.ClavePrimaria == "1")).Should().Be(1);
    }
}
