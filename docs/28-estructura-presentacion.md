# Estructura sugerida para la presentación oral (14 de diciembre)

> Pensada para **10 diapositivas** (≈10 minutos de exposición + 10-12 minutos de demo en vivo, o integrada). Datos verificados al cierre del proyecto.

---

## Diapositiva 1 — Portada
- **Título:** Vitalis — Sistema de Gestión para Consultorio Médico
- **Subtítulo:** Trabajo Final de Carrera — Tecnicatura Superior en Análisis y Diseño de Sistemas
- **Autor:** José Machado | **Fecha:** 14 de diciembre de 2026

## Diapositiva 2 — El problema y el objetivo
- Consultorios pequeños/medianos con agenda, historia clínica y facturación desconectadas (papel, planillas sueltas, mensajes informales).
- **Objetivo:** centralizar la operación completa en una plataforma web segura, trazable y con acceso diferenciado por rol (incluyendo Portal de Pacientes).

## Diapositiva 3 — Flujo de información entre sectores
- Diagrama simple de punta a punta:
  **Recepción** (paciente, turno, sala de espera) → **Médico** (consulta, evolución, receta) → **Facturación** (factura, pago, liquidación) → **Administración** (reportes, auditoría, notificaciones) ↔ **Paciente** (portal web + correos).

## Diapositiva 4 — Arquitectura y stack tecnológico
- **Frontend:** Angular 22 (componentes *standalone*, lazy loading, tema claro/oscuro por tokens CSS, responsive).
- **Backend:** ASP.NET Core sobre .NET 8 LTS (arquitectura en capas: Domain, Application, Infrastructure, Api).
- **Datos:** PostgreSQL + Entity Framework Core (11 migraciones, 22 entidades).
- **Despliegue:** Docker Compose (Nginx + API + PostgreSQL) y CI en GitHub Actions.
- *Nota breve para el tribunal:* EF Core desacopla el motor de base de datos; todo el núcleo del backend y seguridad es stack Microsoft.

## Diapositiva 5 — Seguridad y confidencialidad (punto fuerte)
- Autenticación con **JWT** y autorización RBAC en **22 controladores (97 endpoints)**.
- **Identidad desde el token (`IUsuarioActual`):** ningún servicio confía en IDs enviados por el cliente.
- **Adjuntos clínicos protegidos:** sin carpeta estática pública; descarga autenticada por `/api/uploads/{nombre}` con `Cache-Control: no-store`.
- **Confidencialidad por rol:** buscador global e historial de correos filtrados según rol/médico tratante; auditoría que oculta el contenido de tablas clínicas.

## Diapositiva 6 — Auditoría y notificaciones sectorizadas
- Interceptor automático sobre `SaveChangesAsync` (registra altas, bajas, modificaciones e ingresos con el usuario real).
- Casillas corporativas por sector (`@vitalis-salud.com`) con envío transaccional y trazabilidad paginada.

## Diapositiva 7 — Desafíos reales resueltos durante el desarrollo
Elegir 3 casos concretos para contar en 1 minuto:
1. **Fechas UTC en PostgreSQL** (`DateTimeKind.Unspecified` corregido con normalización y zona horaria de la clínica).
2. **Doble conteo de pagos en facturación** (detectado al escribir pruebas automatizadas).
3. **Hardening de privacidad** (cierre de `/uploads` estático, filtro por rol en buscador y correos).

## Diapositiva 8 — Calidad, pruebas y CI
- **273 pruebas en backend** (unitarias + integración con `WebApplicationFactory`).
- **87 pruebas en frontend** (16 suites en Vitest).
- **GitHub Actions CI:** compila, ejecuta todas las pruebas y audita dependencias (`dotnet` y `npm audit` con 0 vulnerabilidades).
- Recorrido completo automatizado con Playwright (claro, oscuro y móvil).

## Diapositiva 9 — Demostración en vivo
- Transición al navegador (`http://localhost:8080`) con datos de `DemoConsultorio` (~107 pacientes, 3 meses de historial real).
- Seguir el guion de [09-guion-demo-y-defensa.md](09-guion-demo-y-defensa.md).

## Diapositiva 10 — Conclusiones y trabajos futuros
- **Logrado:** sistema integral en producción/contenedores, seguro, auditado y validado con 360 pruebas automatizadas.
- **Trabajos futuros:** solicitud/reprogramación de turnos desde el Portal de Pacientes, concurrencia optimista (`RowVersion`) y recordatorios programados automáticos.
