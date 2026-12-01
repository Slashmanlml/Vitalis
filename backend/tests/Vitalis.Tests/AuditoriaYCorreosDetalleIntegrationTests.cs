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
using Vitalis.Application.DTOs.Auditorias;
using Vitalis.Application.DTOs.Auth;
using Vitalis.Application.DTOs.Emails;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Infrastructure.Data;
using Vitalis.Infrastructure.Persistence;
using Xunit;

namespace Vitalis.Tests;

/// <summary>
/// La auditoría y el historial de correos se piden por partes: la lista
/// paginada y sin contenido, y el detalle de a un registro. Estas pruebas
/// cuidan que el detalle respete las mismas reglas que la lista.
/// </summary>
public class AuditoriaYCorreosDetalleIntegrationTests : IClassFixture<TestFactory>
{
    private readonly TestFactory _factory;

    public AuditoriaYCorreosDetalleIntegrationTests(TestFactory factory)
    {
        _factory = factory;
    }

    private async Task<HttpClient> EntrarComoAsync(string email, string password)
    {
        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto { Email = email, Password = password });
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var sesion = await login.Content.ReadFromJsonAsync<LoginResponseDto>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sesion!.Token);
        return client;
    }

    [Fact]
    public async Task La_auditoria_llega_paginada_y_sin_el_detalle_de_los_cambios()
    {
        var admin = await EntrarComoAsync(CorreosDemo.Administrador, "Admin123!");

        var pagina = await admin.GetFromJsonAsync<PaginaAuditoriaDto>("/api/Auditorias?pagina=1&tamanio=10");

        pagina!.Total.Should().BeGreaterThan(10, "la siembra deja registros de auditoría");
        pagina.Items.Should().HaveCount(10);
        pagina.Items.Should().OnlyContain(a => a.ValoresNuevos == null && a.ValoresAnteriores == null);
        pagina.Items.Select(a => a.Fecha).Should().BeInDescendingOrder();
        pagina.Tablas.Should().NotBeEmpty();
    }

    [Fact]
    public async Task La_auditoria_se_filtra_por_tabla_en_el_servidor()
    {
        var admin = await EntrarComoAsync(CorreosDemo.Administrador, "Admin123!");

        var pagina = await admin.GetFromJsonAsync<PaginaAuditoriaDto>("/api/Auditorias?tabla=pacientes&tamanio=200");

        pagina!.Items.Should().NotBeEmpty();
        pagina.Items.Should().OnlyContain(a => a.Tabla == "pacientes");
    }

    [Fact]
    public async Task El_detalle_de_una_tabla_clinica_no_muestra_el_contenido()
    {
        int idClinico, idComun;
        using (var scope = _factory.Services.CreateScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<VitalisDbContext>();
            idClinico = await ctx.Auditorias.Where(a => a.Tabla == "consultas_medicas" && a.ValoresNuevos != null).Select(a => a.Id).FirstAsync();
            idComun = await ctx.Auditorias.Where(a => a.Tabla == "pacientes" && a.ValoresNuevos != null).Select(a => a.Id).FirstAsync();
        }
        var admin = await EntrarComoAsync(CorreosDemo.Administrador, "Admin123!");

        var clinico = await admin.GetFromJsonAsync<AuditoriaDto>($"/api/Auditorias/{idClinico}");
        var comun = await admin.GetFromJsonAsync<AuditoriaDto>($"/api/Auditorias/{idComun}");

        clinico!.ContenidoClinicoOculto.Should().BeTrue();
        clinico.ValoresNuevos.Should().BeNull("el administrador no accede a la historia clínica");
        comun!.ValoresNuevos.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Solo_el_administrador_ve_la_auditoria()
    {
        var recepcion = await EntrarComoAsync(CorreosDemo.Recepcion, "Recepcion123!");

        (await recepcion.GetAsync("/api/Auditorias")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await recepcion.GetAsync("/api/Auditorias/1")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task La_lista_de_correos_no_trae_el_html_y_el_detalle_si()
    {
        var admin = await EntrarComoAsync(CorreosDemo.Administrador, "Admin123!");

        var lista = await admin.GetFromJsonAsync<List<EmailLogDto>>("/api/EmailLogs");
        lista!.Should().NotBeEmpty();
        lista.Should().OnlyContain(c => c.Cuerpo == null);

        var detalle = await admin.GetFromJsonAsync<EmailLogDto>($"/api/EmailLogs/{lista[0].Id}");
        detalle!.Cuerpo.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Recepcion_no_puede_abrir_un_correo_de_otro_sector_por_id()
    {
        int idMedico;
        using (var scope = _factory.Services.CreateScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<VitalisDbContext>();
            var log = new EmailLog
            {
                Destinatario = "p@example.com", Asunto = "receta", Cuerpo = "<p>receta</p>",
                Evento = EventoNotificacion.NuevaPrescripcion, Origen = OrigenNotificacion.Sistema, Estado = EstadoNotificacion.Enviado
            };
            ctx.EmailLogs.Add(log);
            await ctx.SaveChangesAsync();
            idMedico = log.Id;
        }
        var recepcion = await EntrarComoAsync(CorreosDemo.Recepcion, "Recepcion123!");

        var respuesta = await recepcion.GetAsync($"/api/EmailLogs/{idMedico}");

        respuesta.StatusCode.Should().Be(HttpStatusCode.NotFound, "para recepción, un correo de otro sector no existe");
    }

    [Fact]
    public async Task El_ingreso_queda_auditado_a_nombre_de_quien_entra_y_no_de_sistema()
    {
        await EntrarComoAsync(CorreosDemo.Facturacion, "Facturacion123!");

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<VitalisDbContext>();
        var idUsuario = await ctx.Usuarios.Where(u => u.Email == CorreosDemo.Facturacion).Select(u => u.Id.ToString()).SingleAsync();
        var ultima = await ctx.Auditorias
            .Where(a => a.Tabla == "usuarios" && a.ClavePrimaria == idUsuario && a.Accion == "MODIFICAR")
            .OrderByDescending(a => a.Id).FirstAsync();

        ultima.UsuarioEmail.Should().Be(CorreosDemo.Facturacion);
    }
}
