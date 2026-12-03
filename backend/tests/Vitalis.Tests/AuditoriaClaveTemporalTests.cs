using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Vitalis.Domain.Entities;
using Vitalis.Infrastructure.Data;
using Xunit;

namespace Vitalis.Tests;

/// <summary>
/// H-28: la auditoría de un alta mostraba "Id: -2147482630". La foto del
/// registro nuevo se tomaba antes de guardarlo, cuando EF todavía le asigna a la
/// clave un valor temporal negativo (lo hace con PostgreSQL). Se corregía la
/// columna ClavePrimaria después del guardado, pero no la foto.
///
/// La base en memoria de las pruebas asigna la clave definitiva al agregar, así
/// que no reproduce el valor temporal de PostgreSQL: esta prueba fija el
/// contrato (la foto y la clave coinciden con el registro guardado) y el caso
/// real se verificó contra PostgreSQL en la instancia de verificación
/// (ver docs, hallazgo H-28).
/// </summary>
public class AuditoriaClaveTemporalTests
{
    [Fact]
    public async Task Alta_LaFotoDeLaAuditoriaLlevaElIdDefinitivo()
    {
        var options = new DbContextOptionsBuilder<VitalisDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var ctx = new VitalisDbContext(options, new HttpContextAccessor());

        var esp = new Especialidad { Nombre = "Neumonología", Descripcion = "Vías respiratorias" };
        ctx.Especialidades.Add(esp);
        await ctx.SaveChangesAsync();

        esp.Id.Should().BePositive("la base asignó el Id definitivo");
        var auditoria = ctx.Auditorias.Single(a => a.Accion == "CREAR");
        auditoria.ClavePrimaria.Should().Be(esp.Id.ToString());

        using var foto = JsonDocument.Parse(auditoria.ValoresNuevos!);
        foto.RootElement.GetProperty("Id").GetInt32().Should().Be(esp.Id,
            "la foto del alta tiene que mostrar el mismo Id que el registro guardado");
    }
}
