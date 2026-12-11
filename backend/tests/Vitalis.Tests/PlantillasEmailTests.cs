using System.Collections.Generic;
using System.Net;
using FluentAssertions;
using Vitalis.Domain.Constants;
using Vitalis.Infrastructure.Notificaciones;
using Xunit;

namespace Vitalis.Tests;

/// <summary>
/// Textos de los correos (H-27): sobrios, en voseo, con los datos que el
/// paciente necesita y sin datos inventados ni datos de salud.
/// </summary>
public class PlantillasEmailTests
{
    private static Dictionary<string, string> DatosTurno() => new()
    {
        ["PacienteNombre"] = "Ana Pérez",
        ["ProfesionalNombre"] = "Laura Martínez",
        ["Especialidad"] = "Clínica médica",
        ["FechaHora"] = "14/12/2026 09:30"
    };

    public static TheoryData<string> EventosDeTurnos => new()
    {
        EventoNotificacion.TurnoCreado,
        EventoNotificacion.TurnoConfirmado,
        EventoNotificacion.TurnoReprogramado,
        EventoNotificacion.RecordatorioTurno,
        EventoNotificacion.TurnoCancelado
    };

    [Theory]
    [MemberData(nameof(EventosDeTurnos))]
    public void Los_avisos_de_turnos_dicen_dia_hora_y_profesional_en_el_asunto_y_el_cuerpo(string evento)
    {
        var (asunto, html) = PlantillasEmail.Generar(evento, DatosTurno());
        // El HTML codifica las tildes (é → &#233;): se compara el texto que lee el paciente.
        var cuerpo = WebUtility.HtmlDecode(html);

        asunto.Should().Contain("14/12/2026 09:30");
        cuerpo.Should().Contain("14/12/2026 09:30").And.Contain("Laura Martínez").And.Contain("Clínica médica");
        cuerpo.Should().Contain("Hola <strong>Ana Pérez</strong>");
    }

    [Theory]
    [MemberData(nameof(EventosDeTurnos))]
    public void Los_avisos_de_turnos_no_usan_textos_grandilocuentes_ni_datos_inventados(string evento)
    {
        var (asunto, cuerpo) = PlantillasEmail.Generar(evento, DatosTurno());

        (asunto + cuerpo).Should().NotContain("¡")
            .And.NotContain("Oficial")
            .And.NotContain("Estimado")
            .And.NotContain("Consultorio Central", "Vitalis no registra la dirección del consultorio")
            .And.NotContain("Dr/Dra");
    }

    [Fact]
    public void Sin_especialidad_no_se_inventa_una()
    {
        var datos = DatosTurno();
        datos.Remove("Especialidad");

        var (_, cuerpo) = PlantillasEmail.Generar(EventoNotificacion.TurnoConfirmado, datos);

        cuerpo.Should().NotContain("Especialidad").And.NotContain("Consulta General");
    }

    [Fact]
    public void Sin_fecha_el_asunto_no_queda_con_dos_puntos_sueltos()
    {
        var datos = DatosTurno();
        datos.Remove("FechaHora");

        var (asunto, _) = PlantillasEmail.Generar(EventoNotificacion.TurnoCreado, datos);

        asunto.Should().Be("Turno solicitado - Vitalis");
    }

    [Fact]
    public void El_aviso_generico_no_inserta_HTML_recibido()
    {
        var datos = new Dictionary<string, string> { ["Cuerpo"] = "<script>alert(1)</script>" };

        var (_, cuerpo) = PlantillasEmail.Generar(EventoNotificacion.Personalizado, datos);

        cuerpo.Should().NotContain("<script>").And.Contain("&lt;script&gt;");
    }

    [Fact]
    public void Todos_los_correos_aclaran_que_Vitalis_es_un_trabajo_final()
    {
        var (_, cuerpo) = PlantillasEmail.Generar(EventoNotificacion.TurnoConfirmado, DatosTurno());

        cuerpo.Should().Contain("trabajo final de la carrera de Analista de Sistemas");
    }

    [Theory]
    [InlineData("ResumenConsulta")]
    [InlineData("NuevaPrescripcion")]
    public void Los_avisos_clinicos_no_llevan_datos_de_salud(string evento)
    {
        var datos = DatosTurno();
        datos["Indicaciones"] = "Amlodipina 5 mg cada 24 h";
        datos["Diagnostico"] = "Hipertensión arterial";

        var (asunto, html) = PlantillasEmail.Generar(evento, datos);
        var cuerpo = WebUtility.HtmlDecode(html);

        (asunto + cuerpo).Should().NotContain("Amlodipina").And.NotContain("Hipertensión");
    }

    /// <summary>
    /// H-85 (10/12): los correos prometían "pedir y cancelar turnos desde el
    /// portal", y el portal no lo permite (la agenda la maneja recepción).
    /// Un correo no ofrece lo que el sistema no hace.
    /// </summary>
    [Theory]
    [MemberData(nameof(EventosDeTurnos))]
    public void Ningun_correo_promete_pedir_o_cancelar_turnos_desde_el_portal(string evento)
    {
        foreach (var e in new[] { evento, EventoNotificacion.BienvenidaPaciente })
        {
            var (_, html) = PlantillasEmail.Generar(e, DatosTurno());
            var cuerpo = WebUtility.HtmlDecode(html);
            cuerpo.Should().NotContain("desde el portal de pacientes o avisale")
                .And.NotContain("podés pedir y cancelar turnos");
            html.Should().Contain("lang='es'", "así el lector de correo no ofrece traducirlo");
        }
    }
}
