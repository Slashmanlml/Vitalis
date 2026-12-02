# Cierre del sistema para la defensa

Última ronda antes de la defensa (diciembre de 2026). Objetivo: que el sistema
se vea cargado, funcione sin fallas en todas las pantallas y con todos los
roles, y que lo que se muestra sea defendible.

## 1. Datos de un consultorio en funcionamiento

Con siete pacientes y quince turnos, los reportes y la facturación se veían
vacíos. `DemoConsultorio` (en `Vitalis.Infrastructure/Persistence`) genera la
actividad de un consultorio real, solo sobre PostgreSQL y en modo
demostración (`Semilla:DatosDemo`; se apaga con `Semilla:DemoConsultorio = false`):

| Qué | Cuánto |
| --- | --- |
| Pacientes | unos 107, uno de cada cuatro chico (Pediatría), mayores con PAMI |
| Profesionales | 7, cada uno con sus días y horarios de atención |
| Turnos | 12 semanas hacia atrás y 4 hacia adelante, sin fines de semana ni feriados |
| Consultas | coherentes con la especialidad, con controles de pacientes que vuelven |
| Recetas | con medicamentos del catálogo, dosis, frecuencia y duración |
| Facturas y pagos | pagadas, parciales y pendientes según la antigüedad |
| Liquidaciones | los tres meses cerrados; el mes en curso queda para hacerlo en vivo |
| Correos | los del último mes, con la plantilla real y el remitente de su sector |
| Auditoría | cada registro con la fecha y el usuario de la operación |

**Se mantiene al día solo.** Cada vez que arranca la API: rellena los días sin
agenda hasta cuatro semanas adelante, cierra los turnos de días anteriores que
quedaron abiertos (atendidos con su consulta o cancelados) y, si es día
hábil, deja pacientes en espera y en consulta según la hora. El día de la
defensa basta con arrancar la API esa mañana.

**Qué no toca.** Solo opera sobre pacientes de demostración (correo
`@email.com`). Un paciente registrado desde el portal y todo lo cargado a mano
quedan como están. Nunca borra nada.

También se corrigieron dos defectos de la siembra original: guardaba la hora de
la clínica como si fuera UTC (turnos y bloqueos a las 06:00) y daba turnos en
fines de semana. Una base existente se corrige sola al arrancar.

## 2. Listas largas: paginación

Con meses de datos, las tablas tenían cientos de filas. Se agregó un
paginador (`shared/paginador.ts`) en Turnos (por defecto, desde hoy), Pacientes
(orden alfabético), Facturación (con búsqueda) y Notificaciones. La auditoría
se pagina y filtra **en el servidor**: tiene miles de registros y la lista ya
no trae el detalle de cada cambio, que se pide al abrir uno. El historial de
correos tampoco trae el HTML de cada correo (pesaba 3 MB): se pide al
elegirlo, por `GET /api/EmailLogs/{id}`, con las mismas reglas por rol que la
lista (un correo de otro sector responde 404).

## 3. Seguridad

| Hallazgo | Corrección | Prueba |
| --- | --- | --- |
| Los adjuntos (estudios de la historia clínica, fotos) se servían como archivos estáticos en `/uploads`: con el enlace se abrían sin sesión | Se sacó `UseStaticFiles`. Se piden a `GET /api/uploads/{nombre}`, autenticado, con nombre validado (GUID + extensión de imagen) y `Cache-Control: no-store`. El frontend los baja con el token (`archivoSeguro`) | `AdjuntosProtegidosIntegrationTests` |
| La búsqueda del encabezado devolvía turnos de todos los profesionales a un médico, y turnos a Facturación, que no accede a la agenda | `SearchService` filtra por el rol del token; las horas se muestran en la zona de la clínica | `SearchServiceTests` |
| Cada ingreso quedaba en la auditoría como un cambio de "sistema" | El login registra el cambio a nombre de quien entró | `AuditoriaYCorreosDetalleIntegrationTests` |

Revisión de dependencias: `npm audit` y `dotnet list package --vulnerable`
sin hallazgos.

## 4. Interfaz

- Historia clínica: atajo "Pacientes de hoy" para el médico, lista de
  pacientes ordenada por apellido, estilos sin colores fijos.
- Auditoría: nombres legibles ("Alta", "Consultas médicas") y aviso cuando el
  contenido está oculto por ser clínico.
- Notificaciones: etiquetas "Automático" y "Prueba" en lugar de "Sistema" (que
  se confundía con el sector).
- Liquidaciones: el período se veía un día corrido por la zona horaria.
- Roles con tilde (Médico, Facturación), textos en voseo, mensajes de error
  más claros.
- Auditoría usable en el celular (los filtros desbordaban la pantalla).

Se recorrieron todas las pantallas con cada rol (incluido el paciente) en tema
claro, oscuro y en el celular, con un script de Playwright: cero errores de
consola y cero pedidos fallidos.

## 5. Números para actualizar la tesina

| Dato | En la tesina | Ahora |
| --- | --- | --- |
| Pruebas del backend | 100 | 273 |
| Pruebas del frontend | 37 | 87 |
| Controladores | 20 | 22 (97 endpoints) |
| Entidades | — | 22 |
| Migraciones | — | 11 |
| Integración continua | — | GitHub Actions: compila, prueba y revisa dependencias |

Secciones que conviene actualizar: 5.3 (módulos: correos sectorizados, portal
con recetas e indicaciones), 6.1 a 6.3 (números y recorrido automático), 6.4
(el portal ya existe; quitarlo de trabajos futuros y dejar "turnos pedidos
desde el portal").

## Ajustes del 2 de diciembre (formato de la mesa)

- **Sala de espera de noche.** La pantalla calculaba "hoy" con `toISOString()`, que da la fecha en UTC: desde las 21:00 de Argentina la sala aparecía vacía. Se agregó `utils/fechas.ts` (`fechaLocalISO`, `esDelDiaLocal`, con 4 pruebas) y se usa en Sala de espera, Liquidaciones, Reportes, Facturación y Registro.
- **Pacientes para la médica a cualquier hora.** `DemoConsultorio.AsegurarPacientesDeLaMedicaAsync` da hasta tres sobreturnos a la Dra. Martínez cuando no le queda nadie por atender (8 a 20 h, sin pisar turnos ni bloqueos). No toca pacientes reales ni el modelo de datos.
- **Pruebas:** backend 273, frontend 87 (16 suites). Recorrido de Playwright con los 5 roles: 0 problemas. Circuito completo de la demo verificado contra la API (turno → sala → consulta → receta → factura → pago → auditoría con el usuario de cada paso).

