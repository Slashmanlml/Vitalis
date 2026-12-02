# Actualización de `Vitalis_Tesina.docx` (cierre diciembre 2026)

> Guía lista para copiar y pegar en `Vitalis_Tesina.docx` (conviene actualizarla antes del **14 de diciembre de 2026**, ya que el documento conserva datos de septiembre de 2026).

---

## 1. Reemplazos puntuales en todo el documento

- Buscar **`@vitalis.local`** (aparece 5 veces en la versión actual) y reemplazar por los correos sectorizados **`@vitalis-salud.com`** según la tabla de la sección 5.5.
- Verificar si quedaron referencias a **100 pruebas** (backend) o **37 pruebas** (frontend), **20 controladores**, o al **Portal de Pacientes** listado como no implementado en **6.4** o **7.2**.

---

## 2. Texto sugerido para la sección 5.3 (*Módulos implementados y funcionalidades transversales*)

Agregar los siguientes puntos a la descripción de módulos implementados:

- **Portal de Pacientes:** permite el registro autónomo de pacientes con confirmación por correo electrónico, recuperación de contraseña, visualización de próximos turnos, acceso a recetas emitidas e indicaciones médicas desde una interfaz dedicada para el rol `Paciente`.
- **Notificaciones por correo electrónico y trazabilidad sectorizada:** integración de envío transaccional mediante ZeptoMail y casillas corporativas sectorizadas (`@vitalis-salud.com`). El historial de correos (`EmailLogs`) se filtra estrictamente según el rol autenticado en el token JWT (Administración visualiza todos los sectores; Recepción, los de turnos; Médicos, únicamente los de consultas y recetas de sus propios pacientes), evitando la exposición de información entre sectores.
- **Paginación y carga bajo demanda:** implementación de paginación en el cliente (`shared/paginador.ts`) para Turnos, Pacientes, Facturación y Notificaciones, y paginación/filtrado en el servidor para Auditoría e Historial de correos, difiriendo la descarga de detalles extensos (JSON de auditoría y cuerpo HTML de correos) al momento de abrir cada registro.

---

## 3. Errores reales detectados y corregidos (para ampliar la sección 5.4 *Detalles de implementación relevantes*)

Estos hallazgos surgieron durante las pruebas de integración, el barrido de rendimiento y la auditoría de seguridad previa a la defensa. Pueden agregarse como subsecciones **5.4.9 a 5.4.13**:

### 5.4.9. Exposición de archivos adjuntos clínicos como contenido estático público
- **Error detectado:** las imágenes de estudios clínicos y fotos de perfil almacenadas en `wwwroot/uploads` se servían mediante el middleware estándar `UseStaticFiles()`. Cualquier persona que conociera o interceptara la URL directa podía descargar un estudio clínico sin iniciar sesión ni poseer un token válido.
- **Solución implementada:** se retiró `UseStaticFiles()` y se reemplazó por un endpoint autenticado (`GET /api/uploads/{nombre}` en `UploadsController`). El controlador valida que el nombre responda estrictamente al patrón generado por el sistema (GUID + extensión de imagen permitida, previniendo ataques de recorrido de directorios), verifica la existencia física del archivo y lo entrega con la cabecera `Cache-Control: no-store` para evitar su almacenamiento en cachés intermedias. En el frontend, las imágenes se descargan adjuntando el token JWT mediante un servicio dedicado (`archivoSeguro`).

### 5.4.10. Fuga de información por rol en el buscador global del encabezado
- **Error detectado:** el buscador unificado (`SearchService`) devolvía turnos de todos los profesionales a cualquier usuario del personal. Así, un médico podía ver en el buscador turnos de colegas que la pantalla de Agenda le ocultaba, y el rol Facturación recibía resultados de turnos pese a no tener acceso al módulo de Agenda. Adicionalmente, los horarios de los turnos en los resultados se formateaban en UTC en lugar de la zona horaria del consultorio.
- **Solución implementada:** se inyectó `IUsuarioActual` en `SearchService` para aplicar las mismas reglas de visibilidad que en la agenda según el rol extraído del token JWT (`Medico` solo consulta sus propios turnos; `Facturacion` no recibe turnos), priorizando turnos próximos y convirtiendo las fechas a la zona horaria configurada para la clínica.

### 5.4.11. Registro de ingresos al sistema atribuidos a "sistema" en Auditoría
- **Error detectado:** cada inicio de sesión quedaba registrado en la tabla de auditoría con usuario genérico en lugar de identificar a la persona que ingresó, dificultando la trazabilidad de accesos. Además, la pantalla de Auditoría descargaba todos los registros junto con sus JSON completos en una única consulta, lo que degradaba la respuesta al crecer el volumen de datos.
- **Solución implementada:** el proceso de autenticación pasó a registrar el ingreso a nombre del usuario autenticado, y el controlador `AuditoriasController` incorporó paginación y filtrado en servidor junto con un endpoint de detalle por identificador (`GET /api/auditorias/{id}`), manteniendo oculto el contenido de las tablas clínicas (`ConsultasMedicas`, `Antecedentes`, `Alergias`) para resguardar la confidencialidad.

### 5.4.12. Desfasaje de un día en Liquidaciones y envío de correos en pruebas/demo
- **Error detectado:** en el módulo de Liquidaciones, la conversión de fechas sin zona horaria provocaba que el período liquidado se visualizara corrido un día respecto del rango real. Por otra parte, los datos de demostración originales sembraban turnos en fines de semana y guardaban horarios de la clínica como si fueran UTC (desplazando la agenda a las 06:00).
- **Solución implementada:** se corrigió el manejo de fechas del período en Liquidaciones y se reemplazó la siembra estática por `DemoConsultorio`, que calcula días hábiles reales, respeta la zona horaria de la clínica y corrige automáticamente bases existentes al iniciar la API.

### 5.4.13. Cierre de brechas de confidencialidad en Historial de Correos
- **Error detectado:** la consulta de `EmailLogs` devolvía en la lista inicial el cuerpo HTML completo de todos los correos (superando los 3 MB en escenarios con historial de un mes) y carecía de un endpoint de detalle validado por rol y médico tratante.
- **Solución implementada:** se separó la consulta en listado liviano y detalle por identificador (`GET /api/EmailLogs/{id}`), aplicando en ambos casos la restricción por sector y por profesional tratante derivada del token JWT (respondiendo `404 Not Found` cuando se intenta acceder a un registro ajeno al sector o a los pacientes del médico).

---

## 4. Actualización de la sección 5.5 (*Configuración del entorno y credenciales de demostración*)

Actualizar la tabla de credenciales con las casillas sectorizadas vigentes:

| Rol | Usuario | Contraseña |
|---|---|---|
| Administrador | `admin@vitalis-salud.com` | `Admin123!` |
| Médica (Laura Martínez, Pediatría) | `medicos@vitalis-salud.com` | `Medico123!` |
| Recepcionista | `recepcion@vitalis-salud.com` | `Recepcion123!` |
| Facturación | `facturacion@vitalis-salud.com` | `Facturacion123!` |

Agregar una breve mención a `DemoConsultorio`: al iniciar la API en modo demostración sobre PostgreSQL, genera y mantiene actualizada automáticamente la actividad de un consultorio real (aproximadamente 107 pacientes, 7 profesionales, 12 semanas hacia atrás y 4 hacia adelante en días hábiles, consultas, recetas, facturas, liquidaciones de los 3 meses cerrados, correos y auditoría), preservando intactos los registros creados manualmente o desde el portal.

---

## 5. Actualización del Capítulo 6 (*Pruebas y resultados*) y 7.2 (*Trabajos futuros*)

### Cifras verificadas del sistema (noviembre/diciembre 2026)
- **Pruebas automatizadas de backend:** **273 pruebas** (unitarias y de integración con `WebApplicationFactory` y PostgreSQL/EF Core, cubriendo autenticación, portal, adjuntos protegidos, auditoría, correos sectorizados, buscador y turnos), todas aprobadas.
- **Pruebas automatizadas de frontend:** **87 pruebas** en **16 suites** (Vitest + Angular Testing), todas aprobadas.
- **Superficie de la API:** **22 controladores**, **97 endpoints**, **22 entidades de dominio** y **11 migraciones** de Entity Framework Core.
- **Integración continua (CI):** flujo automatizado en **GitHub Actions** que compila backend y frontend, ejecuta ambas suites de pruebas y audita vulnerabilidades en dependencias (`dotnet list package --vulnerable` y `npm audit`) sin hallazgos críticos/altos.
- **Verificación visual integral:** recorrido automatizado con Playwright sobre todas las pantallas y roles (incluido el portal del paciente) en tema claro, tema oscuro y resolución móvil, sin errores de consola ni peticiones HTTP fallidas.

### Ajustes en 6.4 (*Limitaciones conocidas*) y 7.2 (*Trabajos futuros*)
- **Quitar** de trabajos futuros la creación del Portal de Pacientes y el envío real de correos electrónicos (ambos ya se encuentran implementados).
- **Mantener / dejar** como trabajos futuros:
  1. **Solicitud y reprogramación de turnos directamente desde el Portal de Pacientes** (actualmente el portal permite consultar turnos, recetas e indicaciones).
  2. **Control de concurrencia optimista** (`RowVersion`) en turnos y facturas para evitar sobreescrituras simultáneas.
  3. **Recordatorios automáticos programados** (por ejemplo, envío 24 horas antes del turno mediante un *background worker* / *cron job*).

---

## 6. Revisión de capturas en sección 5.7 (*Interfaces del sistema*)
Antes de exportar el PDF final de la tesina, revisar que las capturas incluidas muestren:
- Los correos `@vitalis-salud.com` (sin `@vitalis.local`).
- La ficha de paciente con pestañas por rol.
- Las pantallas con datos reales de `DemoConsultorio` y paginadores activos.
