using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Infrastructure.Data;
using Vitalis.Infrastructure.Notificaciones;

namespace Vitalis.Infrastructure.Persistence;

/// <summary>
/// Datos de demostración de un consultorio en funcionamiento: unos cien
/// pacientes, siete profesionales con su horario de atención y varios meses de
/// actividad coherente (turnos, consultas, recetas, facturas, cobros,
/// liquidaciones, correos y auditoría).
///
/// Por qué existe: con siete pacientes y quince turnos, los reportes, la
/// facturación y la historia clínica se ven vacíos y el sistema parece un
/// prototipo, aunque funcione. Se proyecta ante un jurado.
///
/// Cómo se mantiene al día: cada vez que arranca la API (solo en modo
/// demostración y sobre PostgreSQL) rellena los días que todavía no tienen
/// agenda, hasta cuatro semanas adelante, y cierra los turnos de días
/// anteriores que quedaron abiertos. Así, el día de la defensa la agenda de
/// ese día está armada y el historial llega hasta ayer, sin intervenir a mano.
///
/// Qué NO toca: solo opera sobre pacientes de demostración (correo
/// @email.com). Un paciente que se registró desde el portal, sus turnos y
/// todo lo que alguien cargó a mano quedan como están. Nunca borra nada.
/// </summary>
internal static class DemoConsultorio
{
    /// <summary>DNI del primer paciente de la demostración ampliada: si existe,
    /// la carga inicial ya se hizo.</summary>
    private const string DniMarca = "40871236";

    private const string DominioPacientesDemo = "@email.com";
    private const int SemanasDeHistoria = 12;
    private const int SemanasHaciaAdelante = 4;
    private const int MinutosPorTurno = 30;
    private const string CodigoParticular = AgendaClinica.CodigoParticular;

    // Feriados: la misma lista que usa la agenda (AgendaClinica.Feriados).
    private static IReadOnlySet<DateOnly> Feriados => AgendaClinica.Feriados;

    public static async Task EjecutarAsync(
        VitalisDbContext ctx, ILogger logger, IConfiguration? cfg, TimeZoneInfo zona, CancellationToken ct)
    {
        if (!ctx.Database.IsRelational()) return;
        if (cfg != null && !cfg.GetValue("Semilla:DemoConsultorio", true)) return;

        var auditoriaAntes = await ctx.Auditorias.MaxAsync(a => (int?)a.Id, ct) ?? 0;
        var g = new Generador(ctx, zona, cfg);

        if (!await ctx.Pacientes.AnyAsync(p => p.Dni == DniMarca, ct))
        {
            await g.CargarBaseAsync(ct);
            await g.FecharSiembraRecienHechaAsync(auditoriaAntes, ct);
            logger.LogInformation("Demostración: pacientes, profesionales y catálogos ampliados.");
        }

        await g.AsegurarCatalogoPrestacionesAsync(ct);
        if (await g.RevalorizarDemostracionAsync(ct))
            logger.LogInformation("Demostración: prestaciones, facturas, pagos y liquidaciones llevados a valores de diciembre de 2026.");
        await g.PrepararAsync(ct);
        await g.ReprogramarFinesDeSemanaAsync(ct);
        var cerrados = await g.CerrarTurnosVencidosAsync(ct);
        var creados = await g.CompletarAgendaAsync(ct);
        await g.AnimarJornadaDeHoyAsync(ct);
        await g.AsegurarPacientesDeLaMedicaAsync(ct);
        var liquidaciones = await g.LiquidarMesesCerradosAsync(ct);
        await g.AjustarAuditoriaAsync(auditoriaAntes, ct);

        if (creados + cerrados + liquidaciones > 0)
        {
            logger.LogInformation(
                "Demostración al día: {Creados} turnos nuevos, {Cerrados} turnos vencidos cerrados, {Liquidaciones} liquidaciones.",
                creados, cerrados, liquidaciones);
        }
    }

    // ------------------------------------------------------------------
    // Catálogo clínico: qué atiende cada especialidad. Coherente a propósito:
    // un cardiólogo no diagnostica una otitis.
    // ------------------------------------------------------------------

    private sealed record Med(string Nombre, string Dosis, string Frecuencia, string Duracion, string Indicaciones);

    private sealed record Plantilla(
        string Motivo, string Diagnostico, string Evolucion, string EvolucionControl,
        string Indicaciones, string Observaciones, Med[] Medicamentos, string? Estudio = null);

    private static readonly Dictionary<string, Plantilla[]> Plantillas = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Cardiología"] =
        [
            new("Control de presión arterial", "Hipertensión arterial grado 1",
                "TA 145/92 mmHg. Ritmo regular, sin soplos ni edemas.",
                "TA 128/82 mmHg con el tratamiento. Buena adherencia, sin efectos adversos.",
                "Dieta hiposódica, caminatas de 30 minutos diarias. Registrar la presión en casa.",
                "Laboratorio: perfil lipídico, glucemia y función renal.",
                [new("Enalapril", "1 comprimido", "cada 12 horas", "30 días", "Tomar siempre a la misma hora")], "ECG"),
            new("Palpitaciones ocasionales", "Extrasístoles supraventriculares benignas",
                "ECG con extrasístoles aisladas. Sin síntomas de alarma.",
                "Holter sin arritmias significativas. Refiere menos episodios al reducir la cafeína.",
                "Reducir cafeína y alcohol, dormir al menos 7 horas.",
                "Holter de 24 horas.", [], "ECG"),
            new("Dolor de pecho al esfuerzo", "Angor estable a estudiar",
                "Dolor opresivo al subir escaleras que cede con el reposo. ECG basal normal.",
                "Ergometría sin cambios isquémicos. Sin nuevos episodios.",
                "Evitar esfuerzos intensos hasta completar los estudios. Ante dolor en reposo, guardia.",
                "Ergometría y ecocardiograma.",
                [new("Aspirina", "1 comprimido", "cada 24 horas con el almuerzo", "30 días", "No suspender sin consultar")], "ECG"),
            new("Control de colesterol", "Dislipemia mixta",
                "LDL 172 mg/dl, triglicéridos 210 mg/dl. IMC 29.",
                "LDL 118 mg/dl con estatinas. Bajó 3 kg.",
                "Plan alimentario bajo en grasas saturadas y actividad física regular.",
                "Repetir perfil lipídico en 3 meses.",
                [new("Atorvastatina", "1 comprimido", "cada 24 horas por la noche", "90 días", "Avisar si aparecen dolores musculares")]),
        ],
        ["Pediatría"] =
        [
            new("Control de niño sano", "Crecimiento y desarrollo normales",
                "Peso y talla en percentil 50. Desarrollo madurativo acorde a la edad.",
                "Sigue en percentil 50. Vacunas al día.",
                "Continuar con alimentación variada y el calendario de vacunación.",
                "Próximo control en 6 meses.", []),
            new("Fiebre y dolor de garganta", "Faringoamigdalitis aguda",
                "Fiebre de 38,5 °C, fauces congestivas con exudado. Test rápido positivo para estreptococo.",
                "Afebril desde el tercer día de tratamiento. Fauces sin exudado.",
                "Abundante líquido, reposo. Completar el antibiótico aunque mejore.",
                "Control en 48 horas si persiste la fiebre.",
                [new("Amoxicilina suspensión", "5 ml", "cada 8 horas", "10 días", "Completar el tratamiento"),
                 new("Ibuprofeno suspensión", "5 ml", "cada 8 horas si hay fiebre", "3 días", "Con alimento")]),
            new("Tos y catarro", "Bronquiolitis leve",
                "Sibilancias aisladas, saturación 96 %. Buena mecánica respiratoria.",
                "Sin sibilancias. Buena evolución.",
                "Lavados nasales, alimentación fraccionada. Consultar si respira rápido o le cuesta comer.",
                "Calendario de vacunación al día.",
                [new("Salbutamol", "2 puff con aerocámara", "cada 6 horas", "5 días", "Según dificultad respiratoria")]),
            new("Diarrea de dos días", "Gastroenteritis aguda",
                "Deposiciones líquidas sin sangre, sin signos de deshidratación.",
                "Deposiciones normalizadas. Buena tolerancia oral.",
                "Hidratación con sales en pequeños sorbos frecuentes. Dieta liviana.",
                "Volver ante vómitos persistentes o decaimiento.",
                [new("Sales de rehidratación oral", "1 sobre en 1 litro de agua", "a demanda", "3 días", "Ofrecer después de cada deposición")]),
            new("Dolor de oído", "Otitis media aguda",
                "Membrana timpánica derecha abombada y congestiva. Fiebre de 38 °C.",
                "Membrana timpánica sin signos inflamatorios.",
                "Analgésicos y control. No mojar el oído.",
                "Control en 7 días.",
                [new("Amoxicilina suspensión", "5 ml", "cada 8 horas", "7 días", "Completar el tratamiento"),
                 new("Paracetamol gotas", "según peso", "cada 6 horas si hay dolor", "3 días", "No superar 4 tomas por día")]),
        ],
        ["Traumatología"] =
        [
            new("Dolor de rodilla al subir escaleras", "Tendinopatía rotuliana",
                "Dolor a la palpación del tendón rotuliano, sin derrame articular.",
                "Mejoría del dolor con kinesiología. Movilidad completa.",
                "Reposo relativo, hielo 15 minutos 3 veces por día, 10 sesiones de kinesiología.",
                "Evitar deportes de impacto por 3 semanas.",
                [new("Diclofenac", "1 comprimido", "cada 12 horas", "7 días", "Después de comer")], "RX"),
            new("Torcedura de tobillo", "Esguince de tobillo grado I",
                "Edema leve en el maléolo externo, sin inestabilidad.",
                "Sin edema. Marcha normal.",
                "Hielo, compresión y elevación. Retomar la actividad de a poco.",
                "Tobillera elástica por 2 semanas.",
                [new("Ibuprofeno", "1 comprimido", "cada 8 horas", "5 días", "Con alimento")], "RX"),
            new("Dolor lumbar", "Lumbalgia mecánica",
                "Contractura paravertebral, sin signos de compromiso radicular.",
                "Dolor leve. Retomó sus actividades.",
                "Calor local, evitar levantar peso. Ejercicios de elongación.",
                "Kinesiología si no mejora en 10 días.",
                [new("Meloxicam", "1 comprimido", "cada 24 horas", "7 días", "Con el almuerzo"),
                 new("Ciclobenzaprina", "1 comprimido", "por la noche", "5 días", "Puede dar somnolencia")]),
            new("Dolor de hombro", "Tendinitis del manguito rotador",
                "Dolor a la abducción por encima de 90°. Fuerza conservada.",
                "Mejor rango de movimiento después de la kinesiología.",
                "Evitar movimientos por encima de la cabeza. Kinesiología.",
                "Ecografía de hombro.",
                [new("Diclofenac", "1 comprimido", "cada 12 horas", "7 días", "Después de comer")]),
        ],
        ["Clínica Médica"] =
        [
            new("Control de diabetes", "Diabetes mellitus tipo 2",
                "Glucemia en ayunas 142 mg/dl. HbA1c 7,4 %.",
                "Glucemia en ayunas 118 mg/dl. HbA1c 6,8 %. Buena adherencia.",
                "Plan alimentario sin azúcares simples, actividad física diaria.",
                "Fondo de ojo y control de pies anual.",
                [new("Metformina", "1 comprimido", "con el desayuno y con la cena", "60 días", "Después de comer")], "LAB"),
            new("Dolor de cabeza frecuente", "Cefalea tensional",
                "Examen neurológico normal. TA 120/80 mmHg.",
                "Menos episodios. Mejoró el descanso.",
                "Higiene del sueño, pausas activas en el trabajo, hidratación.",
                "Se descartaron signos de alarma.",
                [new("Paracetamol", "1 comprimido", "cada 8 horas si hay dolor", "5 días", "No superar 3 gramos por día")]),
            new("Cansancio y aumento de peso", "Hipotiroidismo subclínico",
                "TSH 7,2 mUI/l con T4 libre normal.",
                "TSH 3,1 mUI/l con el tratamiento. Más energía.",
                "Tomar la medicación en ayunas, 30 minutos antes del desayuno.",
                "Repetir TSH en 3 meses.",
                [new("Levotiroxina", "1 comprimido", "en ayunas", "90 días", "30 minutos antes del desayuno")], "LAB"),
            new("Acidez y ardor de estómago", "Enfermedad por reflujo gastroesofágico",
                "Pirosis posprandial, abdomen blando e indoloro.",
                "Sin síntomas con el tratamiento.",
                "Cenar 2 horas antes de acostarse, evitar mate en ayunas, café y frituras.",
                "Endoscopía si no responde al tratamiento.",
                [new("Omeprazol", "1 cápsula", "en ayunas", "30 días", "30 minutos antes del desayuno")]),
            new("Chequeo anual", "Examen periódico de salud",
                "Examen físico normal. TA 118/76 mmHg, IMC 24.",
                "Laboratorio dentro de valores normales.",
                "Mantener actividad física y alimentación saludable.",
                "Laboratorio completo.", [], "LAB"),
            new("Fiebre, tos y dolor de cuerpo", "Síndrome gripal",
                "Fiebre de 38 °C, mialgias, auscultación normal.",
                "Afebril. Recuperado.",
                "Reposo, abundante líquido. Consultar si aparece falta de aire.",
                "Certificado de reposo por 72 horas.",
                [new("Paracetamol", "1 comprimido", "cada 8 horas si hay fiebre", "5 días", "No superar 3 gramos por día")]),
        ],
        ["Dermatología"] =
        [
            new("Granos en la cara", "Acné inflamatorio moderado",
                "Pápulas y pústulas en frente y mejillas, sin cicatrices.",
                "Disminuyeron las lesiones inflamatorias.",
                "Limpieza dos veces al día con jabón neutro, no manipular las lesiones, protector solar.",
                "Control en 6 semanas.",
                [new("Peróxido de benzoilo gel", "capa fina", "por la noche", "60 días", "Puede decolorar la ropa"),
                 new("Doxiciclina", "1 comprimido", "cada 24 horas", "30 días", "Con abundante agua, no acostarse enseguida")]),
            new("Picazón y manchas rojas en el brazo", "Dermatitis de contacto",
                "Placa eritematosa bien delimitada en el antebrazo.",
                "Resolución completa de las lesiones.",
                "Evitar el contacto con el producto sospechado. Cremas hidratantes.",
                "Derivar a alergia si recurre.",
                [new("Betametasona crema", "capa fina", "cada 12 horas", "7 días", "No usar en la cara"),
                 new("Cetirizina", "1 comprimido", "por la noche", "10 días", "Puede dar somnolencia")]),
            new("Lunar que cambió de color", "Nevo melanocítico benigno",
                "Lesión simétrica de bordes regulares. Dermatoscopía sin signos de alarma.",
                "Sin cambios en la lesión.",
                "Protector solar diario y autoexamen mensual de la piel.",
                "Control dermatoscópico anual.", []),
            new("Mancha que pica entre los dedos del pie", "Tiña pedis",
                "Descamación y fisuras interdigitales.",
                "Lesiones resueltas.",
                "Secar bien los pies, usar ojotas en vestuarios.",
                "Control al terminar el tratamiento.",
                [new("Clotrimazol crema", "capa fina", "cada 12 horas", "21 días", "Continuar una semana después de que desaparezca")]),
        ],
        ["Oftalmología"] =
        [
            new("Visión borrosa de lejos", "Miopía",
                "Agudeza visual 6/10 en ambos ojos, mejora con corrección. Fondo de ojo normal.",
                "Buena adaptación a los anteojos.",
                "Uso de anteojos para ver de lejos.",
                "Receta de anteojos entregada. Control anual.", []),
            new("Ojo rojo con lagañas", "Conjuntivitis bacteriana",
                "Hiperemia conjuntival y secreción mucopurulenta en ojo derecho.",
                "Sin secreción ni hiperemia.",
                "Lavado de manos frecuente, no compartir toallas.",
                "Control en 7 días.",
                [new("Tobramicina colirio", "1 gota", "cada 6 horas", "7 días", "En el ojo afectado")]),
            new("Ardor y sensación de arena", "Síndrome de ojo seco",
                "Test de Schirmer disminuido. Córnea sin lesiones.",
                "Mejoría de los síntomas con lubricación.",
                "Pausas cada 20 minutos frente a pantallas, parpadeo consciente.",
                "Control en 2 meses.",
                [new("Lágrimas artificiales", "1 gota", "cada 4 horas", "60 días", "En ambos ojos")]),
            new("Control por glaucoma familiar", "Hipertensión ocular",
                "Presión intraocular 24 mmHg en ambos ojos. Papila normal.",
                "Presión intraocular 17 mmHg con el tratamiento.",
                "Usar el colirio todos los días a la misma hora.",
                "Campo visual computarizado.",
                [new("Timolol colirio", "1 gota", "cada 12 horas", "90 días", "En ambos ojos")]),
        ],
    };

    private static readonly (string Nombre, string Presentacion)[] MedicamentosNuevos =
    [
        ("Amoxicilina suspensión", "250 mg/5 ml, frasco de 90 ml"),
        ("Ibuprofeno suspensión", "100 mg/5 ml, frasco de 90 ml"),
        ("Paracetamol gotas", "100 mg/ml, frasco gotero de 20 ml"),
        ("Sales de rehidratación oral", "sobre para 1 litro"),
        ("Aspirina", "100 mg, comprimido"),
        ("Meloxicam", "15 mg, comprimido"),
        ("Ciclobenzaprina", "10 mg, comprimido"),
        ("Cetirizina", "10 mg, comprimido"),
        ("Betametasona crema", "0,05 %, pomo de 30 g"),
        ("Clotrimazol crema", "1 %, pomo de 20 g"),
        ("Peróxido de benzoilo gel", "5 %, pomo de 30 g"),
        ("Doxiciclina", "100 mg, comprimido"),
        ("Tobramicina colirio", "0,3 %, frasco de 5 ml"),
        ("Lágrimas artificiales", "carboximetilcelulosa 0,5 %, frasco de 15 ml"),
        ("Timolol colirio", "0,5 %, frasco de 5 ml"),
    ];

    /// <summary>Días y franjas de atención de cada profesional (hora local).</summary>
    private static readonly Dictionary<string, (DayOfWeek[] Dias, int Desde, int Hasta)[]> Horarios = new()
    {
        ["MP-1001"] = [([DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday], 8, 12)],      // Gómez, Cardiología
        ["MP-1002"] = [([DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday], 9, 13),
                       ([DayOfWeek.Tuesday, DayOfWeek.Thursday], 15, 18)],                        // Martínez, Pediatría
        ["MP-1003"] = [([DayOfWeek.Tuesday, DayOfWeek.Thursday], 8, 12)],                         // Sánchez, Traumatología
        ["MP-1004"] = [([DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday], 14, 18)], // Díaz, Clínica
        ["MP-1005"] = [([DayOfWeek.Tuesday, DayOfWeek.Thursday], 14, 18)],                        // Fernández, Dermatología
        ["MP-1006"] = [([DayOfWeek.Monday, DayOfWeek.Wednesday], 15, 19)],                        // Benítez, Oftalmología
        ["MP-1007"] = [([DayOfWeek.Wednesday, DayOfWeek.Friday], 8, 12)],                         // Romero, Clínica
    };

    private static readonly string[] NombresMujer =
    [
        "María José", "Florencia", "Camila", "Lucía", "Agustina", "Micaela", "Rocío", "Natalia", "Gabriela", "Paula",
        "Carolina", "Daniela", "Romina", "Silvia", "Graciela", "Norma", "Mirta", "Liliana", "Analía", "Verónica",
        "Julieta", "Milagros", "Abril", "Martina", "Isabella", "Mía", "Olivia", "Delfina", "Juana", "Alma"
    ];

    private static readonly string[] NombresHombre =
    [
        "Juan Pablo", "Nicolás", "Matías", "Facundo", "Gonzalo", "Santiago", "Ezequiel", "Federico", "Diego", "Pablo",
        "Marcelo", "Ricardo", "Jorge", "Héctor", "Raúl", "Osvaldo", "Hugo", "Ramón", "Cristian", "Leandro",
        "Thiago", "Bautista", "Felipe", "Joaquín", "Lautaro", "Benicio", "Valentino", "Tomás", "Ignacio", "Lorenzo"
    ];

    private static readonly string[] Apellidos =
    [
        "Benítez", "Acosta", "Ramírez", "Fernández", "Duarte", "Sosa", "Giménez", "Ojeda", "Báez", "Villalba",
        "Cardozo", "Ríos", "Ayala", "Romero", "Escobar", "Leiva", "Krause", "Schmidt", "Olivera", "Morínigo",
        "Insaurralde", "Kowalski", "Nuñez", "Vera", "Aguirre", "Medina", "Domínguez", "Ledesma", "Franco", "Barrios",
        "Paredes", "Zalazar", "Gauto", "Wagner", "Rodas", "Maidana", "Coronel", "Pereyra", "Silveira", "Bogado"
    ];

    private static readonly string[] Calles =
    [
        "Av. Mitre", "Colón", "Bolívar", "Félix de Azara", "Av. Uruguay", "San Lorenzo", "Junín", "Córdoba",
        "Entre Ríos", "Santa Fe", "Ayacucho", "Sarmiento", "Av. López Torres", "Av. Roque Pérez", "Tucumán",
        "La Rioja", "Av. Corrientes", "Rivadavia", "Buenos Aires", "Catamarca", "Av. Lavalle", "Hipólito Yrigoyen"
    ];

    private static readonly string[] Localidades =
    [
        "Posadas", "Posadas", "Posadas", "Posadas", "Posadas", "Posadas", "Garupá", "Candelaria", "Oberá", "Apóstoles"
    ];

    // ------------------------------------------------------------------

    private sealed class Generador
    {
        private readonly VitalisDbContext _ctx;
        private readonly TimeZoneInfo _zona;
        private readonly string _urlPortal;
        private readonly Random _rnd;
        private readonly DateTime _ahoraLocal;
        private readonly DateOnly _hoy;

        private List<Profesional> _profesionales = new();
        private Dictionary<int, string> _especialidadDe = new();
        private List<Paciente> _pacientesDemo = new();
        private Dictionary<string, Medicamento> _medicamentos = new(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, Prestacion> _prestaciones = new(StringComparer.OrdinalIgnoreCase);
        private Dictionary<int, ObraSocial> _obras = new();
        private List<BloqueoAgenda> _bloqueos = new();
        private HashSet<(int Profesional, DateOnly Dia)> _diasConAgenda = new();
        private HashSet<(int Paciente, DateOnly Dia)> _pacienteOcupado = new();
        private Dictionary<(int Paciente, int Profesional), Plantilla> _ultimaPlantilla = new();
        private Dictionary<int, int> _visitas = new();

        // Para fechar la auditoría con la fecha real de cada operación.
        private readonly Dictionary<(string Tabla, string Clave), (DateTime Fecha, string Usuario)> _origen = new();
        private readonly List<(object Entidad, DateTime Fecha, string Usuario)> _pendientesDeOrigen = new();

        public Generador(VitalisDbContext ctx, TimeZoneInfo zona, IConfiguration? cfg)
        {
            _ctx = ctx;
            _zona = zona;
            _urlPortal = $"{(cfg?["Seguridad:UrlFrontend"] ?? "http://localhost:4200").TrimEnd('/')}/portal";
            _ahoraLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zona);
            _hoy = DateOnly.FromDateTime(_ahoraLocal);
            // Semilla fija por día: dos arranques el mismo día generan lo mismo,
            // pero cada día nuevo trae pacientes distintos.
            _rnd = new Random(_hoy.DayNumber);
        }

        /// <summary>Día anterior al primer turno de la historia, a media mañana.</summary>
        private DateTime InicioDeLaHistoria => Utc(_hoy.AddDays(-7 * SemanasDeHistoria - 3), 10, 0);

        private DateTime Utc(DateOnly dia, int hora, int minuto) =>
            DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeToUtc(
                new DateTime(dia.Year, dia.Month, dia.Day, hora, minuto, 0, DateTimeKind.Unspecified), _zona), DateTimeKind.Utc);

        private DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _zona);

        private void Registrar(object entidad, DateTime fechaUtc, string usuario) =>
            _pendientesDeOrigen.Add((entidad, fechaUtc, usuario));

        // --------------------------------------------------------------
        // 1. Base: pacientes, profesionales, catálogos, nombres del personal.
        // --------------------------------------------------------------

        /// <summary>
        /// Catálogo de prestaciones por especialidad (06/12). Corre en cada
        /// arranque: agrega las que falten por código; las existentes y sus
        /// facturas no se tocan.
        /// </summary>
        public async Task AsegurarCatalogoPrestacionesAsync(CancellationToken ct)
        {
            var codigos = (await _ctx.Prestaciones.Select(p => p.Codigo).ToListAsync(ct))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var faltan = CatalogoPrestaciones.Demostracion.Where(i => !codigos.Contains(i.Codigo)).ToList();
            if (faltan.Count == 0) return;
            foreach (var item in faltan)
                _ctx.Prestaciones.Add(new Prestacion { Codigo = item.Codigo, Nombre = item.Nombre, ImporteBase = item.Importe, Activa = true });
            await _ctx.SaveChangesAsync(ct);
        }

        /// <summary>
        /// Una sola vez (06/12, decidido por José): la demostración se generó con
        /// precios de 2024 (consulta a $3.000). Se llevan a valores actuales el
        /// catálogo, las facturas y los pagos de los pacientes de demostración
        /// anteriores a hoy (proporcionalmente: una factura pagada sigue pagada y
        /// una parcial sigue parcial) y las liquidaciones, recalculadas con la
        /// tabla de honorarios. Lo cargado hoy a mano no se toca. Se hace con SQL
        /// directo para no llenar la trazabilidad con miles de "cambios" que no
        /// son operaciones del consultorio. La señal de "ya se hizo" es el precio
        /// de la consulta general: por debajo de $10.000 es el catálogo viejo.
        /// </summary>
        public async Task<bool> RevalorizarDemostracionAsync(CancellationToken ct)
        {
            var general = await _ctx.Prestaciones.FirstOrDefaultAsync(p => p.Codigo == CatalogoPrestaciones.ConsultaGeneral, ct);
            if (general == null || general.ImporteBase >= 10000m) return false;

            await using var tx = await _ctx.Database.BeginTransactionAsync(ct);
            var corte = Utc(_hoy, 0, 0);
            var demo = "%" + DominioPacientesDemo;

            foreach (var item in CatalogoPrestaciones.Demostracion)
            {
                await _ctx.Database.ExecuteSqlInterpolatedAsync(
                    $@"UPDATE prestaciones SET ""Nombre"" = {item.Nombre}, ""ImporteBase"" = {item.Importe} WHERE ""Codigo"" = {item.Codigo}", ct);
            }

            // Las consultas de la demostración se facturaban todas como "consulta
            // general": cada renglón pasa a la consulta de la especialidad del
            // profesional que atendió.
            foreach (var (especialidad, codigo) in CatalogoPrestaciones.ConsultaPorEspecialidad)
            {
                if (codigo == CatalogoPrestaciones.ConsultaGeneral) continue;
                await _ctx.Database.ExecuteSqlInterpolatedAsync($@"
                    UPDATE factura_detalles d SET ""PrestacionId"" = nueva.""Id""
                    FROM prestaciones vieja, prestaciones nueva, facturas f, turnos t, profesionales pr, especialidades e, pacientes pa
                    WHERE vieja.""Id"" = d.""PrestacionId"" AND vieja.""Codigo"" = {CatalogoPrestaciones.ConsultaGeneral}
                      AND nueva.""Codigo"" = {codigo}
                      AND f.""Id"" = d.""FacturaId"" AND t.""Id"" = f.""TurnoId"" AND pr.""Id"" = t.""ProfesionalId""
                      AND e.""Id"" = pr.""EspecialidadId"" AND e.""Nombre"" = {especialidad}
                      AND pa.""Id"" = f.""PacienteId"" AND f.""Fecha"" < {corte} AND pa.""Email"" LIKE {demo}", ct);
            }

            // Facturas de la demostración anteriores a hoy: primero los pagos, en
            // proporción al total nuevo; después los renglones y el total.
            await _ctx.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE pagos pg SET ""Importe"" = ROUND(pg.""Importe"" * n.nuevo / f.""Total"", 0)
                FROM facturas f
                JOIN pacientes pa ON pa.""Id"" = f.""PacienteId""
                JOIN (SELECT d.""FacturaId"", SUM(d.""Cantidad"" * p.""ImporteBase"") AS nuevo
                      FROM factura_detalles d JOIN prestaciones p ON p.""Id"" = d.""PrestacionId""
                      GROUP BY d.""FacturaId"") n ON n.""FacturaId"" = f.""Id""
                WHERE pg.""FacturaId"" = f.""Id"" AND f.""Total"" > 0 AND f.""Fecha"" < {corte} AND pa.""Email"" LIKE {demo}", ct);

            await _ctx.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE factura_detalles d SET ""PrecioUnitario"" = p.""ImporteBase"", ""Subtotal"" = p.""ImporteBase"" * d.""Cantidad""
                FROM prestaciones p, facturas f, pacientes pa
                WHERE p.""Id"" = d.""PrestacionId"" AND f.""Id"" = d.""FacturaId"" AND pa.""Id"" = f.""PacienteId""
                  AND f.""Fecha"" < {corte} AND pa.""Email"" LIKE {demo}", ct);

            await _ctx.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE facturas f SET ""Total"" = s.total
                FROM (SELECT ""FacturaId"", SUM(""Subtotal"") AS total FROM factura_detalles GROUP BY ""FacturaId"") s,
                     pacientes pa
                WHERE s.""FacturaId"" = f.""Id"" AND pa.""Id"" = f.""PacienteId""
                  AND f.""Fecha"" < {corte} AND pa.""Email"" LIKE {demo}", ct);

            // Liquidaciones: el mismo cálculo que LiquidacionService con la tabla nueva.
            var liquidaciones = await _ctx.Liquidaciones.AsNoTracking().ToListAsync(ct);
            foreach (var l in liquidaciones)
            {
                var desde = l.PeriodoDesde.Date;
                var hasta = l.PeriodoHasta.Date.AddDays(1).AddTicks(-1);
                var codigos = await _ctx.Turnos
                    .Where(t => t.ProfesionalId == l.ProfesionalId && t.FechaHora >= desde && t.FechaHora <= hasta
                                && t.Estado == EstadosTurno.Atendido)
                    .Select(t => t.ObraSocial!.Codigo)
                    .ToListAsync(ct);
                if (codigos.Count == 0) continue;
                var total = codigos.Sum(c => TarifasHonorarios.HonorarioPorConsulta(c));
                await _ctx.Database.ExecuteSqlInterpolatedAsync(
                    $@"UPDATE liquidaciones SET ""Total"" = {total} WHERE ""Id"" = {l.Id}", ct);
            }

            await tx.CommitAsync(ct);
            return true;
        }

        public async Task CargarBaseAsync(CancellationToken ct)
        {
            var rnd = new Random(2026);

            // Obra social provincial de Misiones.
            if (!await _ctx.ObrasSociales.AnyAsync(o => o.Codigo == "IPS", ct))
            {
                _ctx.ObrasSociales.Add(new ObraSocial { Nombre = "IPS Misiones", Codigo = "IPS", Activa = true });
            }
            // El turno exige una cobertura: quien no tiene obra social se atiende
            // como particular (y se liquida con la tarifa particular).
            if (!await _ctx.ObrasSociales.AnyAsync(o => o.Codigo == CodigoParticular, ct))
            {
                _ctx.ObrasSociales.Add(new ObraSocial { Nombre = "Particular", Codigo = CodigoParticular, Activa = true });
            }

            // Especialidad sin profesional hasta ahora.
            var especialidades = await _ctx.Especialidades.ToListAsync(ct);
            var oftalmo = especialidades.FirstOrDefault(e => e.Nombre == "Oftalmología");
            var clinica = especialidades.FirstOrDefault(e => e.Nombre == "Clínica Médica");
            if (oftalmo != null && !await _ctx.Profesionales.AnyAsync(p => p.Matricula == "MP-1006", ct))
            {
                _ctx.Profesionales.Add(new Profesional
                {
                    Nombre = "Martín", Apellido = "Benítez", Matricula = "MP-1006", EspecialidadId = oftalmo.Id,
                    Email = "mbenitez@vitalis.local", Telefono = "3764451006", Activo = true
                });
            }
            if (clinica != null && !await _ctx.Profesionales.AnyAsync(p => p.Matricula == "MP-1007", ct))
            {
                _ctx.Profesionales.Add(new Profesional
                {
                    Nombre = "Gabriela", Apellido = "Romero", Matricula = "MP-1007", EspecialidadId = clinica.Id,
                    Email = "gromero@vitalis.local", Telefono = "3764451007", Activo = true
                });
            }

            var nombresMed = await _ctx.Medicamentos.Select(m => m.Nombre).ToListAsync(ct);
            foreach (var (nombre, presentacion) in MedicamentosNuevos.Where(m => !nombresMed.Contains(m.Nombre)))
            {
                _ctx.Medicamentos.Add(new Medicamento { Nombre = nombre, Presentacion = presentacion, Activo = true });
            }

            // El personal de la demo con nombres de persona, no "Recepción Vitalis".
            // Solo si todavía tienen el nombre genérico de la siembra.
            await RenombrarAsync(CorreosDemo.Recepcion, "Recepción", "Marta", "Benítez", ct);
            await RenombrarAsync(CorreosDemo.Facturacion, "Facturación", "Diego", "Acosta", ct);
            await RenombrarAsync(CorreosDemo.Administrador, "Admin", "José", "Machado", ct);

            await _ctx.SaveChangesAsync(ct);

            // Pacientes. Uno de cada cuatro es chico (los atiende Pediatría).
            var obras = await _ctx.ObrasSociales.Where(o => o.Activa && o.Codigo != CodigoParticular).ToListAsync(ct);
            var dnisUsados = (await _ctx.Pacientes.Select(p => p.Dni).ToListAsync(ct)).ToHashSet();
            var emailsUsados = (await _ctx.Pacientes.Where(p => p.Email != null).Select(p => p.Email!).ToListAsync(ct)).ToHashSet();
            var nuevos = new List<Paciente>();

            for (int i = 0; i < 100; i++)
            {
                bool mujer = rnd.NextDouble() < 0.55;
                bool chico = i % 4 == 1;
                int edad = chico ? rnd.Next(0, 14) : (rnd.NextDouble() < 0.25 ? rnd.Next(60, 88) : rnd.Next(18, 60));
                var nacimiento = new DateTime(_hoy.Year - edad - 1, rnd.Next(1, 13), rnd.Next(1, 29), 0, 0, 0, DateTimeKind.Utc)
                    .AddDays(rnd.Next(0, 300));

                // El primer paciente es la marca de la carga: su DNI es fijo, así
                // que su fecha de nacimiento tiene que corresponder a ese número.
                if (i == 0) nacimiento = new DateTime(1997, 3, 14, 0, 0, 0, DateTimeKind.Utc);

                var nombres = mujer ? NombresMujer : NombresHombre;
                // Los nombres de chicos salen del final de cada lista (nombres actuales).
                var nombre = chico ? nombres[rnd.Next(20, 30)] : nombres[rnd.Next(0, 20)];
                var apellido = Apellidos[rnd.Next(Apellidos.Length)];

                var dni = i == 0 ? DniMarca : DniPorAnio(nacimiento.Year, rnd);
                while (dnisUsados.Contains(dni)) dni = DniPorAnio(nacimiento.Year, rnd);
                dnisUsados.Add(dni);

                var usuarioCorreo = Normalizar(nombre.Split(' ')[0]) + "." + Normalizar(apellido);
                var email = usuarioCorreo + DominioPacientesDemo;
                for (int n = 2; emailsUsados.Contains(email); n++) email = $"{usuarioCorreo}{n}{DominioPacientesDemo}";
                emailsUsados.Add(email);

                // PAMI para los mayores, IPS y OSDE frecuentes, algunos particulares.
                ObraSocial? obra = edad >= 65 && rnd.NextDouble() < 0.7
                    ? obras.FirstOrDefault(o => o.Codigo == "PAMI")
                    : rnd.NextDouble() < 0.12 ? null : obras[rnd.Next(obras.Count)];
                if (obra?.Codigo == "PAMI" && edad < 60) obra = obras.FirstOrDefault(o => o.Codigo == "IPS") ?? obra;

                var localidad = Localidades[rnd.Next(Localidades.Length)];
                var p = new Paciente
                {
                    Nombre = nombre, Apellido = apellido, Dni = dni,
                    FechaNacimiento = nacimiento,
                    Telefono = $"3764{rnd.Next(200000, 999999)}",
                    Email = email,
                    Direccion = $"{Calles[rnd.Next(Calles.Length)]} {rnd.Next(100, 4800)}, {localidad}, Misiones",
                    ObraSocialId = obra?.Id,
                    NumeroAfiliado = obra == null ? null : $"{obra.Codigo}-{rnd.Next(100000, 999999)}",
                    Activo = i != 37 && i != 81,
                    FechaCreacion = DateTime.UtcNow.AddDays(-rnd.Next(100, 400))
                };
                nuevos.Add(p);
                Registrar(p, p.FechaCreacion, CorreosDemo.Recepcion);
            }
            _ctx.Pacientes.AddRange(nuevos);
            await _ctx.SaveChangesAsync(ct);

            // Antecedentes y alergias para parte de los pacientes nuevos.
            var antecedentes = new (string Tipo, string Descripcion)[]
            {
                ("Patológico", "Hipertensión arterial"), ("Patológico", "Diabetes mellitus tipo 2"), ("Patológico", "Asma bronquial"),
                ("Patológico", "Hipotiroidismo"), ("Quirúrgico", "Colecistectomía laparoscópica"), ("Quirúrgico", "Apendicectomía"),
                ("Quirúrgico", "Cesárea"), ("Familiar", "Padre con infarto antes de los 60 años"), ("Familiar", "Madre diabética"),
                ("Familiar", "Abuela con cáncer de mama"), ("Hábitos", "Ex tabaquista, dejó hace 5 años"), ("Hábitos", "Actividad física 3 veces por semana")
            };
            var alergias = new (string Sustancia, string Reaccion, string Severidad)[]
            {
                ("Penicilina", "Urticaria", "Moderada"), ("Ibuprofeno", "Broncoespasmo", "Grave"), ("Ácaros del polvo", "Rinitis", "Leve"),
                ("Látex", "Dermatitis", "Moderada"), ("Mariscos", "Edema de labios", "Grave"), ("Picadura de abeja", "Edema local", "Moderada")
            };
            foreach (var p in nuevos)
            {
                int edad = _hoy.Year - p.FechaNacimiento.Year;
                if (rnd.NextDouble() < 0.45 && edad >= 18)
                {
                    var a = antecedentes[rnd.Next(antecedentes.Length)];
                    var ant = new AntecedenteClinico { PacienteId = p.Id, Tipo = a.Tipo, Descripcion = a.Descripcion, FechaRegistro = p.FechaCreacion.AddDays(rnd.Next(1, 60)) };
                    _ctx.AntecedentesClinicos.Add(ant);
                    Registrar(ant, ant.FechaRegistro, CorreosDemo.Medico);
                }
                if (rnd.NextDouble() < 0.15)
                {
                    var al = alergias[rnd.Next(alergias.Length)];
                    var alergia = new Alergia { PacienteId = p.Id, Sustancia = al.Sustancia, Reaccion = al.Reaccion, Severidad = al.Severidad, Activa = true };
                    _ctx.Alergias.Add(alergia);
                    Registrar(alergia, p.FechaCreacion.AddDays(rnd.Next(1, 60)), CorreosDemo.Medico);
                }
            }

            // Bloqueos de la siembra original: misma corrección de hora.
            foreach (var b in await _ctx.BloqueosAgenda.ToListAsync(ct))
            {
                var ini = Local(b.FechaHoraInicio);
                if (ini.Hour >= 7) continue;
                b.FechaHoraInicio = b.FechaHoraInicio.AddHours(3);
                b.FechaHoraFin = b.FechaHoraFin.AddHours(3);
            }

            // La siembra original guardaba la hora de la clínica como si fuera UTC:
            // los turnos aparecían a las 06:00. Se corrige en los pacientes de demo.
            var desfasados = await _ctx.Turnos
                .Include(t => t.ConsultaMedica)
                .Where(t => t.Paciente!.Email != null && t.Paciente.Email.EndsWith(DominioPacientesDemo))
                .ToListAsync(ct);
            foreach (var t in desfasados)
            {
                var local = Local(t.FechaHora);
                if (local.Hour >= 8) continue;
                var corregido = Utc(DateOnly.FromDateTime(local), local.Hour + 3, local.Minute);
                if (t.ConsultaMedica != null) t.ConsultaMedica.Fecha = corregido.AddMinutes(10);
                t.FechaHora = corregido;
            }

            await _ctx.SaveChangesAsync(ct);
        }

        /// <summary>
        /// En una base nueva, la siembra de catálogos se acaba de hacer: en la
        /// auditoría quedaría arriba de todo, "sistema", hoy. Pasa a ser la
        /// puesta en marcha que hizo el administrador antes del primer turno.
        /// </summary>
        public async Task FecharSiembraRecienHechaAsync(int hastaId, CancellationToken ct)
        {
            var tablaCorreos = _ctx.Model.FindEntityType(typeof(EmailLog))?.GetTableName();
            var reciente = DateTime.UtcNow.AddMinutes(-15);
            var filas = await _ctx.Auditorias
                .Where(a => a.Id <= hastaId && a.UsuarioEmail == "sistema" && a.Fecha >= reciente && a.Tabla != tablaCorreos)
                .ToListAsync(ct);
            foreach (var a in filas)
            {
                a.Fecha = InicioDeLaHistoria.AddSeconds(-(hastaId - a.Id));
                a.UsuarioEmail = CorreosDemo.Administrador;
            }
            if (filas.Count > 0) await _ctx.SaveChangesAsync(ct);
        }

        private async Task RenombrarAsync(string email, string nombreGenerico, string nombre, string apellido, CancellationToken ct)
        {
            var u = await _ctx.Usuarios.FirstOrDefaultAsync(x => x.Email == email, ct);
            if (u != null && u.Nombre == nombreGenerico)
            {
                u.Nombre = nombre;
                u.Apellido = apellido;
            }
        }

        private static string DniPorAnio(int anio, Random rnd)
        {
            // Aproximación a la numeración real del DNI argentino según el año de nacimiento.
            double millones = anio switch
            {
                < 1950 => 4 + (anio - 1935) * 0.15,
                < 1980 => 6 + (anio - 1950) * 0.75,
                < 2000 => 28.5 + (anio - 1980) * 0.65,
                _ => 41.5 + (anio - 2000) * 0.75
            };
            var numero = (int)(millones * 1_000_000) + rnd.Next(0, 600_000);
            return Math.Clamp(numero, 3_000_000, 62_000_000).ToString();
        }

        private static string Normalizar(string texto) => new string(texto.ToLowerInvariant()
            .Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark && char.IsLetter(c))
            .ToArray());

        // --------------------------------------------------------------
        // 2. Estado actual de la base.
        // --------------------------------------------------------------

        public async Task PrepararAsync(CancellationToken ct)
        {
            _profesionales = await _ctx.Profesionales.Where(p => p.Activo).OrderBy(p => p.Id).ToListAsync(ct);
            _especialidadDe = await _ctx.Especialidades.ToDictionaryAsync(e => e.Id, e => e.Nombre, ct);
            _pacientesDemo = await _ctx.Pacientes
                .Where(p => p.Activo && p.Email != null && p.Email.EndsWith(DominioPacientesDemo))
                .OrderBy(p => p.Id).ToListAsync(ct);
            _medicamentos = (await _ctx.Medicamentos.ToListAsync(ct))
                .GroupBy(m => m.Nombre, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            _prestaciones = (await _ctx.Prestaciones.ToListAsync(ct))
                .GroupBy(p => p.Codigo, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            _obras = await _ctx.ObrasSociales.ToDictionaryAsync(o => o.Id, ct);
            _bloqueos = await _ctx.BloqueosAgenda.AsNoTracking().ToListAsync(ct);

            var desde = Utc(_hoy.AddDays(-7 * SemanasDeHistoria - 7), 0, 0);
            var turnos = await _ctx.Turnos.AsNoTracking()
                .Where(t => t.FechaHora >= desde)
                .Select(t => new { t.ProfesionalId, t.PacienteId, t.FechaHora })
                .ToListAsync(ct);
            foreach (var t in turnos)
            {
                var dia = DateOnly.FromDateTime(Local(t.FechaHora));
                _diasConAgenda.Add((t.ProfesionalId, dia));
                _pacienteOcupado.Add((t.PacienteId, dia));
            }

            // Qué le diagnosticó cada profesional a cada paciente la última vez:
            // la próxima consulta puede ser el control de eso mismo.
            var porDiagnostico = Plantillas.Values.SelectMany(x => x)
                .GroupBy(x => x.Diagnostico).ToDictionary(x => x.Key, x => x.First());
            var ultimas = await _ctx.ConsultasMedicas.AsNoTracking()
                .Where(c => c.Diagnostico != null)
                .OrderBy(c => c.Fecha)
                .Select(c => new { c.PacienteId, c.ProfesionalId, c.Diagnostico })
                .ToListAsync(ct);
            foreach (var c in ultimas)
                if (porDiagnostico.TryGetValue(c.Diagnostico!, out var tpl))
                    _ultimaPlantilla[(c.PacienteId, c.ProfesionalId)] = tpl;

            foreach (var v in await _ctx.Turnos.GroupBy(t => t.PacienteId).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct))
                _visitas[v.Key] = v.N;
        }

        private string EspecialidadDe(Profesional p) =>
            _especialidadDe.TryGetValue(p.EspecialidadId, out var e) ? e : "Clínica Médica";

        private bool Bloqueado(Profesional p, DateTime inicioUtc) =>
            _bloqueos.Any(b => b.ProfesionalId == p.Id && b.FechaHoraInicio <= inicioUtc && b.FechaHoraFin > inicioUtc);

        private static bool EsLaborable(DateOnly d) =>
            d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !Feriados.Contains(d);

        // --------------------------------------------------------------
        // 3. Agenda: rellena los días que todavía no tienen turnos.
        // --------------------------------------------------------------

        public async Task<int> CompletarAgendaAsync(CancellationToken ct)
        {
            if (_pacientesDemo.Count == 0) return 0;

            var nuevos = new List<Turno>();
            var desde = _hoy.AddDays(-7 * SemanasDeHistoria);
            var hasta = _hoy.AddDays(7 * SemanasHaciaAdelante);

            for (var dia = desde; dia <= hasta; dia = dia.AddDays(1))
            {
                if (!EsLaborable(dia)) continue;

                foreach (var prof in _profesionales)
                {
                    if (!Horarios.TryGetValue(prof.Matricula, out var franjas)) continue;
                    if (_diasConAgenda.Contains((prof.Id, dia))) continue;

                    var franjasDelDia = franjas.Where(f => f.Dias.Contains(dia.DayOfWeek)).ToList();
                    if (franjasDelDia.Count == 0) continue;

                    // Ocupación: alta en el pasado y en los próximos días, más baja
                    // a medida que la fecha se aleja (todavía no se pidieron).
                    int diasAdelante = dia.DayNumber - _hoy.DayNumber;
                    double ocupacion = diasAdelante <= 0 ? 0.42
                        : diasAdelante <= 3 ? 0.5
                        : Math.Max(0.12, 0.45 - diasAdelante * 0.012);

                    bool pediatria = EspecialidadDe(prof) == "Pediatría";
                    foreach (var (_, desdeH, hastaH) in franjasDelDia)
                    {
                        for (int min = desdeH * 60; min < hastaH * 60; min += MinutosPorTurno)
                        {
                            if (_rnd.NextDouble() > ocupacion) continue;
                            var inicio = Utc(dia, min / 60, min % 60);
                            if (Bloqueado(prof, inicio)) continue;

                            var paciente = ElegirPaciente(prof, pediatria, dia);
                            if (paciente == null) continue;

                            var turno = new Turno
                            {
                                PacienteId = paciente.Id,
                                ProfesionalId = prof.Id,
                                ObraSocialId = paciente.ObraSocialId ?? ParticularId(),
                                FechaHora = inicio,
                                Estado = EstadosTurno.Confirmado,
                                Confirmado = true,
                                Paciente = paciente,
                                Profesional = prof
                            };
                            // Se pidió entre 2 y 20 días antes, por recepción.
                            var pedido = inicio.AddDays(-_rnd.Next(2, 21)).AddHours(-_rnd.Next(0, 6));
                            if (pedido > DateTime.UtcNow) pedido = DateTime.UtcNow.AddHours(-_rnd.Next(1, 30));
                            Registrar(turno, pedido, CorreosDemo.Recepcion);

                            if (diasAdelante > 0 && _rnd.NextDouble() < 0.25)
                            {
                                turno.Estado = EstadosTurno.Solicitado;
                                turno.Confirmado = false;
                            }
                            nuevos.Add(turno);
                            _pacienteOcupado.Add((paciente.Id, dia));
                            _visitas[paciente.Id] = _visitas.GetValueOrDefault(paciente.Id) + 1;
                        }
                    }
                    _diasConAgenda.Add((prof.Id, dia));
                }
            }

            if (nuevos.Count == 0) return 0;

            _ctx.Turnos.AddRange(nuevos);
            await _ctx.SaveChangesAsync(ct);

            // Los turnos de días anteriores se cierran (atendidos o cancelados)
            // y los futuros dejan su correo de reserva y confirmación.
            var correos = new List<EmailLog>();
            foreach (var t in nuevos)
            {
                var pedido = _pendientesDeOrigen.First(p => ReferenceEquals(p.Entidad, t)).Fecha;
                if (EsDeDiaAnterior(t))
                {
                    Cerrar(t, correos);
                }
                else
                {
                    correos.Add(Correo(t, EventoNotificacion.TurnoCreado, pedido.AddMinutes(1), CorreosDemo.Recepcion));
                    if (t.Confirmado)
                        correos.Add(Correo(t, EventoNotificacion.TurnoConfirmado, pedido.AddHours(_rnd.Next(1, 24)), CorreosDemo.Recepcion));
                }
            }
            _ctx.EmailLogs.AddRange(correos.Where(c => c.FechaEnvio <= DateTime.UtcNow));
            await _ctx.SaveChangesAsync(ct);
            return nuevos.Count;
        }

        private int ParticularId() =>
            _obras.Values.FirstOrDefault(o => o.Codigo == CodigoParticular)?.Id ?? _obras.Keys.First();

        private Paciente? ElegirPaciente(Profesional prof, bool pediatria, DateOnly dia)
        {
            var candidatos = _pacientesDemo.Where(p =>
            {
                int edad = dia.Year - p.FechaNacimiento.Year;
                return (pediatria ? edad < 15 : edad >= 15) && !_pacienteOcupado.Contains((p.Id, dia));
            }).ToList();
            if (candidatos.Count == 0) return null;

            // Mitad de las veces vuelve un paciente que ya atendió (controles);
            // el resto, quien menos turnos tiene: la carga se reparte.
            var conocidos = candidatos.Where(p => _ultimaPlantilla.ContainsKey((p.Id, prof.Id))).ToList();
            if (conocidos.Count > 0 && _rnd.NextDouble() < 0.35)
                return conocidos[_rnd.Next(conocidos.Count)];

            return candidatos
                .OrderBy(p => _visitas.GetValueOrDefault(p.Id) + _rnd.NextDouble() * 3)
                .First();
        }

        private bool EsDeDiaAnterior(Turno t) => DateOnly.FromDateTime(Local(t.FechaHora)) < _hoy;

        // --------------------------------------------------------------
        // 4. Cierre: un turno de un día que ya pasó se atendió o se canceló.
        // --------------------------------------------------------------

        /// <summary>
        /// Una versión anterior de la siembra daba turnos en sábado y domingo.
        /// Los de pacientes de demostración que siguen abiertos pasan al lunes
        /// siguiente, a la misma hora.
        /// </summary>
        /// <summary>
        /// Mueve los turnos abiertos de pacientes de demostración que caen en un
        /// día sin atención al siguiente día hábil, en el primer horario libre
        /// para el médico y para el paciente desde la misma hora (06/12: antes los
        /// movía a la misma hora sin mirar y quedaban dos turnos superpuestos).
        /// También corrige superposiciones que hayan quedado de antes.
        /// </summary>
        public async Task ReprogramarFinesDeSemanaAsync(CancellationToken ct)
        {
            var desde = Utc(_hoy, 0, 0);
            var futuros = await _ctx.Turnos
                .Include(t => t.Paciente)
                .Where(t => t.Estado != EstadosTurno.Cancelado && t.FechaHora >= desde)
                .OrderBy(t => t.Id)
                .ToListAsync(ct);
            bool EsDemo(Turno t) => t.Paciente?.Email != null && t.Paciente.Email.EndsWith(DominioPacientesDemo);
            bool Abierto(Turno t) => t.Estado != EstadosTurno.Atendido && t.Estado != EstadosTurno.Ausente;

            var cambiados = 0;
            foreach (var t in futuros.Where(t => EsDemo(t) && Abierto(t)))
            {
                var local = Local(t.FechaHora);
                var dia = DateOnly.FromDateTime(local);
                bool choca = futuros.Any(o => o.Id != t.Id && o.FechaHora == t.FechaHora
                                              && (o.ProfesionalId == t.ProfesionalId || o.PacienteId == t.PacienteId)
                                              && o.Id < t.Id);
                if (EsLaborable(dia) && !choca) continue;

                // Primer horario libre: mismo día (si es hábil) o siguientes, desde la misma hora.
                DateTime? nuevo = null;
                for (int k = 0; k < 15 && nuevo == null; k++)
                {
                    var d = dia.AddDays(k);
                    if (!EsLaborable(d)) continue;
                    foreach (var h in AgendaClinica.HorariosDelDia())
                    {
                        if (k == 0 && h < local.TimeOfDay) continue;
                        var candidato = Utc(d, h.Hours, h.Minutes);
                        if (candidato <= DateTime.UtcNow) continue;
                        bool ocupado = futuros.Any(o => o.Id != t.Id && o.FechaHora == candidato
                                                        && (o.ProfesionalId == t.ProfesionalId || o.PacienteId == t.PacienteId));
                        bool bloqueado = _bloqueos.Any(b => b.ProfesionalId == t.ProfesionalId
                                                            && candidato < b.FechaHoraFin && candidato + AgendaClinica.Duracion > b.FechaHoraInicio);
                        if (!ocupado && !bloqueado) { nuevo = candidato; break; }
                    }
                }
                if (nuevo == null) continue;
                t.FechaHora = nuevo.Value;
                Registrar(t, DateTime.UtcNow.AddMinutes(-5), CorreosDemo.Recepcion);
                cambiados++;
            }
            if (cambiados > 0) await _ctx.SaveChangesAsync(ct);
        }

        public async Task<int> CerrarTurnosVencidosAsync(CancellationToken ct)
        {
            var inicioHoy = Utc(_hoy, 0, 0);
            var abiertos = await _ctx.Turnos
                .Include(t => t.Paciente)
                .Include(t => t.Profesional)
                .Include(t => t.ConsultaMedica)
                .Where(t => t.FechaHora < inicioHoy
                            && t.Estado != EstadosTurno.Atendido && t.Estado != EstadosTurno.Cancelado
                            && t.Paciente!.Email != null && t.Paciente.Email.EndsWith(DominioPacientesDemo))
                .ToListAsync(ct);
            if (abiertos.Count == 0) return 0;

            var correos = new List<EmailLog>();
            foreach (var t in abiertos) Cerrar(t, correos);
            _ctx.EmailLogs.AddRange(correos.Where(c => c.FechaEnvio <= DateTime.UtcNow));
            await _ctx.SaveChangesAsync(ct);
            return abiertos.Count;
        }

        private void Cerrar(Turno t, List<EmailLog> correos)
        {
            var prof = t.Profesional ?? _profesionales.First(p => p.Id == t.ProfesionalId);
            var paciente = t.Paciente ?? _pacientesDemo.First(p => p.Id == t.PacienteId);
            bool reciente = (DateTime.UtcNow - t.FechaHora).TotalDays <= 35;

            if (t.ConsultaMedica == null && _rnd.NextDouble() < 0.09)
            {
                t.Estado = EstadosTurno.Cancelado;
                t.Confirmado = false;
                var cuando = t.FechaHora.AddDays(-_rnd.Next(0, 3)).AddHours(-_rnd.Next(2, 20));
                Registrar(t, cuando, CorreosDemo.Recepcion);
                if (reciente) correos.Add(Correo(t, EventoNotificacion.TurnoCancelado, cuando.AddMinutes(1), CorreosDemo.Recepcion));
                return;
            }

            // Algunos pacientes no vienen: recepción los marca ausentes al rato del turno.
            if (t.ConsultaMedica == null && _rnd.NextDouble() < 0.05)
            {
                t.Estado = EstadosTurno.Ausente;
                Registrar(t, t.FechaHora.AddMinutes(_rnd.Next(30, 90)), CorreosDemo.Recepcion);
                return;
            }

            t.Estado = EstadosTurno.Atendido;
            t.Confirmado = true;
            var horaConsulta = t.FechaHora.AddMinutes(_rnd.Next(3, 25));
            Registrar(t, horaConsulta, CorreosDemo.Medico);

            if (reciente)
            {
                correos.Add(Correo(t, EventoNotificacion.TurnoConfirmado, t.FechaHora.AddDays(-_rnd.Next(3, 9)), CorreosDemo.Recepcion));
                correos.Add(Correo(t, EventoNotificacion.RecordatorioTurno, t.FechaHora.AddHours(-24), CorreosDemo.Recepcion));
            }

            if (t.ConsultaMedica != null) return;

            var especialidad = EspecialidadDe(prof);
            var opciones = Plantillas.TryGetValue(especialidad, out var ps) ? ps : Plantillas["Clínica Médica"];
            bool control = _ultimaPlantilla.TryGetValue((paciente.Id, prof.Id), out var anterior) && _rnd.NextDouble() < 0.6;
            var tpl = control ? anterior! : opciones[_rnd.Next(opciones.Length)];
            _ultimaPlantilla[(paciente.Id, prof.Id)] = tpl;

            var consulta = new ConsultaMedica
            {
                PacienteId = paciente.Id,
                ProfesionalId = prof.Id,
                Turno = t,
                Fecha = horaConsulta,
                MotivoConsulta = control ? $"Control: {tpl.Diagnostico.ToLowerInvariant()}" : tpl.Motivo,
                Diagnostico = tpl.Diagnostico,
                Evolucion = control ? tpl.EvolucionControl : tpl.Evolucion,
                Indicaciones = tpl.Indicaciones,
                Observaciones = tpl.Observaciones
            };
            t.ConsultaMedica = consulta;
            _ctx.ConsultasMedicas.Add(consulta);
            Registrar(consulta, horaConsulta, CorreosDemo.Medico);
            if (reciente) correos.Add(Correo(t, EventoNotificacion.ResumenConsulta, horaConsulta.AddMinutes(1), CorreosDemo.Medico));

            // Receta cuando corresponde (en un control, a veces solo se sigue igual).
            var meds = tpl.Medicamentos.Where(m => _medicamentos.ContainsKey(m.Nombre)).ToList();
            if (meds.Count > 0 && (!control || _rnd.NextDouble() < 0.5))
            {
                var receta = new Prescripcion
                {
                    ConsultaMedica = consulta,
                    PacienteId = paciente.Id,
                    ProfesionalId = prof.Id,
                    Fecha = horaConsulta.AddMinutes(2),
                    Observaciones = tpl.Indicaciones,
                    Detalles = meds.Select(m => new PrescripcionDetalle
                    {
                        MedicamentoId = _medicamentos[m.Nombre].Id,
                        Dosis = m.Dosis, Frecuencia = m.Frecuencia, Duracion = m.Duracion, Indicaciones = m.Indicaciones
                    }).ToList()
                };
                _ctx.Prescripciones.Add(receta);
                Registrar(receta, receta.Fecha, CorreosDemo.Medico);
                foreach (var d in receta.Detalles) Registrar(d, receta.Fecha, CorreosDemo.Medico);
                if (reciente) correos.Add(Correo(t, EventoNotificacion.NuevaPrescripcion, receta.Fecha.AddMinutes(1), CorreosDemo.Medico));
            }

            // Facturación de la atención: consulta y, a veces, el estudio.
            // La consulta es la de la especialidad del profesional (06/12).
            if (_rnd.NextDouble() < 0.7
                && (_prestaciones.TryGetValue(CatalogoPrestaciones.ConsultaDe(especialidad), out var consultaPrest)
                    || _prestaciones.TryGetValue(CatalogoPrestaciones.ConsultaGeneral, out consultaPrest)))
            {
                var detalles = new List<FacturaDetalle>
                {
                    new() { PrestacionId = consultaPrest.Id, Cantidad = 1, PrecioUnitario = consultaPrest.ImporteBase, Subtotal = consultaPrest.ImporteBase }
                };
                // A veces se suma una práctica propia de la especialidad.
                if (!control && _rnd.NextDouble() < 0.3
                    && CatalogoPrestaciones.PracticasPorEspecialidad.TryGetValue(especialidad, out var practicas))
                {
                    var codigo = practicas[_rnd.Next(practicas.Length)];
                    if (_prestaciones.TryGetValue(codigo, out var practica))
                        detalles.Add(new() { PrestacionId = practica.Id, Cantidad = 1, PrecioUnitario = practica.ImporteBase, Subtotal = practica.ImporteBase });
                }
                var estudio = tpl.Estudio switch
                {
                    "ECG" => "ECG", "RX" => "RX-TORAX", "LAB" => "LAB-COMP", _ => null
                };
                if (estudio != null && !control && _rnd.NextDouble() < 0.6 && _prestaciones.TryGetValue(estudio, out var pe)
                    && detalles.All(d => d.PrestacionId != pe.Id))
                    detalles.Add(new() { PrestacionId = pe.Id, Cantidad = 1, PrecioUnitario = pe.ImporteBase, Subtotal = pe.ImporteBase });

                var fecha = horaConsulta.AddMinutes(_rnd.Next(20, 90));
                var factura = new Factura
                {
                    PacienteId = paciente.Id,
                    // La factura nace del turno atendido (H-41).
                    Turno = t,
                    ObraSocialId = t.ObraSocialId,
                    Fecha = fecha,
                    Estado = "Pendiente",
                    Observaciones = $"Atención con {prof.Nombre} {prof.Apellido} ({especialidad})",
                    Detalles = detalles,
                    Total = detalles.Sum(d => d.Subtotal)
                };

                double dias = (DateTime.UtcNow - fecha).TotalDays;
                double azar = _rnd.NextDouble();
                string[] medios = ["Efectivo", "Tarjeta Débito", "Tarjeta Crédito", "Transferencia"];
                if (azar < (dias > 30 ? 0.88 : 0.55))
                {
                    factura.Pagos.Add(new Pago { Fecha = fecha.AddMinutes(5), MedioPago = medios[_rnd.Next(medios.Length)], Importe = factura.Total, Observaciones = "Pago total" });
                    factura.Estado = "Pagada";
                }
                else if (azar < (dias > 30 ? 0.97 : 0.78))
                {
                    var parcial = Math.Round(factura.Total / 2, 2);
                    factura.Pagos.Add(new Pago { Fecha = fecha.AddMinutes(5), MedioPago = medios[_rnd.Next(medios.Length)], Importe = parcial, Observaciones = "Pago a cuenta" });
                    factura.Estado = "Pago Parcial";
                }

                _ctx.Facturas.Add(factura);
                Registrar(factura, fecha, CorreosDemo.Facturacion);
                foreach (var d in detalles) Registrar(d, fecha, CorreosDemo.Facturacion);
                foreach (var pg in factura.Pagos) Registrar(pg, pg.Fecha, CorreosDemo.Facturacion);
            }
        }

        // --------------------------------------------------------------
        // 5. Hoy: lo que ya pasó se atendió, hay alguien en consulta y gente esperando.
        // --------------------------------------------------------------

        public async Task AnimarJornadaDeHoyAsync(CancellationToken ct)
        {
            if (!EsLaborable(_hoy)) return;

            var inicio = Utc(_hoy, 0, 0);
            var fin = inicio.AddDays(1);
            var deHoy = await _ctx.Turnos
                .Include(t => t.Paciente)
                .Include(t => t.Profesional)
                .Include(t => t.ConsultaMedica)
                .Where(t => t.FechaHora >= inicio && t.FechaHora < fin
                            && t.Estado != EstadosTurno.Atendido && t.Estado != EstadosTurno.Cancelado
                            && t.Paciente!.Email != null && t.Paciente.Email.EndsWith(DominioPacientesDemo))
                .OrderBy(t => t.FechaHora)
                .ToListAsync(ct);
            if (deHoy.Count == 0) return;

            var ahora = DateTime.UtcNow;
            var enAtencion = new HashSet<int>(await _ctx.Turnos
                .Where(t => t.FechaHora >= inicio && t.FechaHora < fin && t.Estado == EstadosTurno.EnAtencion)
                .Select(t => t.ProfesionalId).ToListAsync(ct));
            var correos = new List<EmailLog>();

            foreach (var t in deHoy)
            {
                var minutos = (t.FechaHora - ahora).TotalMinutes;
                bool pendiente = t.Estado is EstadosTurno.Confirmado or EstadosTurno.Solicitado;
                if (minutos < -40)
                {
                    Cerrar(t, correos);
                }
                else if (!pendiente)
                {
                    // Ya lo movió alguien (sala de espera, consulta): no se toca.
                    if (t.Estado == EstadosTurno.EnAtencion) enAtencion.Add(t.ProfesionalId);
                }
                else if (minutos < 0 && !enAtencion.Contains(t.ProfesionalId))
                {
                    t.Estado = EstadosTurno.EnAtencion;
                    t.Confirmado = true;
                    enAtencion.Add(t.ProfesionalId);
                    Registrar(t, t.FechaHora.AddMinutes(2), CorreosDemo.Medico);
                }
                else if (minutos < 60)
                {
                    t.Estado = EstadosTurno.EnEspera;
                    t.Confirmado = true;
                    Registrar(t, ahora.AddMinutes(-_rnd.Next(2, 20)), CorreosDemo.Recepcion);
                }
            }
            _ctx.EmailLogs.AddRange(correos.Where(c => c.FechaEnvio <= DateTime.UtcNow));
            await _ctx.SaveChangesAsync(ct);
        }

        /// <summary>
        /// La cuenta de demostración del rol Médico (la Dra. Martínez) tiene que
        /// tener a quién atender a cualquier hora en que se muestre el sistema:
        /// su agenda es de mañana y la defensa es a la tarde. Si hoy es hábil y
        /// no le queda nadie por atender, se le dan hasta tres sobreturnos de
        /// pacientes de demostración: los de un horario que ya pasó están en la
        /// sala de espera y los demás, confirmados por delante. Siempre dentro del
        /// horario de la clínica (8 a 20) y sin pisar otros turnos ni bloqueos.
        /// </summary>
        public async Task AsegurarPacientesDeLaMedicaAsync(CancellationToken ct)
        {
            if (!EsLaborable(_hoy)) return;
            var medica = _profesionales.FirstOrDefault(p => p.Email == CorreosDemo.Medico);
            if (medica == null) return;

            var inicio = Utc(_hoy, 0, 0);
            var fin = inicio.AddDays(1);
            var deHoy = await _ctx.Turnos
                .Where(t => t.ProfesionalId == medica.Id && t.FechaHora >= inicio && t.FechaHora < fin
                            && t.Estado != EstadosTurno.Cancelado)
                .ToListAsync(ct);
            var porAtender = deHoy.Count(t => t.Estado is EstadosTurno.Solicitado or EstadosTurno.Confirmado or EstadosTurno.EnEspera);
            if (porAtender >= 2) return;

            // Horarios de media hora en media hora, a 30 minutos o más de cualquier
            // otro turno de la médica (la misma regla que aplica TurnoService).
            var libres = new List<DateTime>();
            // El último turno empieza 19:30 (AgendaClinica.UltimoInicio): termina al cierre.
            for (int min = 8 * 60; min < 20 * 60; min += MinutosPorTurno)
            {
                var h = Utc(_hoy, min / 60, min % 60);
                if (deHoy.Any(t => Math.Abs((t.FechaHora - h).TotalMinutes) < MinutosPorTurno)) continue;
                if (Bloqueado(medica, h)) continue;
                libres.Add(h);
            }

            var ahora = DateTime.UtcNow;
            var porDelante = libres.Where(h => h > ahora).Take(2).ToList();
            var yaLlegaron = libres.Where(h => h <= ahora).OrderByDescending(h => h).Take(3 - porDelante.Count);
            var horarios = yaLlegaron.Concat(porDelante).OrderBy(h => h).ToList();
            if (horarios.Count == 0) return;

            var nuevos = new List<Turno>();
            foreach (var h in horarios)
            {
                var paciente = ElegirPaciente(medica, EspecialidadDe(medica) == "Pediatría", _hoy);
                if (paciente == null) break;
                bool llego = h <= ahora;
                var turno = new Turno
                {
                    PacienteId = paciente.Id,
                    ProfesionalId = medica.Id,
                    ObraSocialId = paciente.ObraSocialId ?? ParticularId(),
                    FechaHora = h,
                    Estado = llego ? EstadosTurno.EnEspera : EstadosTurno.Confirmado,
                    Confirmado = true,
                    Paciente = paciente,
                    Profesional = medica
                };
                // Sobreturno pedido por recepción más temprano en el día (o el día
                // anterior, si la consulta es a primera hora).
                var pedido = h.AddHours(-_rnd.Next(3, 8));
                if (pedido > ahora) pedido = ahora.AddMinutes(-_rnd.Next(30, 120));
                Registrar(turno, pedido, CorreosDemo.Recepcion);
                nuevos.Add(turno);
                _pacienteOcupado.Add((paciente.Id, _hoy));
            }
            if (nuevos.Count == 0) return;
            _ctx.Turnos.AddRange(nuevos);
            await _ctx.SaveChangesAsync(ct);
        }

        // --------------------------------------------------------------
        // 6. Liquidaciones de los meses ya cerrados (el mes en curso queda para
        //    liquidarlo en vivo durante la demostración).
        // --------------------------------------------------------------

        public async Task<int> LiquidarMesesCerradosAsync(CancellationToken ct)
        {
            var creadas = 0;
            var primerMes = new DateOnly(_hoy.Year, _hoy.Month, 1).AddMonths(-3);
            for (var mes = primerMes; mes < new DateOnly(_hoy.Year, _hoy.Month, 1); mes = mes.AddMonths(1))
            {
                var desde = DateTime.SpecifyKind(mes.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
                var hasta = DateTime.SpecifyKind(mes.AddMonths(1).AddDays(-1).ToDateTime(new TimeOnly(23, 59, 59)), DateTimeKind.Utc);

                foreach (var prof in _profesionales)
                {
                    if (await _ctx.Liquidaciones.AnyAsync(l => l.ProfesionalId == prof.Id && l.PeriodoDesde <= hasta && l.PeriodoHasta >= desde, ct))
                        continue;

                    // Mismo cálculo que LiquidacionService: honorario por obra social.
                    var codigos = await _ctx.Turnos
                        .Where(t => t.ProfesionalId == prof.Id && t.FechaHora >= desde && t.FechaHora <= hasta
                                    && (t.Estado == EstadosTurno.Atendido || t.ConsultaMedica != null))
                        .Select(t => t.ObraSocial!.Codigo)
                        .ToListAsync(ct);
                    if (codigos.Count == 0) continue;

                    var total = codigos.Sum(c => TarifasHonorarios.HonorarioPorConsulta(c)); // la misma tabla que LiquidacionService

                    var creada = DateTime.SpecifyKind(mes.AddMonths(1).ToDateTime(new TimeOnly(13, 0)), DateTimeKind.Utc).AddDays(_rnd.Next(1, 5));
                    // Los primeros días del mes la fecha sorteada podía caer en el
                    // futuro (se vio una liquidación "del 05/12" el 02/12): nada de
                    // la demostración puede tener fecha posterior a ahora.
                    var ahora = DateTime.UtcNow;
                    if (creada > ahora) creada = ahora.AddMinutes(-_rnd.Next(5, 120));
                    var liq = new Liquidacion
                    {
                        ProfesionalId = prof.Id,
                        PeriodoDesde = desde,
                        PeriodoHasta = DateTime.SpecifyKind(hasta.Date, DateTimeKind.Utc),
                        Total = total,
                        Estado = "Liquidada",
                        FechaCreacion = creada
                    };
                    _ctx.Liquidaciones.Add(liq);
                    Registrar(liq, creada, CorreosDemo.Facturacion);
                    creadas++;
                }
            }
            if (creadas > 0) await _ctx.SaveChangesAsync(ct);
            return creadas;
        }

        // --------------------------------------------------------------
        // 7. Auditoría: cada registro con la fecha y el usuario de la operación.
        //    Sin esto, toda la carga aparecería hecha por "sistema" en un instante.
        // --------------------------------------------------------------

        public async Task AjustarAuditoriaAsync(int ultimoIdAnterior, CancellationToken ct)
        {
            foreach (var (entidad, fecha, usuario) in _pendientesDeOrigen)
            {
                var entry = _ctx.Entry(entidad);
                var tabla = entry.Metadata.GetTableName();
                var id = entry.Property("Id").CurrentValue?.ToString();
                if (tabla == null || id == null) continue;
                // El último registro de una entidad es el que manda (un turno se
                // crea en recepción y lo cierra el médico).
                _origen[(tabla, id)] = (fecha, usuario);
            }

            var tablaCorreos = _ctx.Model.FindEntityType(typeof(EmailLog))?.GetTableName();
            var nuevas = await _ctx.Auditorias.Where(a => a.Id > ultimoIdAnterior && a.UsuarioEmail == "sistema").ToListAsync(ct);
            foreach (var a in nuevas.OrderBy(a => a.Id))
            {
                if (a.Tabla == tablaCorreos)
                {
                    // Los correos los registra el propio sistema, en el momento del envío.
                    continue;
                }
                if (!_origen.TryGetValue((a.Tabla, a.ClavePrimaria), out var o))
                {
                    // Carga de catálogos y correcciones de la propia demostración:
                    // las hace el administrador al poner en marcha el sistema.
                    o = (InicioDeLaHistoria.AddSeconds(a.Id % 3600), CorreosDemo.Administrador);
                }

                a.Fecha = o.Fecha;
                a.UsuarioEmail = o.Usuario;
            }

            // El alta de un turno la hace recepción en la fecha del pedido, aunque
            // después lo haya cerrado el médico.
            foreach (var (entidad, fecha, usuario) in _pendientesDeOrigen.Where(p => p.Entidad is Turno))
            {
                var id = _ctx.Entry(entidad).Property("Id").CurrentValue?.ToString();
                var alta = nuevas.FirstOrDefault(a => a.ClavePrimaria == id && a.Accion == "CREAR" && a.Tabla == _ctx.Entry(entidad).Metadata.GetTableName());
                if (alta != null && usuario == CorreosDemo.Recepcion && fecha < alta.Fecha)
                {
                    alta.Fecha = fecha;
                    alta.UsuarioEmail = usuario;
                }
            }

            foreach (var correo in nuevas.Where(a => a.Tabla == tablaCorreos))
            {
                if (int.TryParse(correo.ClavePrimaria, out var idCorreo))
                {
                    var log = _ctx.EmailLogs.Local.FirstOrDefault(e => e.Id == idCorreo);
                    if (log != null) correo.Fecha = log.FechaEnvio;
                }
            }

            if (nuevas.Count > 0) await _ctx.SaveChangesAsync(ct);
        }

        // --------------------------------------------------------------

        private EmailLog Correo(Turno t, string evento, DateTime fechaUtc, string remitente)
        {
            var prof = t.Profesional ?? _profesionales.First(p => p.Id == t.ProfesionalId);
            var paciente = t.Paciente ?? _pacientesDemo.First(p => p.Id == t.PacienteId);
            var datos = new Dictionary<string, string>
            {
                ["PacienteNombre"] = $"{paciente.Nombre} {paciente.Apellido}",
                ["ProfesionalNombre"] = $"{prof.Nombre} {prof.Apellido}",
                ["Especialidad"] = EspecialidadDe(prof),
                ["FechaHora"] = Local(t.FechaHora).ToString("dd/MM/yyyy HH:mm"),
                ["HorasRestantes"] = "24",
                ["UrlPortal"] = _urlPortal
            };
            var (asunto, cuerpo) = PlantillasEmail.Generar(evento, datos);
            return new EmailLog
            {
                Destinatario = paciente.Email!,
                Remitente = remitente == CorreosDemo.Medico || remitente == CorreosDemo.Recepcion ? remitente : null,
                Asunto = asunto,
                Cuerpo = cuerpo,
                FechaEnvio = DateTime.SpecifyKind(fechaUtc, DateTimeKind.Utc),
                Origen = OrigenNotificacion.Sistema,
                Evento = evento,
                Turno = t,
                Estado = EstadoNotificacion.Enviado
            };
        }
    }
}
