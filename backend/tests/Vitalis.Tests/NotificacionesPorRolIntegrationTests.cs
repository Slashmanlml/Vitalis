using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Vitalis.Application.DTOs.Auth;
using Vitalis.Application.DTOs.Emails;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Infrastructure.Data;
using Vitalis.Infrastructure.Persistence;
using Xunit;

namespace Vitalis.Tests;

/// <summary>
/// La pantalla Notificaciones por HTTP, entrando con cada usuario del
/// personal: cada sector ve solo sus correos, aunque pida otro sector en la
/// dirección, y Facturación no tiene acceso.
/// </summary>
public class NotificacionesPorRolIntegrationTests : IClassFixture<TestFactory>
{
    private readonly TestFactory _factory;

    public NotificacionesPorRolIntegrationTests(TestFactory factory)
    {
        _factory = factory;
    }

    private async Task<HttpClient> EntrarComoAsync(string email, string password)
    {
        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto { Email = email, Password = password });
        login.StatusCode.Should().Be(HttpStatusCode.OK, $"{email} tiene que poder entrar");
        var sesion = await login.Content.ReadFromJsonAsync<LoginResponseDto>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sesion!.Token);
        return client;
    }

    /// <summary>
    /// Agrega un correo de consulta de un paciente de la Dra. Martínez y otro de
    /// un paciente de otro profesional, marcados para reconocerlos.
    /// </summary>
    private async Task<(string DeLaura, string DeOtro)> SembrarCorreosDeConsultasAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<VitalisDbContext>();

        var laura = await ctx.Profesionales.SingleAsync(p => p.Email == CorreosDemo.Medico);
        var otro = await ctx.Profesionales.FirstAsync(p => p.Id != laura.Id);
        var paciente = await ctx.Pacientes.FirstAsync();
        var obraSocial = await ctx.ObrasSociales.FirstAsync();

        var turnoLaura = new Turno { PacienteId = paciente.Id, ProfesionalId = laura.Id, ObraSocialId = obraSocial.Id, FechaHora = DateTime.UtcNow.AddDays(-1), Estado = "Atendido" };
        var turnoOtro = new Turno { PacienteId = paciente.Id, ProfesionalId = otro.Id, ObraSocialId = obraSocial.Id, FechaHora = DateTime.UtcNow.AddDays(-1), Estado = "Atendido" };
        ctx.Turnos.AddRange(turnoLaura, turnoOtro);
        await ctx.SaveChangesAsync();

        var marca = Guid.NewGuid().ToString("N")[..8];
        var deLaura = $"consulta-laura-{marca}";
        var deOtro = $"consulta-otro-{marca}";
        ctx.EmailLogs.AddRange(
            new EmailLog { Destinatario = "p@example.com", Asunto = deLaura, Cuerpo = "-", Evento = EventoNotificacion.ResumenConsulta, TurnoId = turnoLaura.Id, Origen = OrigenNotificacion.Sistema, Estado = EstadoNotificacion.Enviado },
            new EmailLog { Destinatario = "p@example.com", Asunto = deOtro, Cuerpo = "-", Evento = EventoNotificacion.ResumenConsulta, TurnoId = turnoOtro.Id, Origen = OrigenNotificacion.Sistema, Estado = EstadoNotificacion.Enviado });
        await ctx.SaveChangesAsync();
        return (deLaura, deOtro);
    }

    [Fact]
    public async Task El_Administrador_ve_los_correos_de_todos_los_sectores()
    {
        var (deLaura, deOtro) = await SembrarCorreosDeConsultasAsync();
        var admin = await EntrarComoAsync(CorreosDemo.Administrador, "Admin123!");

        var logs = await admin.GetFromJsonAsync<List<EmailLogDto>>("/api/EmailLogs");

        logs!.Select(l => l.Asunto).Should().Contain([deLaura, deOtro]);
        logs.Select(l => l.Sector).Distinct().Should().Contain([SectorCorreo.Recepcion, SectorCorreo.Medicos]);
    }

    [Fact]
    public async Task La_Recepcionista_ve_solo_correos_de_turnos_aunque_pida_otro_sector()
    {
        await SembrarCorreosDeConsultasAsync();
        var recepcion = await EntrarComoAsync(CorreosDemo.Recepcion, "Recepcion123!");

        var logs = await recepcion.GetFromJsonAsync<List<EmailLogDto>>("/api/EmailLogs?sector=Medicos");

        logs.Should().NotBeEmpty("la semilla tiene correos de turnos");
        logs!.Should().OnlyContain(l => l.Sector == SectorCorreo.Recepcion,
            "el sector lo decide el rol del token, no el parámetro del pedido");
    }

    [Fact]
    public async Task El_Medico_ve_solo_los_correos_de_sus_pacientes()
    {
        var (deLaura, deOtro) = await SembrarCorreosDeConsultasAsync();
        var medica = await EntrarComoAsync(CorreosDemo.Medico, "Medico123!");

        var logs = await medica.GetFromJsonAsync<List<EmailLogDto>>("/api/EmailLogs");

        logs!.Select(l => l.Asunto).Should().Contain(deLaura);
        logs.Select(l => l.Asunto).Should().NotContain(deOtro, "es de un paciente de otro profesional");
        logs.Should().OnlyContain(l => l.Sector == SectorCorreo.Medicos, "los correos de turnos son de recepción");
    }

    [Fact]
    public async Task Facturacion_no_tiene_acceso_al_historial_de_correos()
    {
        var facturacion = await EntrarComoAsync(CorreosDemo.Facturacion, "Facturacion123!");

        (await facturacion.GetAsync("/api/EmailLogs")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>
    /// La bitácora de correos es un registro: nadie, ni el Administrador, agrega
    /// correos a mano ni los borra (H-26). Antes existían "simular" y "eliminar".
    /// </summary>
    [Fact]
    public async Task Nadie_puede_agregar_ni_borrar_correos_de_la_bitacora()
    {
        var admin = await EntrarComoAsync(CorreosDemo.Administrador, "Admin123!");

        var alta = await admin.PostAsJsonAsync("/api/EmailLogs/simular", new { Destinatario = "p@example.com", TipoNotificacion = EventoNotificacion.TurnoCreado });
        alta.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);

        int id;
        using (var scope = _factory.Services.CreateScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<VitalisDbContext>();
            var log = new EmailLog { Destinatario = "x@example.com", Asunto = "bitacora", Cuerpo = "-", Evento = EventoNotificacion.TurnoCreado };
            ctx.EmailLogs.Add(log);
            await ctx.SaveChangesAsync();
            id = log.Id;
        }

        var baja = await admin.DeleteAsync($"/api/EmailLogs/{id}");
        baja.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);

        using (var scope = _factory.Services.CreateScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<VitalisDbContext>();
            (await ctx.EmailLogs.AnyAsync(e => e.Id == id)).Should().BeTrue("el correo sigue en la bitácora");
        }
    }

    [Fact]
    public async Task El_personal_entra_con_la_casilla_de_su_sector()
    {
        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<VitalisDbContext>();

        var correos = await ctx.Usuarios.Select(u => u.Email).ToListAsync();

        correos.Should().Contain([CorreosDemo.Administrador, CorreosDemo.Medico, CorreosDemo.Recepcion, CorreosDemo.Facturacion]);
        correos.Should().NotContain(CorreosDemo.Anteriores.Select(a => a.Anterior),
            "ningún usuario del personal queda con el dominio de prueba .local");
    }
}
