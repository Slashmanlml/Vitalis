using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Linq;
using System;
using Vitalis.Infrastructure.Data;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Vitalis.Api;
using Vitalis.Application.DTOs.Auth;
using Vitalis.Application.DTOs.Pacientes;
using Xunit;

namespace Vitalis.Tests;

public class TestFactory : WebApplicationFactory<Program>
{
    /// <summary>
    /// Clave solo para pruebas. La API ya no trae una clave escrita en
    /// appsettings.json y se niega a arrancar sin una, así que las pruebas
    /// tienen que aportarla (igual que un desarrollador en su máquina).
    /// </summary>
    public const string ClaveJwtDePrueba = "clave-de-pruebas-automaticas-solamente-0123456789";

    private readonly string _nombreBase = "TestDb-" + Guid.NewGuid().ToString("N");

    public TestFactory()
    {
        // Variable de entorno además de UseSetting: Program.cs lee la clave
        // antes de construir la app, y así se garantiza que la vea.
        Environment.SetEnvironmentVariable("Jwt__Key", ClaveJwtDePrueba);
        Environment.SetEnvironmentVariable("LimitePedidos__RegistroCada10Minutos", "1000");
        Environment.SetEnvironmentVariable("LimitePedidos__LoginPorMinuto", "1000");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Jwt:Key", ClaveJwtDePrueba);
        // Los correos de las pruebas nunca salen.
        builder.UseSetting("Notificaciones:ModoPrueba", "true");
        // Todas las pruebas salen de la misma "IP": sin esto, el límite de
        // pedidos (pensado para frenar ataques) las cortaría con 429.
        builder.UseSetting("LimitePedidos:RegistroCada10Minutos", "1000");
        builder.UseSetting("LimitePedidos:LoginPorMinuto", "1000");

        builder.ConfigureServices(services =>
        {
            var descriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(DbContextOptions<VitalisDbContext>));
            if (descriptor != null)
            {
                services.Remove(descriptor);
            }
            // Una base propia por fábrica: xUnit corre las clases de prueba en
            // paralelo, y con un nombre fijo dos clases sembraban la misma
            // base a la vez (usuarios y profesionales duplicados, pruebas que
            // fallaban de a ratos según el orden).
            services.AddDbContext<VitalisDbContext>(options =>
                options.UseInMemoryDatabase(_nombreBase));

            services.AddControllers().AddApplicationPart(typeof(Program).Assembly);
        });
    }
}

public class PacientesControllerIntegrationTests : IClassFixture<TestFactory>
{
    private readonly HttpClient _client;

    public PacientesControllerIntegrationTests(TestFactory factory)
    {
        _client = factory.CreateClient();
    }

    private static CrearPacienteDto NuevoPacienteDto() => new()
    {
        Nombre = "Ana",
        Apellido = "Gomez",
        Dni = "87654321",
        FechaNacimiento = new DateTime(1985, 5, 10),
        Email = "ana@example.com",
        Telefono = "555-4321",
        Direccion = "Calle 2",
        ObraSocialId = null,
        NumeroAfiliado = null
    };

    [Fact]
    public async Task Post_Paciente_Without_Token_Returns_Unauthorized()
    {
        // Este test protege el hallazgo de seguridad corregido: crear un paciente
        // ya no puede hacerse de forma anónima.
        var response = await _client.PostAsJsonAsync("/api/Pacientes", NuevoPacienteDto());

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Post_Paciente_With_Admin_Token_Returns_Created()
    {
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto
        {
            Email = Vitalis.Infrastructure.Persistence.CorreosDemo.Administrador,
            Password = "Admin123!"
        });
        loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponseDto>();

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);

        var response = await _client.PostAsJsonAsync("/api/Pacientes", NuevoPacienteDto());

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<PacienteDto>();
        created!.Nombre.Should().Be("Ana");
    }
}
