using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Vitalis.Application.DTOs.Auditorias;
using Vitalis.Application.DTOs.Auth;
using Vitalis.Infrastructure.Persistence;
using Vitalis.Infrastructure.Services;
using Xunit;

namespace Vitalis.Tests;

/// <summary>Auditoría de seguridad de las cuentas (03/12).</summary>
public class AuditoriaSeguridadTests : IClassFixture<TestFactory>
{
    private readonly TestFactory _factory;
    public AuditoriaSeguridadTests(TestFactory factory) => _factory = factory;

    [Fact]
    public void Un_ingreso_es_un_cambio_de_UltimoAcceso()
    {
        ClasificadorSeguridad.Clasificar("MODIFICAR", "{\"UltimoAcceso\":null}", "{\"UltimoAcceso\":\"2026-12-03T13:00:00Z\"}")
            .Select(e => e.Tipo).Should().Equal("Ingreso");
    }

    [Fact]
    public void Un_intento_fallido_sube_el_contador()
    {
        ClasificadorSeguridad.Clasificar("MODIFICAR", "{\"IntentosFallidos\":1}", "{\"IntentosFallidos\":2}")
            .Should().ContainSingle(e => e.Tipo == "IntentoFallido" && e.Detalle == "Intento N.º 2");
    }

    [Fact]
    public void El_bloqueo_cuenta_tambien_el_ultimo_intento()
    {
        var eventos = ClasificadorSeguridad.Clasificar("MODIFICAR",
            "{\"IntentosFallidos\":4,\"BloqueadoHasta\":null}", "{\"IntentosFallidos\":0,\"BloqueadoHasta\":\"2026-12-03T13:15:00Z\"}");
        eventos.Select(e => e.Tipo).Should().BeEquivalentTo(new[] { "IntentoFallido", "Bloqueo" });
    }

    [Theory]
    [InlineData("{\"PasswordHash\":\"***\"}", "{\"PasswordHash\":\"***\"}", "CambioDeContrasena")]
    [InlineData("{\"Activo\":true}", "{\"Activo\":false}", "Desactivacion")]
    [InlineData("{\"Activo\":false}", "{\"Activo\":true}", "Reactivacion")]
    [InlineData("{\"RolId\":2}", "{\"RolId\":1}", "CambioDeRol")]
    public void Clasifica_los_cambios_de_cuenta(string antes, string despues, string tipo)
    {
        ClasificadorSeguridad.Clasificar("MODIFICAR", antes, despues).Select(e => e.Tipo).Should().Contain(tipo);
    }

    [Fact]
    public void Un_cambio_cualquiera_no_es_un_evento_de_seguridad_y_el_JSON_roto_no_rompe()
    {
        ClasificadorSeguridad.Clasificar("MODIFICAR", "{\"Nombre\":\"A\"}", "{\"Nombre\":\"B\"}").Should().BeEmpty();
        ClasificadorSeguridad.Clasificar("MODIFICAR", "no es json", "{").Should().BeEmpty();
    }

    [Fact]
    public async Task El_administrador_ve_el_intento_fallido_y_el_ingreso_de_una_cuenta()
    {
        var anon = _factory.CreateClient();
        (await anon.PostAsJsonAsync("/api/auth/login", new LoginRequestDto { Email = CorreosDemo.Recepcion, Password = "incorrecta" }))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anon.PostAsJsonAsync("/api/auth/login", new LoginRequestDto { Email = CorreosDemo.Recepcion, Password = "Recepcion123!" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var admin = _factory.CreateClient();
        var login = await admin.PostAsJsonAsync("/api/auth/login", new LoginRequestDto { Email = CorreosDemo.Administrador, Password = "Admin123!" });
        var sesion = await login.Content.ReadFromJsonAsync<LoginResponseDto>();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sesion!.Token);

        var r = await admin.GetFromJsonAsync<ResumenSeguridadDto>("/api/Auditorias/seguridad");

        r!.Eventos.Should().Contain(e => e.Cuenta == CorreosDemo.Recepcion && e.Tipo == "IntentoFallido");
        r.Eventos.Should().Contain(e => e.Cuenta == CorreosDemo.Recepcion && e.Tipo == "Ingreso");
        r.IntentosFallidos.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Solo_el_administrador_ve_la_auditoria_de_seguridad()
    {
        var c = _factory.CreateClient();
        var login = await c.PostAsJsonAsync("/api/auth/login", new LoginRequestDto { Email = CorreosDemo.Medico, Password = "Medico123!" });
        var sesion = await login.Content.ReadFromJsonAsync<LoginResponseDto>();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sesion!.Token);

        (await c.GetAsync("/api/Auditorias/seguridad")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
