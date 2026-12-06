using System;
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
using Vitalis.Domain.Entities;
using Vitalis.Infrastructure.Data;
using Vitalis.Infrastructure.Persistence;
using Xunit;

namespace Vitalis.Tests;

/// <summary>
/// Trazabilidad (H-29): la auditoría responde "sobre qué paciente". Leyes
/// 26.529 (art. 13) y 27.706 piden poder reconstruir quién accedió a la
/// historia clínica de un paciente y quién modificó sus datos.
/// </summary>
public class TrazabilidadPorPacienteIntegrationTests : IClassFixture<TestFactory>
{
    private readonly TestFactory _factory;

    public TrazabilidadPorPacienteIntegrationTests(TestFactory factory) => _factory = factory;

    private async Task<HttpClient> AdminAsync()
    {
        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto { Email = CorreosDemo.Administrador, Password = "Admin123!" });
        var sesion = await login.Content.ReadFromJsonAsync<LoginResponseDto>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sesion!.Token);
        return client;
    }

    /// <summary>Deja, para dos pacientes, una lectura de HC y un cambio de turno.</summary>
    private async Task<(int Ana, int Otro, int TurnoAna)> SembrarAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<VitalisDbContext>();
        var pacientes = await ctx.Pacientes.OrderBy(p => p.Id).Take(2).ToListAsync();
        var (ana, otro) = (pacientes[0], pacientes[1]);
        var turno = await ctx.Turnos.FirstAsync(t => t.PacienteId == ana.Id);

        await ctx.RegistrarAccesoAsync("consultas_medicas", ana.Id.ToString(), "lectura de prueba");
        await ctx.RegistrarAccesoAsync("consultas_medicas", otro.Id.ToString(), "lectura de prueba");
        ctx.Auditorias.Add(new Auditoria { Tabla = "turnos", Accion = "MODIFICAR", ClavePrimaria = turno.Id.ToString(), UsuarioEmail = "recepcion@prueba", ValoresAnteriores = "{\"Estado\":\"Solicitado\"}", ValoresNuevos = "{\"Estado\":\"Confirmado\"}" });
        await ctx.SaveChangesAsync();
        return (ana.Id, otro.Id, turno.Id);
    }

    [Fact]
    public async Task Filtrar_por_paciente_trae_sus_lecturas_de_HC_y_sus_turnos_y_nada_de_otros()
    {
        var (ana, otro, turno) = await SembrarAsync();
        var admin = await AdminAsync();

        var pagina = await admin.GetFromJsonAsync<PaginaAuditoriaDto>($"/api/Auditorias?pacienteId={ana}&tamanio=200");

        pagina!.Items.Should().Contain(a => a.Accion == "CONSULTAR" && a.ClavePrimaria == ana.ToString());
        pagina.Items.Should().Contain(a => a.Tabla == "turnos" && a.ClavePrimaria == turno.ToString());
        pagina.Items.Should().OnlyContain(a => a.PacienteId == ana, "todo lo que vuelve es de ese paciente");
        pagina.Items.Should().NotContain(a => a.Accion == "CONSULTAR" && a.ClavePrimaria == otro.ToString());
    }

    [Fact]
    public async Task Cada_registro_dice_sobre_que_paciente_es()
    {
        var (ana, _, turno) = await SembrarAsync();
        var admin = await AdminAsync();

        var pagina = await admin.GetFromJsonAsync<PaginaAuditoriaDto>("/api/Auditorias?tabla=turnos&tamanio=200");
        var cambio = pagina!.Items.First(a => a.ClavePrimaria == turno.ToString() && a.Accion == "MODIFICAR");

        cambio.PacienteId.Should().Be(ana);
        cambio.PacienteNombre.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Una_lectura_de_historia_clinica_muestra_al_paciente_leido()
    {
        var (ana, _, _) = await SembrarAsync();
        var admin = await AdminAsync();

        var lecturas = await admin.GetFromJsonAsync<PaginaAuditoriaDto>("/api/Auditorias?accion=CONSULTAR&tamanio=200");
        var lectura = lecturas!.Items.First(a => a.ClavePrimaria == ana.ToString());

        lectura.PacienteId.Should().Be(ana);
        lectura.PacienteNombre.Should().Contain(",", "se muestra como Apellido, Nombre");
    }

    [Fact]
    public async Task El_detalle_tambien_dice_el_paciente()
    {
        var (ana, _, turno) = await SembrarAsync();
        int id;
        using (var scope = _factory.Services.CreateScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<VitalisDbContext>();
            id = await ctx.Auditorias.Where(a => a.Tabla == "turnos" && a.ClavePrimaria == turno.ToString()).Select(a => a.Id).FirstAsync();
        }
        var admin = await AdminAsync();

        var detalle = await admin.GetFromJsonAsync<AuditoriaDto>($"/api/Auditorias/{id}");

        detalle!.PacienteId.Should().Be(ana);
    }

    [Fact]
    public async Task Renglones_y_pagos_de_una_factura_dicen_el_paciente_de_la_factura()
    {
        // 06/12: el mapeo de renglones y pagos daba un 500 (la navegación no se cargaba).
        int pacienteId;
        using (var scope = _factory.Services.CreateScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<VitalisDbContext>();
            var paciente = await ctx.Pacientes.OrderBy(p => p.Id).FirstAsync();
            var prestacion = await ctx.Prestaciones.FirstAsync();
            var factura = new Factura
            {
                PacienteId = paciente.Id, Fecha = DateTime.UtcNow, Estado = "Pendiente", Total = 100m,
                Detalles = { new FacturaDetalle { PrestacionId = prestacion.Id, Cantidad = 1, PrecioUnitario = 100m, Subtotal = 100m } },
                Pagos = { new Pago { Fecha = DateTime.UtcNow, MedioPago = "Efectivo", Importe = 50m } }
            };
            ctx.Facturas.Add(factura);
            await ctx.SaveChangesAsync();
            pacienteId = paciente.Id;
        }
        var admin = await AdminAsync();

        var renglones = await admin.GetFromJsonAsync<PaginaAuditoriaDto>("/api/Auditorias?tabla=factura_detalles&tamanio=200");
        var pagos = await admin.GetFromJsonAsync<PaginaAuditoriaDto>("/api/Auditorias?tabla=pagos&tamanio=200");

        renglones!.Items.Should().Contain(a => a.PacienteId == pacienteId);
        pagos!.Items.Should().Contain(a => a.PacienteId == pacienteId);
    }
}
