using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Vitalis.Domain.Constants;
using Vitalis.Domain.Entities;
using Vitalis.Infrastructure.Data;

namespace Vitalis.Infrastructure.Persistence;

/// <summary>
/// Las casillas del personal de la demostración. Son casillas reales del
/// dominio del consultorio, una por sector, cada una con su propia contraseña
/// en el servicio de correo: así cada sector recibe sus correos (por ejemplo,
/// el enlace para recuperar la contraseña) y nadie lee los de otro.
/// </summary>
public static class CorreosDemo
{
    public const string Administrador = "admin@vitalis-salud.com";
    public const string Medico = "medicos@vitalis-salud.com";
    public const string Recepcion = "recepcion@vitalis-salud.com";
    public const string Facturacion = "facturacion@vitalis-salud.com";

    /// <summary>Las direcciones que usaba el personal antes (dominio de prueba
    /// .local, sin casillas reales) y la casilla del sector que las reemplaza.</summary>
    public static readonly IReadOnlyList<(string Anterior, string Nueva)> Anteriores =
    [
        ("admin@vitalis.local", Administrador),
        ("lmartinez@vitalis.local", Medico),
        ("recepcion@vitalis.local", Recepcion),
        ("facturacion@vitalis.local", Facturacion),
    ];
}


public static class DbSeeder
{
    /// <summary>
    /// Una base creada antes de la sectorización tiene al personal con las
    /// direcciones .local. Se les cambia el correo por la casilla de su
    /// sector, sin tocar contraseñas, roles ni nada más: los datos cargados
    /// se conservan. La ficha de la Dra. Martínez (profesional) también pasa a
    /// la casilla de los médicos. Si la casilla nueva ya existe, no se toca.
    /// </summary>
    private static async Task PasarPersonalACasillasDelDominioAsync(
        VitalisDbContext context, ILogger logger, CancellationToken cancellationToken)
    {
        var cambios = 0;
        foreach (var (anterior, nueva) in CorreosDemo.Anteriores)
        {
            var usuario = await context.Usuarios.FirstOrDefaultAsync(u => u.Email == anterior, cancellationToken);
            if (usuario != null && !await context.Usuarios.AnyAsync(u => u.Email == nueva, cancellationToken))
            {
                usuario.Email = nueva;
                cambios++;
            }

            var profesional = await context.Profesionales.FirstOrDefaultAsync(p => p.Email == anterior, cancellationToken);
            if (profesional != null)
            {
                profesional.Email = nueva;
                cambios++;
            }
        }

        if (cambios > 0)
        {
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Personal de demostración pasado a las casillas del dominio ({Cambios} cambios).", cambios);
        }
    }

    /// <param name="datosDemo">
    /// true: carga los usuarios de prueba con contraseñas conocidas y los datos
    /// de demostración (turnos, consultas, facturas). Solo para desarrollo y
    /// para la demo de la defensa.
    /// false: carga únicamente los roles y, si se configuró, un administrador
    /// inicial con la contraseña que se indique en Semilla:AdminPassword.
    /// </param>
    public static async Task SeedAsync(
        VitalisDbContext context,
        ILogger logger,
        bool datosDemo = true,
        IConfiguration? configuracion = null,
        CancellationToken cancellationToken = default)
    {
        if (context.Database.IsRelational())
        {
            await context.Database.MigrateAsync(cancellationToken);
        }

        if (!await context.Roles.AnyAsync(cancellationToken))
        {
            var roles = Roles.Todos.Select(nombre => new Rol
            {
                Nombre = nombre,
                Descripcion = $"Rol {nombre}"
            }).ToList();

            context.Roles.AddRange(roles);
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Roles iniciales creados.");
        }

        // Roles que se agregaron después de la primera siembra (ej.: Paciente,
        // si la base se creó cuando todavía no se usaba).
        var rolesExistentes = await context.Roles.Select(r => r.Nombre).ToListAsync(cancellationToken);
        var faltantes = Roles.Todos.Except(rolesExistentes).ToList();
        if (faltantes.Count > 0)
        {
            context.Roles.AddRange(faltantes.Select(n => new Rol { Nombre = n, Descripcion = $"Rol {n}" }));
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Roles agregados: {Roles}.", string.Join(", ", faltantes));
        }

        if (!datosDemo)
        {
            await SembrarAdministradorInicialAsync(context, logger, configuracion, cancellationToken);
            return;
        }

        logger.LogWarning("Semilla de DEMOSTRACIÓN activa: se crean usuarios con contraseñas conocidas. No usar en producción.");

        var adminRol = await context.Roles
            .FirstAsync(r => r.Nombre == Roles.Administrador, cancellationToken);
        var medicoRol = await context.Roles
            .FirstAsync(r => r.Nombre == Roles.Medico, cancellationToken);
        var recepRol = await context.Roles
            .FirstAsync(r => r.Nombre == Roles.Recepcionista, cancellationToken);
        var facturacionRol = await context.Roles
            .FirstAsync(r => r.Nombre == Roles.Facturacion, cancellationToken);

        await PasarPersonalACasillasDelDominioAsync(context, logger, cancellationToken);

        bool cambioUsuarios = false;

        if (!await context.Usuarios.AnyAsync(u => u.Email == CorreosDemo.Administrador, cancellationToken))
        {
            context.Usuarios.Add(new Usuario
            {
                Nombre = "Admin",
                Apellido = "Vitalis",
                Email = CorreosDemo.Administrador,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin123!"),
                RolId = adminRol.Id,
                Activo = true,
                FechaCreacion = DateTime.UtcNow
            });
            cambioUsuarios = true;
        }

        if (!await context.Usuarios.AnyAsync(u => u.Email == CorreosDemo.Medico, cancellationToken))
        {
            context.Usuarios.Add(new Usuario
            {
                Nombre = "Laura",
                Apellido = "Martínez",
                Email = CorreosDemo.Medico,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Medico123!"),
                RolId = medicoRol.Id,
                Activo = true,
                FechaCreacion = DateTime.UtcNow
            });
            cambioUsuarios = true;
        }

        if (!await context.Usuarios.AnyAsync(u => u.Email == CorreosDemo.Recepcion, cancellationToken))
        {
            context.Usuarios.Add(new Usuario
            {
                Nombre = "Recepción",
                Apellido = "Vitalis",
                Email = CorreosDemo.Recepcion,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Recepcion123!"),
                RolId = recepRol.Id,
                Activo = true,
                FechaCreacion = DateTime.UtcNow
            });
            cambioUsuarios = true;
        }

        // El rol Facturacion existe en el modelo de seguridad y gobierna tres
        // pantallas —Facturacion, Liquidaciones y Prestaciones— pero no habia
        // ninguna cuenta con ese rol: solo podia recorrerse como administrador,
        // de modo que la matriz de autorizacion no era demostrable por completo.
        if (!await context.Usuarios.AnyAsync(u => u.Email == CorreosDemo.Facturacion, cancellationToken))
        {
            context.Usuarios.Add(new Usuario
            {
                Nombre = "Facturación",
                Apellido = "Vitalis",
                Email = CorreosDemo.Facturacion,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Facturacion123!"),
                RolId = facturacionRol.Id,
                Activo = true,
                FechaCreacion = DateTime.UtcNow
            });
            cambioUsuarios = true;
        }

        if (cambioUsuarios)
        {
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Usuarios de prueba creados/verificados en la base de datos.");
        }

        // Vincular profesional Laura Martínez con su respectivo usuario si ya existen
        var lauraDoc = await context.Profesionales.FirstOrDefaultAsync(p => p.Email == CorreosDemo.Medico, cancellationToken);
        var lauraUsr = await context.Usuarios.FirstOrDefaultAsync(u => u.Email == CorreosDemo.Medico, cancellationToken);
        if (lauraDoc != null && lauraUsr != null && lauraDoc.UsuarioId != lauraUsr.Id)
        {
            lauraDoc.UsuarioId = lauraUsr.Id;
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Vínculo de Laura Martínez con su usuario de Medico actualizado.");
        }

        if (!await context.ObrasSociales.AnyAsync(cancellationToken))
        {
            var obras = new List<ObraSocial>
            {
                new() { Nombre = "OSDE", Codigo = "OSDE", Activa = true },
                new() { Nombre = "Swiss Medical", Codigo = "SM", Activa = true },
                new() { Nombre = "Galeno", Codigo = "GAL", Activa = true },
                new() { Nombre = "PAMI", Codigo = "PAMI", Activa = true },
                new() { Nombre = "OSECAC", Codigo = "OSECAC", Activa = true },
                new() { Nombre = "IOMA", Codigo = "IOMA", Activa = true }
            };

            context.ObrasSociales.AddRange(obras);
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Obras Sociales reales iniciales creadas.");
        }

        // "Particular" es la cobertura de quien paga la consulta: un turno lleva la
        // obra social del paciente o esta (AgendaClinica). Sin ella, un paciente sin
        // cobertura no podría sacar turno, así que se asegura aunque el catálogo ya exista.
        if (!await context.ObrasSociales.AnyAsync(o => o.Codigo == AgendaClinica.CodigoParticular, cancellationToken))
        {
            context.ObrasSociales.Add(new ObraSocial { Nombre = "Particular", Codigo = AgendaClinica.CodigoParticular, Activa = true });
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Obra social Particular creada.");
        }

        if (!await context.Especialidades.AnyAsync(cancellationToken))
        {
            var especialidades = new List<Especialidad>
            {
                new() { Nombre = "Clínica Médica", Descripcion = "Atención médica general y primaria" },
                new() { Nombre = "Cardiología", Descripcion = "Prevención y tratamiento de afecciones cardíacas" },
                new() { Nombre = "Pediatría", Descripcion = "Salud y cuidado médico infantil" },
                new() { Nombre = "Dermatología", Descripcion = "Diagnóstico y tratamiento de patologías de la piel" },
                new() { Nombre = "Traumatología", Descripcion = "Lesiones óseas y del sistema locomotor" },
                new() { Nombre = "Oftalmología", Descripcion = "Cuidado y salud ocular" }
            };

            context.Especialidades.AddRange(especialidades);
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Especialidades médicas reales iniciales creadas.");
        }

        if (!await context.Profesionales.AnyAsync(cancellationToken))
        {
            var especialidades = await context.Especialidades.ToListAsync(cancellationToken);
            var admin = await context.Usuarios.FirstAsync(u => u.Email == CorreosDemo.Administrador, cancellationToken);
            var lauraUser = await context.Usuarios.FirstAsync(u => u.Email == CorreosDemo.Medico, cancellationToken);

            var profesionales = new List<Profesional>
            {
                new() { Nombre = "Alejandro", Apellido = "Gómez", Matricula = "MP-1001", Email = "agomez@vitalis.local", Telefono = "1123451001", EspecialidadId = especialidades.First(e => e.Nombre == "Cardiología").Id, UsuarioId = admin.Id, Activo = true },
                new() { Nombre = "Laura", Apellido = "Martínez", Matricula = "MP-1002", Email = CorreosDemo.Medico, Telefono = "1123451002", EspecialidadId = especialidades.First(e => e.Nombre == "Pediatría").Id, UsuarioId = lauraUser.Id, Activo = true },
                new() { Nombre = "Carlos", Apellido = "Sánchez", Matricula = "MP-1003", Email = "csanchez@vitalis.local", Telefono = "1123451003", EspecialidadId = especialidades.First(e => e.Nombre == "Traumatología").Id, UsuarioId = admin.Id, Activo = true },
                new() { Nombre = "Ana", Apellido = "Díaz", Matricula = "MP-1004", Email = "adiaz@vitalis.local", Telefono = "1123451004", EspecialidadId = especialidades.First(e => e.Nombre == "Clínica Médica").Id, UsuarioId = admin.Id, Activo = true },
                new() { Nombre = "Roberto", Apellido = "Fernández", Matricula = "MP-1005", Email = "rfernandez@vitalis.local", Telefono = "1123451005", EspecialidadId = especialidades.First(e => e.Nombre == "Dermatología").Id, UsuarioId = admin.Id, Activo = true }
            };

            context.Profesionales.AddRange(profesionales);
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Profesionales médicos iniciales creados.");
        }

        if (!await context.Pacientes.AnyAsync(cancellationToken))
        {
            var osde = await context.ObrasSociales.FirstAsync(o => o.Codigo == "OSDE", cancellationToken);
            var sm = await context.ObrasSociales.FirstAsync(o => o.Codigo == "SM", cancellationToken);
            var galeno = await context.ObrasSociales.FirstAsync(o => o.Codigo == "GAL", cancellationToken);

            var pacientes = new List<Paciente>
            {
                new() { Nombre = "Sofía", Apellido = "Rodríguez", Dni = "30123456", FechaNacimiento = DateTime.SpecifyKind(new DateTime(1990, 5, 12), DateTimeKind.Utc), Telefono = "1155551001", Email = "sofiar@email.com", Direccion = "Av. Corrientes 1200, CABA", ObraSocialId = osde.Id, NumeroAfiliado = "OSD-001", Activo = true, FechaCreacion = DateTime.UtcNow },
                new() { Nombre = "Mateo", Apellido = "López", Dni = "33456789", FechaNacimiento = DateTime.SpecifyKind(new DateTime(1985, 8, 22), DateTimeKind.Utc), Telefono = "1155551002", Email = "mateol@email.com", Direccion = "Calle Florida 500, CABA", ObraSocialId = sm.Id, NumeroAfiliado = "SM-001", Activo = true, FechaCreacion = DateTime.UtcNow },
                new() { Nombre = "Valentina", Apellido = "Silva", Dni = "28765432", FechaNacimiento = DateTime.SpecifyKind(new DateTime(1995, 2, 3), DateTimeKind.Utc), Telefono = "1155551003", Email = "valentinas@email.com", Direccion = "Av. Santa Fe 800, CABA", ObraSocialId = galeno.Id, NumeroAfiliado = "GAL-001", Activo = true, FechaCreacion = DateTime.UtcNow },
                new() { Nombre = "Lucas", Apellido = "Pérez", Dni = "36123478", FechaNacimiento = DateTime.SpecifyKind(new DateTime(2000, 11, 15), DateTimeKind.Utc), Telefono = "1155551004", Email = "lucasp@email.com", Direccion = "Calle Lavalle 300, CABA", ObraSocialId = osde.Id, NumeroAfiliado = "OSD-002", Activo = true, FechaCreacion = DateTime.UtcNow },
                new() { Nombre = "Emma", Apellido = "González", Dni = "27555666", FechaNacimiento = DateTime.SpecifyKind(new DateTime(1992, 7, 30), DateTimeKind.Utc), Telefono = "1155551005", Email = "emmag@email.com", Direccion = "Av. Rivadavia 2000, CABA", Activo = true, FechaCreacion = DateTime.UtcNow },
                new() { Nombre = "Benjamín", Apellido = "Torres", Dni = "30888999", FechaNacimiento = DateTime.SpecifyKind(new DateTime(1988, 4, 18), DateTimeKind.Utc), Telefono = "1155551006", Email = "benjamint@email.com", Direccion = "Calle Callao 600, CABA", ObraSocialId = sm.Id, NumeroAfiliado = "SM-002", Activo = true, FechaCreacion = DateTime.UtcNow },
                new() { Nombre = "Catalina", Apellido = "Martín", Dni = "32444111", FechaNacimiento = DateTime.SpecifyKind(new DateTime(1998, 9, 25), DateTimeKind.Utc), Telefono = "1155551007", Email = "catalinam@email.com", Direccion = "Av. Belgrano 1500, CABA", Activo = true, FechaCreacion = DateTime.UtcNow }
            };

            context.Pacientes.AddRange(pacientes);
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Pacientes iniciales creados.");
        }

        if (!await context.Turnos.AnyAsync(cancellationToken))
        {
            var pacientes = await context.Pacientes.ToListAsync(cancellationToken);
            var profesionales = await context.Profesionales
                .Include(p => p.Especialidad)
                .ToListAsync(cancellationToken);

            // La plantilla clínica se elige por la especialidad del profesional.
            // Depender de la propiedad de navegación resultó frágil: llegaba nula y
            // el respaldo "Clínica Médica" se aplicaba a todas las consultas, de modo
            // que un cardiólogo terminaba diagnosticando cefalea tensional. Se resuelve
            // por id contra un diccionario propio, que no depende de cómo EF Core
            // rellene las navegaciones.
            var nombreEspecialidadPorId = await context.Especialidades
                .AsNoTracking()
                .ToDictionaryAsync(e => e.Id, e => e.Nombre, cancellationToken);
            var obras = await context.ObrasSociales.ToListAsync(cancellationToken);
            var hoy = DateTime.UtcNow.Date;
            var random = new Random(42);

            var obrasPorPaciente = new Dictionary<int, int>();
            foreach (var p in pacientes)
                obrasPorPaciente[p.Id] = p.ObraSocialId ?? obras[random.Next(obras.Count)].Id;

            var turnos = new List<Turno>();

            // Plantillas de consulta clínicamente coherentes con la especialidad del
            // profesional que atiende el turno. Se proyectan ante un jurado: un
            // cardiólogo no diagnostica una otitis.
            var plantillas = new Dictionary<string, List<(string Motivo, string Diag, string Evo, string Ind, string Obs)>>(StringComparer.OrdinalIgnoreCase)
            {
                ["Cardiología"] = new()
                {
                    ("Control de hipertensión arterial",
                     "Hipertensión arterial grado 1",
                     "Tensión 130/85 mmHg, ritmo regular, sin signos de congestión.",
                     "Enalapril 10 mg cada 12 horas y Amlodipina 5 mg por la mañana. Control en 30 días.",
                     "Laboratorio en ayunas: perfil lipídico y función renal."),
                    ("Palpitaciones ocasionales de semanas",
                     "Extrasístoles supraventriculares benignas",
                     "ECG sin alteraciones significativas, no hay taquiarritmias.",
                     "Reducir cafeína y estrés. Si el perfil lipídico está elevado, Atorvastatina 20 mg por la noche.",
                     "Holter de 24 horas indicado para descartar arritmias."
                    )
                },
                ["Pediatría"] = new()
                {
                    ("Tos y catarro de una semana",
                     "Bronquitis aguda viral",
                     "Buena mecánica ventilatoria, sin dificultad respiratoria.",
                     "Salbutamol aerosol 2 puff cada 6 horas; Amoxicilina 500 mg cada 8 horas por 7 días si persiste; Paracetamol ante fiebre.",
                     "Calendario de vacunación al día."),
                    ("Control de niño sano",
                     "Crecimiento y desarrollo normales",
                     "Percentilos dentro de lo esperado para la edad.",
                     "Continuar con pautas de alimentación y vacunas según el calendario.",
                     "Próximo control en 6 meses."
                    )
                },
                ["Traumatología"] = new()
                {
                    ("Dolor en rodilla al subir escaleras",
                     "Gonalgia por sobreuso / tendinopatía rotuliana",
                     "Sin derrame articular, movilidad conservada.",
                     "Diclofenac 75 mg cada 12 horas por 10 días, reposo relativo y kinesiología.",
                     "Evitar impacto. Reevaluar en 15 días."),
                    ("Esguince de tobillo tras una torcedura",
                     "Esguince de tobillo grado I",
                     "Leve inflamación, sin deformidad ni impotencia funcional.",
                     "Ibuprofeno 400 mg cada 12 horas por 5 días, hielo y compresión.",
                     "Retomar la actividad de forma gradual."
                    )
                },
                ["Clínica Médica"] = new()
                {
                    ("Dolor de cabeza recurrente de varias semanas",
                     "Cefalea tensional",
                     "Tensión arterial y examen neurológico sin particularidades. Mejora con reposo.",
                     "Paracetamol 500 mg cada 8 horas ante el dolor, hidratación y sueño regular. Volver si no cede en 7 días.",
                     "Se descartaron signos de alarma neurológicos."),
                    ("Control de diabetes",
                     "Diabetes mellitus tipo 2 compensada",
                     "Glucemia en ayunas de 118 mg/dl.",
                     "Metformina 850 mg con el desayuno y la cena, dieta hipoglucídica.",
                     "Hemoglobina glicosilada en 3 meses."),
                    ("Cansancio y aumento de peso",
                     "Hipotiroidismo subclínico",
                     "TSH levemente elevada, resto de la función tiroidea normal.",
                     "Levotiroxina 100 mcg en ayunas, 30 minutos antes del desayuno.",
                     "Control de TSH en 3 meses."
                    )
                },
                ["Dermatología"] = new()
                {
                    ("Acné en mejillas y frente",
                     "Acné inflamatorio leve",
                     "Lesiones papulosas sin signos de infección.",
                     "Limpieza diaria con jabón neutro, evitar oclusión. Control en 30 días.",
                     "Por ahora sin antibioticoterapia oral."),
                    ("Picazón y enrojecimiento en el antebrazo",
                     "Dermatitis de contacto",
                     "Eritema localizado, bien delimitado.",
                     "Cremas emolientes y evitar el alérgeno. Control en 15 días.",
                     "Derivación a alergia si recurre."
                    )
                }
            };

            // Índice por especialidad para repartir las plantillas de forma variada.
            var siguientePlantilla = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < 15; i++)
            {
                // Los primeros 12 son consultas ya atendidas (historia clínica); los
                // últimos 3 quedan como turnos futuros para la agenda y sala de espera.
                bool esAtendido = i < 12;

                var paciente = pacientes[i % pacientes.Count];
                var profesional = profesionales[i % profesionales.Count];
                int diaOffset = esAtendido ? -(30 - i * 2) : (i - 11);
                var dia = hoy.AddDays(diaOffset);
                // El consultorio no atiende los fines de semana.
                while (dia.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                    dia = dia.AddDays(esAtendido ? -1 : 1);
                // Hora de la clínica en la grilla de 30 minutos (AgendaClinica), convertida a UTC.
                // Antes los minutos eran :15 y :45: de ahí salían los turnos desalineados (H-03). Antes se
                // guardaba la hora local como si fuera UTC y los turnos se veían
                // tres horas antes (a las 06:00).
                var hora = DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeToUtc(
                    new DateTime(dia.Year, dia.Month, dia.Day, 9 + (i % 8), (i % 2) * 30, 0, DateTimeKind.Unspecified),
                    ObtenerZonaClinica(configuracion?["Clinica:ZonaHoraria"])), DateTimeKind.Utc);

                var estado = esAtendido ? "Atendido" : (i == 14 ? "Solicitado" : "Confirmado");
                var confirmado = estado != "Solicitado";

                var turno = new Turno
                {
                    PacienteId = paciente.Id,
                    ProfesionalId = profesional.Id,
                    ObraSocialId = obrasPorPaciente[paciente.Id],
                    FechaHora = hora,
                    Confirmado = confirmado,
                    Estado = estado
                };

                if (esAtendido)
                {
                    var especialidad = nombreEspecialidadPorId.TryGetValue(
                        profesional.EspecialidadId, out var nombreEsp) ? nombreEsp : "Clínica Médica";

                    if (!plantillas.TryGetValue(especialidad, out var plantillasEsp))
                    {
                        // Si aparece una especialidad sin plantillas se avisa, en vez de
                        // caer en silencio en la genérica: es exactamente el modo de falla
                        // que hizo que todas las consultas quedaran iguales.
                        logger.LogWarning(
                            "No hay plantillas clínicas para la especialidad '{Especialidad}'; se usa la genérica.",
                            especialidad);
                        plantillasEsp = plantillas["Clínica Médica"];
                    }
                    var idx = siguientePlantilla.GetValueOrDefault(especialidad, 0);
                    var tpl = plantillasEsp[idx % plantillasEsp.Count];
                    siguientePlantilla[especialidad] = idx + 1;

                    turno.ConsultaMedica = new ConsultaMedica
                    {
                        PacienteId = paciente.Id,
                        ProfesionalId = profesional.Id,
                        Fecha = hora,
                        MotivoConsulta = tpl.Motivo,
                        Diagnostico = tpl.Diag,
                        Evolucion = tpl.Evo,
                        Indicaciones = tpl.Ind,
                        Observaciones = tpl.Obs
                    };
                }

                turnos.Add(turno);
            }

            context.Turnos.AddRange(turnos);
            await context.SaveChangesAsync(cancellationToken);

            var repartoPlantillas = string.Join(", ",
                siguientePlantilla.Select(kv => $"{kv.Key}: {kv.Value}"));
            logger.LogInformation(
                "Turnos de ejemplo creados. Consultas por especialidad -> {Reparto}",
                string.IsNullOrEmpty(repartoPlantillas) ? "(ninguna)" : repartoPlantillas);
        }

        if (!await context.Medicamentos.AnyAsync(cancellationToken))
        {
            var medicamentos = new List<Medicamento>
            {
                new() { Nombre = "Ibuprofeno", Presentacion = "400 mg, comprimido recubierto", Activo = true },
                new() { Nombre = "Amoxicilina", Presentacion = "500 mg, cápsula", Activo = true },
                new() { Nombre = "Enalapril", Presentacion = "10 mg, comprimido", Activo = true },
                new() { Nombre = "Metformina", Presentacion = "850 mg, comprimido", Activo = true },
                new() { Nombre = "Losartán", Presentacion = "50 mg, comprimido", Activo = true },
                new() { Nombre = "Omeprazol", Presentacion = "20 mg, cápsula gastroresistente", Activo = true },
                new() { Nombre = "Paracetamol", Presentacion = "500 mg, comprimido", Activo = true },
                new() { Nombre = "Salbutamol", Presentacion = "100 mcg/dosis, aerosol inhalador", Activo = true },
                new() { Nombre = "Levotiroxina", Presentacion = "100 mcg, comprimido", Activo = true },
                new() { Nombre = "Atorvastatina", Presentacion = "20 mg, comprimido", Activo = true },
                new() { Nombre = "Diclofenac", Presentacion = "75 mg, comprimido de liberación prolongada", Activo = true },
                new() { Nombre = "Amlodipina", Presentacion = "5 mg, comprimido", Activo = true }
            };

            context.Medicamentos.AddRange(medicamentos);
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Catálogo de medicamentos sembrado.");
        }

        if (!await context.Prescripciones.AnyAsync(cancellationToken))
        {
            var consultas = await context.ConsultasMedicas.AsNoTracking().ToListAsync(cancellationToken);
            var medicamentos = await context.Medicamentos.AsNoTracking().ToListAsync(cancellationToken);

            // Busca la consulta cuyo diagnóstico coincida. Como las consultas se siembran
            // recién si la base es nueva, esta búsqueda es determinista en ese caso.
            ConsultaMedica? porDiagnostico(string clave)
            {
                return consultas.FirstOrDefault(c => (c.Diagnostico ?? string.Empty).Contains(clave, StringComparison.OrdinalIgnoreCase));
            }
            Medicamento porNombre(string nombre) => medicamentos.First(m => m.Nombre.Equals(nombre, StringComparison.OrdinalIgnoreCase));

            var prescripciones = new List<Prescripcion>();

            void Agregar(ConsultaMedica? c, (string Medicamento, string Dosis, string Frecuencia, string Duracion, string Indicaciones)[] det)
            {
                if (c == null) return;
                var p = new Prescripcion
                {
                    ConsultaMedicaId = c.Id,
                    PacienteId = c.PacienteId,
                    ProfesionalId = c.ProfesionalId,
                    Fecha = DateTime.SpecifyKind(c.Fecha, DateTimeKind.Utc),
                    Observaciones = "Indicaciones de la consulta",
                    Detalles = det.Select(d => new PrescripcionDetalle
                    {
                        MedicamentoId = porNombre(d.Medicamento).Id,
                        Dosis = d.Dosis,
                        Frecuencia = d.Frecuencia,
                        Duracion = d.Duracion,
                        Indicaciones = d.Indicaciones
                    }).ToList()
                };
                prescripciones.Add(p);
            }

            Agregar(porDiagnostico("hipertensión"), new[]
            {
                ("Enalapril", "1 comprimido", "cada 12 horas", "30 días", "Con el estómago lleno"),
                ("Amlodipina", "1 comprimido", "cada 24 horas por la mañana", "30 días", "A la misma hora")
            });
            Agregar(porDiagnostico("diabetes mellitus"), new[]
            {
                ("Metformina", "1 comprimido", "con el desayuno y 1 con la cena", "60 días", "Después de comer")
            });
            Agregar(porDiagnostico("bronquitis"), new[]
            {
                ("Amoxicilina", "1 comprimido", "cada 8 horas", "7 días", "Completar el esquema aunque mejore"),
                ("Salbutamol", "2 puff", "cada 6 horas", "7 días", "Según disnea"),
                ("Paracetamol", "1 comprimido", "cada 8 horas ante fiebre", "7 días", "No superar 4 por día")
            });
            Agregar(porDiagnostico("gonalgia"), new[]
            {
                ("Diclofenac", "1 comprimido", "cada 12 horas", "10 días", "Después de comer")
            });
            Agregar(porDiagnostico("cefalea tensional"), new[]
            {
                ("Paracetamol", "1 comprimido", "cada 8 horas ante dolor", "5 días", "No superar la dosis"),
                ("Ibuprofeno", "1 comprimido", "cada 12 horas si persiste", "5 días", "Con alimento")
            });
            Agregar(porDiagnostico("esguince"), new[]
            {
                ("Ibuprofeno", "1 comprimido", "cada 12 horas", "5 días", "Con alimento")
            });
            Agregar(porDiagnostico("extrasístoles"), new[]
            {
                ("Atorvastatina", "1 comprimido", "cada 24 horas por la noche", "60 días", "Si perfil lipídico elevado")
            });
            Agregar(porDiagnostico("hipertensión"), new[]
            {
                ("Losartán", "1 comprimido", "cada 24 horas", "30 días", "Por la mañana"),
                ("Amlodipina", "1 comprimido", "cada 24 horas", "30 días", "A la misma hora")
            });

            if (prescripciones.Count > 0)
            {
                context.Prescripciones.AddRange(prescripciones);
                await context.SaveChangesAsync(cancellationToken);
                logger.LogInformation("Prescripciones de ejemplo sembradas.");
            }
        }

        // Registro de notificaciones. Sin esto la pantalla de Notificaciones aparece
        // vacía en la demostración, aun cuando el módulo funciona: los avisos reales
        // recién se generan cuando alguien opera el sistema, y la siembra no pasa por
        // los servicios de negocio.
        //
        // Se incluyen a propósito un envío fallido y uno simulado, porque la pantalla
        // distingue esos tres estados y conviene que se vea esa distinción.
        if (!await context.EmailLogs.AnyAsync(cancellationToken))
        {
            var turnosConPaciente = await context.Turnos
                .Include(t => t.Paciente)
                .Include(t => t.Profesional)
                .OrderBy(t => t.FechaHora)
                .ToListAsync(cancellationToken);

            var logs = new List<EmailLog>();

            string Cuerpo(string titulo, string detalle) =>
                $"<div style='font-family: Arial, sans-serif; padding: 20px;'>" +
                $"<h2 style='color:#0F766E;'>{titulo}</h2><p>{detalle}</p>" +
                $"<p style='font-size:12px;color:#6B7280;'>Vitalis — Sistema de Gestión Médica</p></div>";

            void Registrar(Turno t, string evento, string asunto, string detalle,
                           string estado, int diasAtras, string? error = null)
            {
                if (t.Paciente?.Email == null) return;
                logs.Add(new EmailLog
                {
                    Destinatario = t.Paciente.Email,
                    Asunto = asunto,
                    Cuerpo = Cuerpo(asunto, detalle),
                    FechaEnvio = DateTime.UtcNow.AddDays(-diasAtras),
                    Origen = OrigenNotificacion.Sistema,
                    Evento = evento,
                    TurnoId = t.Id,
                    Estado = estado,
                    MensajeError = error
                });
            }

            string Cuando(Turno t) => t.FechaHora.ToString("dd/MM/yyyy HH:mm");
            string Prof(Turno t) => t.Profesional == null
                ? "su profesional"
                : $"{t.Profesional.Nombre} {t.Profesional.Apellido}";

            for (int i = 0; i < turnosConPaciente.Count && i < 10; i++)
            {
                var t = turnosConPaciente[i];

                Registrar(t, EventoNotificacion.TurnoCreado,
                    "Turno reservado - Vitalis",
                    $"Su turno con {Prof(t)} quedó reservado para el {Cuando(t)}.",
                    EstadoNotificacion.Enviado, 12 - i);

                if (t.Confirmado)
                {
                    Registrar(t, EventoNotificacion.TurnoConfirmado,
                        "Turno confirmado - Vitalis",
                        $"Le confirmamos su turno con {Prof(t)} para el {Cuando(t)}.",
                        EstadoNotificacion.Enviado, 11 - i);
                }

                if (t.Estado == "Atendido" && i % 3 == 0)
                {
                    Registrar(t, EventoNotificacion.RecordatorioTurno,
                        "Recordatorio: su consulta es mañana - Vitalis",
                        $"Le recordamos su consulta con {Prof(t)} el {Cuando(t)}.",
                        EstadoNotificacion.Enviado, 10 - i);
                }
            }

            // Un envío fallido, para que se vea cómo queda registrada la causa.
            var conFalla = turnosConPaciente.FirstOrDefault(t => t.Paciente?.Email != null);
            if (conFalla != null)
            {
                Registrar(conFalla, EventoNotificacion.RecordatorioTurno,
                    "Recordatorio: su consulta es mañana - Vitalis",
                    $"Le recordamos su consulta del {Cuando(conFalla)}.",
                    EstadoNotificacion.Fallido, 2,
                    "SMTP: no se pudo establecer conexión con el servidor de correo (timeout).");
            }

            // Y uno generado a mano desde la pantalla, que es lo que el campo Origen
            // permite distinguir de la evidencia real emitida por el sistema.
            logs.Add(new EmailLog
            {
                Destinatario = CorreosDemo.Administrador,
                Asunto = "Prueba de plantilla - Vitalis",
                Cuerpo = Cuerpo("Prueba de plantilla",
                                "Envío generado manualmente para verificar el formato."),
                FechaEnvio = DateTime.UtcNow.AddDays(-1),
                Origen = OrigenNotificacion.Simulado,
                Evento = EventoNotificacion.Personalizado,
                Estado = EstadoNotificacion.Simulado
            });

            if (logs.Count > 0)
            {
                context.EmailLogs.AddRange(logs);
                await context.SaveChangesAsync(cancellationToken);
                logger.LogInformation("Registro de notificaciones de ejemplo sembrado.");
            }
        }

        if (!await context.AntecedentesClinicos.AnyAsync(cancellationToken))
        {
            var pacientes = await context.Pacientes.AsNoTracking().ToListAsync(cancellationToken);
            Paciente porApellido(string apellido) => pacientes.First(p => p.Apellido.Equals(apellido, StringComparison.OrdinalIgnoreCase));

            var antecedentes = new List<AntecedenteClinico>
            {
                new() { PacienteId = porApellido("Rodríguez").Id, Tipo = "Patológico", Descripcion = "Hipertensión arterial diagnosticada hace 5 años", FechaRegistro = DateTime.UtcNow.AddYears(-1) },
                new() { PacienteId = porApellido("Rodríguez").Id, Tipo = "Familiar", Descripcion = "Madre con cardiopatía isquémica", FechaRegistro = DateTime.UtcNow.AddYears(-1) },
                new() { PacienteId = porApellido("López").Id, Tipo = "Quirúrgico", Descripcion = "Apendicectomía en 2015", FechaRegistro = DateTime.UtcNow.AddYears(-2) },
                new() { PacienteId = porApellido("Silva").Id, Tipo = "Patológico", Descripcion = "Diabetes mellitus tipo 2", FechaRegistro = DateTime.UtcNow.AddMonths(-6) },
                new() { PacienteId = porApellido("Silva").Id, Tipo = "Familiar", Descripcion = "Padre diabético y abuelo con antecedente de ACV", FechaRegistro = DateTime.UtcNow.AddMonths(-6) },
                new() { PacienteId = porApellido("Pérez").Id, Tipo = "Quirúrgico", Descripcion = "Amigdalectomía en la infancia", FechaRegistro = DateTime.UtcNow.AddYears(-3) },
                new() { PacienteId = porApellido("González").Id, Tipo = "Patológico", Descripcion = "Migrañas recurrentes desde los 20 años", FechaRegistro = DateTime.UtcNow.AddYears(-1) },
                new() { PacienteId = porApellido("Torres").Id, Tipo = "Patológico", Descripcion = "Asma bronquial infantil", FechaRegistro = DateTime.UtcNow.AddMonths(-4) },
                new() { PacienteId = porApellido("Martín").Id, Tipo = "Familiar", Descripcion = "Hipotiroidismo materno", FechaRegistro = DateTime.UtcNow.AddMonths(-2) },
                new() { PacienteId = porApellido("López").Id, Tipo = "Alérgico", Descripcion = "Reacción previa a penicilina", FechaRegistro = DateTime.UtcNow.AddYears(-1) }
            };

            context.AntecedentesClinicos.AddRange(antecedentes);
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Antecedentes clínicos de ejemplo sembrados.");
        }

        if (!await context.Alergias.AnyAsync(cancellationToken))
        {
            var pacientes = await context.Pacientes.AsNoTracking().ToListAsync(cancellationToken);
            Paciente porApellido(string apellido) => pacientes.First(p => p.Apellido.Equals(apellido, StringComparison.OrdinalIgnoreCase));

            var alergias = new List<Alergia>
            {
                new() { PacienteId = porApellido("López").Id, Sustancia = "Penicilina", Reaccion = "Urticaria", Severidad = "Moderada", Activa = true },
                new() { PacienteId = porApellido("González").Id, Sustancia = "Penicilina", Reaccion = "Urticaria generalizada", Severidad = "Moderada", Activa = true },
                new() { PacienteId = porApellido("Rodríguez").Id, Sustancia = "Sulfamidas", Reaccion = "Exantema", Severidad = "Grave", Activa = true },
                new() { PacienteId = porApellido("Pérez").Id, Sustancia = "Amoxicilina", Reaccion = "Náuseas y rash", Severidad = "Leve", Activa = true },
                new() { PacienteId = porApellido("Silva").Id, Sustancia = "Contraste yodado", Reaccion = "Urticaria", Severidad = "Grave", Activa = true },
                new() { PacienteId = porApellido("Torres").Id, Sustancia = "Lactosa", Reaccion = "Distensión abdominal", Severidad = "Leve", Activa = true }
            };

            context.Alergias.AddRange(alergias);
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Alergias de ejemplo sembradas.");
        }

        if (!await context.BloqueosAgenda.AnyAsync(cancellationToken))
        {
            var profesionales = await context.Profesionales.AsNoTracking().ToListAsync(cancellationToken);
            Profesional porApellido(string apellido) => profesionales.First(p => p.Apellido.Equals(apellido, StringComparison.OrdinalIgnoreCase));

            var hoy = DateTime.UtcNow.Date;
            var mañanaLunes = DateTime.SpecifyKind(hoy.AddDays(1).AddHours(8), DateTimeKind.Utc);

            // Horas en UTC: 11 y 21 son las 8 y las 18 en Argentina (UTC-3).
            var bloqueos = new List<BloqueoAgenda>
            {
                new()
                {
                    ProfesionalId = porApellido("Gómez").Id,
                    FechaHoraInicio = DateTime.SpecifyKind(hoy.AddDays(3).AddHours(11), DateTimeKind.Utc),
                    FechaHoraFin = DateTime.SpecifyKind(hoy.AddDays(3).AddHours(21), DateTimeKind.Utc),
                    Motivo = "Congreso de cardiología"
                },
                new()
                {
                    ProfesionalId = porApellido("Fernández").Id,
                    FechaHoraInicio = DateTime.SpecifyKind(hoy.AddDays(-15).AddHours(11), DateTimeKind.Utc),
                    FechaHoraFin = DateTime.SpecifyKind(hoy.AddDays(-10).AddHours(21), DateTimeKind.Utc),
                    Motivo = "Licencia médica"
                }
            };

            context.BloqueosAgenda.AddRange(bloqueos);
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Bloqueos de agenda de ejemplo sembrados.");
        }

        if (!await context.Prestaciones.AnyAsync(cancellationToken))
        {
            var prestaciones = new List<Prestacion>
            {
                new() { Nombre = "Consulta de clínica médica", Codigo = "CONS-GEN", ImporteBase = 45000m, Activa = true },
                new() { Nombre = "Electrocardiograma (ECG)", Codigo = "ECG", ImporteBase = 25000m, Activa = true },
                new() { Nombre = "Radiografía de tórax", Codigo = "RX-TORAX", ImporteBase = 35000m, Activa = true },
                new() { Nombre = "Análisis clínicos completos", Codigo = "LAB-COMP", ImporteBase = 70000m, Activa = true },
                new() { Nombre = "Ecografía abdominal", Codigo = "ECO-ABD", ImporteBase = 60000m, Activa = true }
            };

            context.Prestaciones.AddRange(prestaciones);
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Prestaciones iniciales creadas.");
        }

        if (!await context.Facturas.AnyAsync(cancellationToken))
        {
            var pacientes = await context.Pacientes.ToListAsync(cancellationToken);
            var prestaciones = await context.Prestaciones.ToListAsync(cancellationToken);
            var random = new Random(42);

            var facturas = new List<Factura>();
            for (int i = 0; i < 5; i++)
            {
                var paciente = pacientes[random.Next(pacientes.Count)];
                var prest1 = prestaciones[random.Next(prestaciones.Count)];
                var prest2 = prestaciones[random.Next(prestaciones.Count)];

                var factura = new Factura
                {
                    PacienteId = paciente.Id,
                    Fecha = DateTime.UtcNow.AddDays(-random.Next(1, 10)),
                    Estado = "Pendiente",
                    Observaciones = $"Factura de control de prestaciones i={i}",
                    Detalles = new List<FacturaDetalle>
                    {
                        new() { PrestacionId = prest1.Id, Cantidad = 1, PrecioUnitario = prest1.ImporteBase, Subtotal = prest1.ImporteBase },
                        new() { PrestacionId = prest2.Id, Cantidad = 1, PrecioUnitario = prest2.ImporteBase, Subtotal = prest2.ImporteBase }
                    }
                };
                factura.Total = factura.Detalles.Sum(d => d.Subtotal);

                if (i % 2 == 0)
                {
                    factura.Pagos.Add(new Pago
                    {
                        Fecha = DateTime.UtcNow,
                        MedioPago = "Efectivo",
                        Importe = factura.Total / 2,
                        Observaciones = "Pago parcial a cuenta"
                    });
                    factura.Estado = "Pago Parcial";
                }
                else if (i == 3)
                {
                    factura.Pagos.Add(new Pago
                    {
                        Fecha = DateTime.UtcNow,
                        MedioPago = "Tarjeta de Crédito",
                        Importe = factura.Total,
                        Observaciones = "Pago total del servicio"
                    });
                    factura.Estado = "Pagada";
                }

                facturas.Add(factura);
            }

            context.Facturas.AddRange(facturas);
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Facturas iniciales creadas.");
        }

        if (!await context.Liquidaciones.AnyAsync(cancellationToken))
        {
            var profesionales = await context.Profesionales.ToListAsync(cancellationToken);
            var liquidaciones = new List<Liquidacion>
            {
                new()
                {
                    ProfesionalId = profesionales.First().Id,
                    PeriodoDesde = DateTime.UtcNow.AddMonths(-1),
                    PeriodoHasta = DateTime.UtcNow,
                    Total = 15000m,
                    Estado = "Liquidada",
                    FechaCreacion = DateTime.UtcNow
                }
            };
            context.Liquidaciones.AddRange(liquidaciones);
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Liquidaciones iniciales creadas.");
        }

        // Sobre PostgreSQL: meses de actividad del consultorio, al día (ver DemoConsultorio).
        await DemoConsultorio.EjecutarAsync(context, logger, configuracion,
            ObtenerZonaClinica(configuracion?["Clinica:ZonaHoraria"]), cancellationToken);

        await SembrarJornadaDeHoyAsync(context, logger, configuracion, cancellationToken);
    }

    /// <summary>
    /// Turnos para el DÍA EN QUE SE CORRE la demo.
    ///
    /// Por qué existe: la siembra original crea los turnos una sola vez, con
    /// fechas relativas al día en que se creó la base. Semanas después, el panel
    /// principal y la sala de espera aparecían vacíos ("Hoy no hay turnos"), que
    /// es justo lo primero que se ve al mostrar el sistema.
    ///
    /// Solo corre en modo demostración y solo si hoy (en hora de la clínica)
    /// todavía no hay ningún turno: no pisa nada que alguien haya cargado. Los
    /// estados se reparten según la hora actual, como en una jornada real: lo que
    /// ya pasó quedó atendido, hay alguien en consulta, gente en la sala de espera
    /// y turnos por delante.
    /// </summary>
    private static async Task SembrarJornadaDeHoyAsync(
        VitalisDbContext context, ILogger logger, IConfiguration? configuracion, CancellationToken ct)
    {
        var zona = ObtenerZonaClinica(configuracion?["Clinica:ZonaHoraria"]);
        var ahoraLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zona);
        var inicioDiaUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(ahoraLocal.Date, DateTimeKind.Unspecified), zona);
        var finDiaUtc = inicioDiaUtc.AddDays(1);

        // El consultorio no atiende sábados ni domingos (TurnoService lo
        // rechaza): armar una jornada ese día mostraría turnos imposibles.
        if (ahoraLocal.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            logger.LogInformation("Hoy es fin de semana: no se arma la jornada de demostración.");
            return;
        }

        var yaHay =await context.Turnos.AnyAsync(t => t.FechaHora >= inicioDiaUtc && t.FechaHora < finDiaUtc, ct);
        if (yaHay) return;

        var pacientes = await context.Pacientes.Where(p => p.Activo).OrderBy(p => p.Id).ToListAsync(ct);
        var profesionales = await context.Profesionales.Where(p => p.Activo).OrderBy(p => p.Id).ToListAsync(ct);
        var obras = await context.ObrasSociales.OrderBy(o => o.Id).ToListAsync(ct);
        if (pacientes.Count == 0 || profesionales.Count == 0 || obras.Count == 0) return;

        // Franjas de la jornada (hora local de la clínica): mañana y tarde.
        var franjas = new (int Hora, int Minuto)[]
        {
            (8, 30), (9, 15), (10, 0), (10, 45), (11, 30), (12, 15),
            (14, 0), (14, 45), (15, 30), (16, 15), (17, 0), (17, 45), (18, 30)
        };

        var turnos = new List<Turno>();
        var enAtencionAsignado = false;
        var enEspera = 0;

        for (int i = 0; i < franjas.Length; i++)
        {
            var (h, m) = franjas[i];
            var local = new DateTime(ahoraLocal.Year, ahoraLocal.Month, ahoraLocal.Day, h, m, 0, DateTimeKind.Unspecified);
            var utc = TimeZoneInfo.ConvertTimeToUtc(local, zona);
            var minutosHastaElTurno = (local - ahoraLocal).TotalMinutes;

            string estado;
            if (minutosHastaElTurno < -45)
            {
                estado = i % 6 == 5 ? "Cancelado" : "Atendido";
            }
            else if (minutosHastaElTurno < 0 && !enAtencionAsignado)
            {
                estado = "En Atencion";
                enAtencionAsignado = true;
            }
            else if (minutosHastaElTurno < 90 && enEspera < 2)
            {
                estado = "En Espera";
                enEspera++;
            }
            else
            {
                estado = i % 4 == 3 ? "Solicitado" : "Confirmado";
            }

            var paciente = pacientes[(i * 3) % pacientes.Count];
            turnos.Add(new Turno
            {
                FechaHora = DateTime.SpecifyKind(utc, DateTimeKind.Utc),
                PacienteId = paciente.Id,
                // Cada franja con un profesional distinto: nadie con dos turnos a la vez.
                ProfesionalId = profesionales[i % profesionales.Count].Id,
                ObraSocialId = paciente.ObraSocialId ?? obras[0].Id,
                Estado = estado,
                Confirmado = estado != "Solicitado" && estado != "Cancelado"
            });
        }

        context.Turnos.AddRange(turnos);
        await context.SaveChangesAsync(ct);
        logger.LogInformation("Jornada de demostración creada para hoy: {Cantidad} turnos.", turnos.Count);
    }

    internal static TimeZoneInfo ObtenerZonaClinica(string? id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(id) ? "America/Argentina/Buenos_Aires" : id);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    /// <summary>
    /// Fuera de la demo, crea un único administrador si todavía no hay
    /// ninguno, con el correo y la contraseña de la configuración (variables
    /// de entorno Semilla__AdminEmail y Semilla__AdminPassword). Si no se
    /// configuraron, no crea nada y lo avisa.
    /// </summary>
    private static async Task SembrarAdministradorInicialAsync(
        VitalisDbContext context, ILogger logger, IConfiguration? configuracion, CancellationToken ct)
    {
        var hayAdmin = await context.Usuarios.AnyAsync(u => u.Rol.Nombre == Roles.Administrador, ct);
        if (hayAdmin) return;

        var email = configuracion?["Semilla:AdminEmail"];
        var password = configuracion?["Semilla:AdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("No hay ningún administrador y no se configuró Semilla:AdminEmail / Semilla:AdminPassword.");
            return;
        }

        if (!Vitalis.Application.Validation.PasswordSeguraAttribute.EsSegura(password))
        {
            throw new InvalidOperationException("Semilla:AdminPassword no cumple la política de contraseñas.");
        }

        var rol = await context.Roles.FirstAsync(r => r.Nombre == Roles.Administrador, ct);
        context.Usuarios.Add(new Usuario
        {
            Nombre = "Administrador",
            Apellido = "Vitalis",
            Email = email.Trim().ToLowerInvariant(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            RolId = rol.Id,
            Activo = true,
            EmailConfirmado = true,
            FechaCreacion = DateTime.UtcNow
        });
        await context.SaveChangesAsync(ct);
        logger.LogInformation("Administrador inicial creado: {Email}.", email);
    }
}
