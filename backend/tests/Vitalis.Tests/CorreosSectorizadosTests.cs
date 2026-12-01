using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Vitalis.Application.DTOs.Emails;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Infrastructure.Configuracion;
using Vitalis.Infrastructure.Data;
using Vitalis.Infrastructure.Notificaciones;
using Vitalis.Infrastructure.Services;
using Xunit;

namespace Vitalis.Tests;

/// <summary>
/// Correos sectorizados: cada correo pertenece a un sector (Sistema, Recepción,
/// Médicos), sale de la casilla de ese sector y solo lo ve el rol que le
/// corresponde. Además, los correos de consultas y recetas no llevan datos de
/// salud: solo avisan y mandan al portal.
/// </summary>
public class CorreosSectorizadosTests
{
    // ---------- A qué sector pertenece cada correo ----------

    [Theory]
    [InlineData(EventoNotificacion.TurnoCreado, SectorCorreo.Recepcion)]
    [InlineData(EventoNotificacion.TurnoConfirmado, SectorCorreo.Recepcion)]
    [InlineData(EventoNotificacion.TurnoReprogramado, SectorCorreo.Recepcion)]
    [InlineData(EventoNotificacion.TurnoCancelado, SectorCorreo.Recepcion)]
    [InlineData(EventoNotificacion.RecordatorioTurno, SectorCorreo.Recepcion)]
    [InlineData(EventoNotificacion.ResumenConsulta, SectorCorreo.Medicos)]
    [InlineData(EventoNotificacion.NuevaPrescripcion, SectorCorreo.Medicos)]
    [InlineData(EventoNotificacion.ConfirmacionEmail, SectorCorreo.Sistema)]
    [InlineData(EventoNotificacion.BienvenidaPaciente, SectorCorreo.Sistema)]
    [InlineData(EventoNotificacion.RecuperarPassword, SectorCorreo.Sistema)]
    [InlineData(EventoNotificacion.PasswordCambiada, SectorCorreo.Sistema)]
    [InlineData(EventoNotificacion.Personalizado, SectorCorreo.Sistema)]
    public void Cada_evento_pertenece_a_su_sector(string evento, string sector)
    {
        SectorCorreo.DelEvento(evento).Should().Be(sector);
    }

    [Theory]
    [InlineData("EventoQueNoExiste")]
    [InlineData("")]
    [InlineData(null)]
    public void Un_evento_desconocido_va_al_sector_Sistema(string? evento)
    {
        // Así nunca sale desde la casilla de un sector equivocado y solo lo ve
        // el Administrador.
        SectorCorreo.DelEvento(evento).Should().Be(SectorCorreo.Sistema);
    }

    [Fact]
    public void Ningun_evento_queda_sin_sector()
    {
        var eventos = typeof(EventoNotificacion).GetFields()
            .Select(f => (string)f.GetValue(null)!)
            .ToList();

        var enAlgunSector = SectorCorreo.Todos.SelectMany(SectorCorreo.EventosDe).ToList();

        enAlgunSector.Should().BeEquivalentTo(eventos,
            "un evento nuevo tiene que asignarse a un sector a propósito");
    }

    [Theory]
    [InlineData(Roles.Recepcionista, SectorCorreo.Recepcion)]
    [InlineData(Roles.Medico, SectorCorreo.Medicos)]
    [InlineData(Roles.Facturacion, null)]
    [InlineData(Roles.Paciente, null)]
    public void Cada_rol_ve_su_sector(string rol, string? sector)
    {
        SectorCorreo.QueVeElRol(rol).Should().Be(sector);
    }

    // ---------- De qué casilla sale cada correo ----------

    private static NotificacionesOptions OpcionesConCasillas() => new()
    {
        Habilitado = true,
        ModoPrueba = false,
        RemitenteNombre = "Vitalis",
        RemitenteEmail = "no-responder@vitalis-salud.com",
        Remitentes = new Dictionary<string, RemitenteSector>
        {
            [SectorCorreo.Recepcion] = new() { Email = "recepcion@vitalis-salud.com", Nombre = "Vitalis · Recepción" },
            [SectorCorreo.Medicos] = new() { Email = "medicos@vitalis-salud.com", Nombre = "Vitalis · Consultorio médico" }
        }
    };

    private static (EmailService Servicio, ClienteSmtpFalso Smtp, VitalisDbContext Ctx) Servicio(NotificacionesOptions opciones)
    {
        var ctx = new VitalisDbContext(new DbContextOptionsBuilder<VitalisDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new HttpContextAccessor());
        var smtp = new ClienteSmtpFalso();
        var seguridad = Options.Create(new SeguridadOptions { UrlFrontend = "https://vitalis-salud.com" });
        var servicio = new EmailService(ctx, smtp, Options.Create(opciones), NullLogger<EmailService>.Instance, seguridad);
        return (servicio, smtp, ctx);
    }

    private static NotificacionRequest Pedido(string evento) => new()
    {
        Destinatario = "paciente@example.com",
        Evento = evento,
        Datos = new Dictionary<string, string>
        {
            ["PacienteNombre"] = "Juana Pérez",
            ["ProfesionalNombre"] = "Laura Martínez",
            ["FechaHora"] = "10/11/2026 10:00"
        }
    };

    [Theory]
    [InlineData(EventoNotificacion.TurnoConfirmado, "recepcion@vitalis-salud.com", "Vitalis · Recepción")]
    [InlineData(EventoNotificacion.ResumenConsulta, "medicos@vitalis-salud.com", "Vitalis · Consultorio médico")]
    [InlineData(EventoNotificacion.NuevaPrescripcion, "medicos@vitalis-salud.com", "Vitalis · Consultorio médico")]
    [InlineData(EventoNotificacion.ConfirmacionEmail, "no-responder@vitalis-salud.com", "Vitalis")]
    [InlineData(EventoNotificacion.RecuperarPassword, "no-responder@vitalis-salud.com", "Vitalis")]
    public async Task Cada_correo_sale_de_la_casilla_de_su_sector(string evento, string casilla, string nombre)
    {
        var (servicio, smtp, ctx) = Servicio(OpcionesConCasillas());

        (await servicio.NotificarAsync(Pedido(evento))).Should().BeTrue();

        smtp.Enviados.Should().ContainSingle();
        smtp.Enviados[0].RemitenteEmail.Should().Be(casilla);
        smtp.Enviados[0].RemitenteNombre.Should().Be(nombre);
        (await ctx.EmailLogs.SingleAsync()).Remitente.Should().Be(casilla, "el historial guarda de qué casilla salió");
    }

    [Fact]
    public async Task Un_sector_sin_casilla_configurada_usa_el_remitente_general()
    {
        // Mientras no se configuren las casillas de los sectores, todo sigue
        // saliendo de no-responder, como antes: nada se rompe.
        var opciones = OpcionesConCasillas();
        opciones.Remitentes.Clear();
        var (servicio, smtp, ctx) = Servicio(opciones);

        await servicio.NotificarAsync(Pedido(EventoNotificacion.TurnoCreado));

        smtp.Enviados[0].RemitenteEmail.Should().Be("no-responder@vitalis-salud.com");
        (await ctx.EmailLogs.SingleAsync()).Remitente.Should().Be("no-responder@vitalis-salud.com");
    }

    [Fact]
    public async Task Un_envio_fallido_tambien_registra_de_que_casilla_iba_a_salir()
    {
        var (servicio, smtp, ctx) = Servicio(OpcionesConCasillas());
        smtp.DebeFallar = true;

        (await servicio.NotificarAsync(Pedido(EventoNotificacion.TurnoCancelado))).Should().BeFalse();

        var log = await ctx.EmailLogs.SingleAsync();
        log.Estado.Should().Be(EstadoNotificacion.Fallido);
        log.Remitente.Should().Be("recepcion@vitalis-salud.com");
    }

    // ---------- Los datos de salud no viajan por correo ----------

    [Fact]
    public async Task El_correo_de_la_consulta_no_lleva_las_indicaciones()
    {
        var (servicio, smtp, _) = Servicio(OpcionesConCasillas());
        var pedido = Pedido(EventoNotificacion.ResumenConsulta);
        // Aunque alguien vuelva a pasarlas, la plantilla no las usa.
        pedido.Datos["Indicaciones"] = "Ibuprofeno 600 cada 8 horas y reposo";

        await servicio.NotificarAsync(pedido);

        var cuerpo = smtp.Enviados.Single().CuerpoHtml;
        cuerpo.Should().NotContain("Ibuprofeno");
        cuerpo.Should().NotContain("reposo");
        cuerpo.Should().Contain("https://vitalis-salud.com/portal", "el correo manda al portal a ver las indicaciones");
    }

    [Fact]
    public async Task El_correo_de_la_receta_no_lleva_los_medicamentos()
    {
        var (servicio, smtp, _) = Servicio(OpcionesConCasillas());
        var pedido = Pedido(EventoNotificacion.NuevaPrescripcion);
        pedido.Datos["DetalleMedicamentos"] = "<ul><li>Amoxicilina 500 mg</li></ul>";
        pedido.Datos["Observaciones"] = "Tomar con comida";

        await servicio.NotificarAsync(pedido);

        var cuerpo = smtp.Enviados.Single().CuerpoHtml;
        cuerpo.Should().NotContain("Amoxicilina");
        cuerpo.Should().NotContain("Tomar con comida");
        cuerpo.Should().Contain("https://vitalis-salud.com/portal");
    }

    // ---------- Quién ve qué en el historial ----------

    private static async Task<(HistorialCorreosService Servicio, VitalisDbContext Ctx)> HistorialConDatosAsync()
    {
        var ctx = new VitalisDbContext(new DbContextOptionsBuilder<VitalisDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new HttpContextAccessor());

        ctx.Turnos.AddRange(
            new Turno { Id = 1, PacienteId = 1, ProfesionalId = 7, ObraSocialId = 1, FechaHora = DateTime.UtcNow, Estado = "Atendido" },
            new Turno { Id = 2, PacienteId = 2, ProfesionalId = 8, ObraSocialId = 1, FechaHora = DateTime.UtcNow, Estado = "Atendido" });

        EmailLog Log(string evento, int? turnoId, string asunto) => new()
        {
            Destinatario = "p@example.com", Asunto = asunto, Cuerpo = "-", Evento = evento,
            TurnoId = turnoId, Origen = OrigenNotificacion.Sistema, Estado = EstadoNotificacion.Enviado
        };

        ctx.EmailLogs.AddRange(
            Log(EventoNotificacion.TurnoCreado, 1, "turno-del-7"),
            Log(EventoNotificacion.ResumenConsulta, 1, "consulta-del-7"),
            Log(EventoNotificacion.NuevaPrescripcion, 2, "receta-del-8"),
            Log(EventoNotificacion.RecuperarPassword, null, "cuenta"));
        await ctx.SaveChangesAsync();

        return (new HistorialCorreosService(ctx), ctx);
    }

    [Fact]
    public async Task Sin_sector_se_ven_todos_los_correos()
    {
        var (servicio, _) = await HistorialConDatosAsync();

        var logs = await servicio.ObtenerAsync(new FiltroHistorialCorreos());

        logs.Should().HaveCount(4);
    }

    [Fact]
    public async Task El_sector_Recepcion_ve_solo_los_correos_de_turnos()
    {
        var (servicio, _) = await HistorialConDatosAsync();

        var logs = await servicio.ObtenerAsync(new FiltroHistorialCorreos { Sector = SectorCorreo.Recepcion });

        logs.Select(l => l.Asunto).Should().BeEquivalentTo(["turno-del-7"]);
        logs.Should().OnlyContain(l => l.Sector == SectorCorreo.Recepcion);
    }

    [Fact]
    public async Task Un_medico_ve_solo_los_correos_de_sus_propios_pacientes()
    {
        var (servicio, _) = await HistorialConDatosAsync();

        var logs = await servicio.ObtenerAsync(new FiltroHistorialCorreos
        {
            Sector = SectorCorreo.Medicos,
            SoloDelProfesionalId = 7
        });

        logs.Select(l => l.Asunto).Should().BeEquivalentTo(["consulta-del-7"],
            "la receta del profesional 8 no es de sus pacientes, y los turnos son de recepción");
    }
}
