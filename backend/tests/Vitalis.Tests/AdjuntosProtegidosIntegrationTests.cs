using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Vitalis.Application.DTOs.Auth;
using Vitalis.Infrastructure.Persistence;
using Xunit;

namespace Vitalis.Tests;

/// <summary>
/// Los adjuntos (estudios de la historia clínica, fotos) solo se entregan con
/// sesión iniciada. Antes eran archivos estáticos: con el enlace bastaba.
/// </summary>
public class AdjuntosProtegidosIntegrationTests : IClassFixture<TestFactory>
{
    private readonly TestFactory _factory;

    // Cabecera mínima de un PNG: alcanza para pasar el control de firma.
    private static readonly byte[] PngMinimo = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0, 0, 0, 0, 0];

    public AdjuntosProtegidosIntegrationTests(TestFactory factory)
    {
        _factory = factory;
    }

    private async Task<HttpClient> EntrarComoAsync(string email, string password)
    {
        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto { Email = email, Password = password });
        var sesion = await login.Content.ReadFromJsonAsync<LoginResponseDto>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sesion!.Token);
        return client;
    }

    private static async Task<string> SubirAsync(HttpClient client)
    {
        using var contenido = new MultipartFormDataContent();
        var archivo = new ByteArrayContent(PngMinimo);
        archivo.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        contenido.Add(archivo, "file", "estudio.png");
        var respuesta = await client.PostAsync("/api/uploads", contenido);
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        var json = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
        return json.GetProperty("url").GetString()!.Split('/').Last();
    }

    private void Borrar(string nombre)
    {
        var env = _factory.Services.GetRequiredService<IWebHostEnvironment>();
        var raiz = string.IsNullOrEmpty(env.WebRootPath) ? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot") : env.WebRootPath;
        var ruta = Path.Combine(raiz, "uploads", nombre);
        if (File.Exists(ruta)) File.Delete(ruta);
    }

    [Fact]
    public async Task Un_adjunto_se_descarga_con_sesion_y_no_sin_ella()
    {
        var medica = await EntrarComoAsync(CorreosDemo.Medico, "Medico123!");
        var nombre = await SubirAsync(medica);
        try
        {
            var conSesion = await medica.GetAsync($"/api/uploads/{nombre}");
            conSesion.StatusCode.Should().Be(HttpStatusCode.OK);
            conSesion.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
            conSesion.Headers.CacheControl!.NoStore.Should().BeTrue("un estudio clínico no se guarda en cachés intermedias");

            var anonimo = _factory.CreateClient();
            (await anonimo.GetAsync($"/api/uploads/{nombre}")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await anonimo.GetAsync($"/uploads/{nombre}")).StatusCode.Should().Be(HttpStatusCode.NotFound,
                "los adjuntos ya no se sirven como archivos estáticos");
        }
        finally
        {
            Borrar(nombre);
        }
    }

    [Theory]
    [InlineData("appsettings.json")]
    [InlineData("..%2F..%2Fappsettings.json")]
    [InlineData("estudio.png")]
    public async Task Solo_se_entregan_nombres_generados_por_el_sistema(string nombre)
    {
        var medica = await EntrarComoAsync(CorreosDemo.Medico, "Medico123!");

        (await medica.GetAsync($"/api/uploads/{nombre}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
