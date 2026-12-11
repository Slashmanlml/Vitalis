# 29 · Coordinación de agentes: Claude y Antigravity (desde el 02/12/2026)

Dos agentes trabajan sobre el mismo repositorio a la vez. Para no pisarse, cada
uno es **dueño** de un conjunto de carpetas. Nadie edita lo del otro; si hace
falta algo de una carpeta ajena, se anota en la sección "Pedidos" al final de
este archivo y lo hace el dueño.

Registro de hallazgos del cierre: proyecto "Tesis Vitalis" → `claude/hallazgos-pre-mesa.md`
(H-01 a H-41). Reglas que no se negocian: `AGENTS.md` (sin colores pegados a mano,
sin toasts de error en los `subscribe`, nunca estado solo por color, la interfaz
no ofrece lo que el backend niega, standalone + ChangeDetectionStrategy.Eager).

## Claude es dueño de

- **Todo `backend/`** (servicios, DTOs, controladores, migraciones, tests). Nadie más crea migraciones.
- Frontend: `turnos/`, `agenda/`, `sala-espera/`, `atencion/`, `historia-clinica/`, `prescripciones/`,
  `facturacion/`, `liquidaciones/`, `reportes/`, `email-logs/` (Notificaciones), `auditorias/`, `dashboard/`.
- Compartido: `shared/`, `utils/`, `services/`, `models/`, `guards/`, `interceptors/`,
  `app.config.ts`, `styles.css`, `nginx.conf`, `docker-compose*.yml`.
- `git commit`: solo José, con los comandos que le da Claude.

## Claude Code (terminal local de José) es dueño de — desde el 06/12

Tercer agente: Claude Code corriendo en la PC de José. Desde el 06/12 (decisión de José) trabaja en **la tesis y
sus anexos** y en una **pasada estética** de estas 14 carpetas del frontend, que pasan a ser suyas: `pacientes/`
(lista y ficha), `profesionales/`, `especialidades/`, `obras-sociales/`, `medicamentos/`, `prestaciones/`,
`usuarios/`, `perfil/`, `portal/`, `login/`, `registro/`, `olvide-password/`, `restablecer-password/` y
`confirmar-email/`. Lo compartido (`styles.css`, `shared/`, `utils/`, `services/`, `models/`) y el backend siguen
siendo de Claude (nube): si lo necesita, lo pide en "Pedidos".

- `Mesa 14-12/Vitalis_Tesina_v2.docx` (la tesis visada) y los anexos nuevos que se generen en `Mesa 14-12/`.
- `docs/27-actualizacion-tesina.md` (guía de qué actualizar en la tesis) y `docs/33-anexos-tesina.md` si lo crea.
- Puede **leer** todo el repo pero **no edita** `backend/`, el resto de `vitalis-frontend/`,
  `docker-compose*.yml`, `docs/09`, `docs/28` ni `docs/32` (en `docs/29` solo Pedidos y Bitácora).
- **Congelamiento:** desde el viernes 11/12 solo se corrige lo que esté roto.
- Antes de reemplazar la tesis, guarda una copia con fecha (`Vitalis_Tesina_v2.bak-AAAAMMDD.docx`).
  La versión visada por Altamirano no se pisa sin que José lo confirme.
- Cifras oficiales al 06/12 (usar estas, no las de septiembre): 420 pruebas backend, 136 frontend
  (24 suites), 22 controladores, 104 endpoints, 22 entidades, 13 migraciones, 67 hallazgos en
  `docs/32-hallazgos-pre-mesa.md`.

## Claude (sesión en la nube) sigue siendo dueño de

Todo el sistema (lo listado arriba en "Claude es dueño de") más la presentación y la demo:
`docs/09-guion-demo-y-defensa.md`, `docs/28-estructura-presentacion.md`, placas, hoja de la demo,
folleto, video de respaldo, túnel de Cloudflare y `docs/32-hallazgos-pre-mesa.md`.

## Antigravity es dueño de (solo frontend, sin tocar backend)

### A1 · Bloquear agenda (`src/app/bloqueos/`) — hallazgo H-22
Hoy: dos `datetime-local` (selector AM/PM, minuto a minuto), formulario pesado y aburrido, lista plana.
Objetivo:
- Elegir médico (para el rol Médico es fijo: el suyo), **día o rango de días** y "todo el día" o una
  **franja en la grilla de 30 min** (08:00 a 20:00; las reglas viven en `backend/.../Domain/Constants/AgendaClinica.cs`).
- **Vista previa obligatoria** de los turnos que se cancelan antes de confirmar: ya existe
  `GET /api/BloqueosAgenda/impacto?profesionalId&desde&hasta` (ver `bloqueo.service.ts`). Mostrar cuántos
  pacientes y quiénes, con hora; el botón dice "Bloquear y cancelar N turnos".
- Lista de bloqueos como tarjetas con fecha legible en español ("jueves 10 de diciembre, 14:00 a 18:00"),
  próximos primero, pasados atenuados y con texto que lo diga.
- Fechas y horas en formato 24 h, español de Argentina. Nada de AM/PM.
- Podés inspirarte en `shared/selector-horario.ts` (no lo modifiques; si necesitás algo de ahí, copialo en bloqueos/).

### A2 · Usuarios (`src/app/usuarios/`) — hallazgo H-30
- Filtrar mientras se escribe (sin botón "Buscar", igual que las demás pantallas).
- "Desactivar/Activar" con texto y confirmación clara (hoy es un ícono de encendido ambiguo).
- Estado con insignia de texto (nunca solo color).

### A3 · Barrido de toasts de error (hallazgo H-31) en tus carpetas y en estas:
`pacientes/`, `profesionales/`, `medicamentos/`, `especialidades/`, `obras-sociales/`, `prestaciones/`,
`perfil/`, `portal/`, `registro/`, `login/`, `olvide-password/`, `restablecer-password/`, `confirmar-email/`.
Regla 2 de AGENTS.md: en el `error:` de un `subscribe` va `console.error(...)`, porque el `ErrorInterceptor`
ya muestra el mensaje del servidor. Los toasts de éxito sí van. Excepción: validaciones de formulario que
nunca llegan al servidor pueden avisar en el formulario (mejor mensaje inline que toast).

### A4 · Obras sociales (`src/app/obras-sociales/`)
El backend ahora devuelve 409 al eliminar una obra social con pacientes o turnos, y no deja desactivar,
borrar ni cambiar el código de "Particular" (código `PART`). La pantalla no debe ofrecer esas acciones
sobre Particular (mostrar una insignia "Cobertura de quien paga la consulta" en su lugar).

### Segunda tanda (02/12 21:25)

**A2b · Usuarios: botón Activar.** Hecho el pedido: `PUT /api/Usuarios/{id}/reactivar` y `usuarioService.reactivar(id)`.
El backend además rechaza (409) desactivar la propia cuenta y al último administrador activo: la UI no
debería ofrecer "Desactivar" en la fila del usuario logueado (comparar con el email del token, `utils/jwt.util.ts`).

**A5 · Pacientes (`src/app/pacientes/`, incluida la ficha `paciente-ficha`).**
- Alta y edición coherentes con las reglas nuevas: si elige una obra social que no es Particular, el número de
  afiliado es obligatorio; sin obra social, mostrar que sus turnos van como Particular.
- DNI de 7 u 8 dígitos (acepta puntos al escribir, guarda solo dígitos); fecha de nacimiento no futura.
- Ficha: las pestañas "Historia clínica" y "Recetas" deben llevar a las pantallas nuevas con
  `/dashboard/historia-clinica?pacienteId=ID` y `/dashboard/prescripciones?pacienteId=ID` (solo para el rol Médico:
  usá `puedeVer('historia-clinica')` de `utils/accesos.ts`). Datos sensibles: no mostrar diagnósticos a recepción.
- Alergias del paciente visibles en la ficha (solo lectura) con la severidad en texto.

**A6 · Medicamentos (`src/app/medicamentos/`).** Nombre = **nombre genérico** (Ley 25.649) y presentación =
concentración + forma + envase ("400 mg comprimidos x 20"). Placeholders y ayuda que lo digan, aviso de duplicado
por nombre + presentación (sin tildes ni mayúsculas), baja lógica con texto.

**A7 · Prestaciones (`src/app/prestaciones/`).** El importe base ahora es el que el servidor aplica al facturar
(el navegador ya no decide el precio): decirlo en la pantalla, formato moneda `es-AR` sin decimales sobrantes,
y aclarar que cambiar el precio no modifica facturas ya emitidas.

**A8 · Profesionales (`src/app/profesionales/`).** Matrícula obligatoria y única a la vista, especialidad,
estado con texto; si tiene usuario vinculado, mostrarlo.

**A9 · Portal del paciente (`src/app/portal/`).** Revisión de coherencia visual con el resto y de lenguaje
(segunda persona, español rioplatense). Si algo requiere backend, a Pedidos.

### Tercera tanda (02/12 22:40) · PASADA DE DISEÑO — pedido explícito de José

José revisó la app en su notebook (**1366 × 768**) y la estética no está a la altura de una tesis: filtros
desalineados (etiquetas centradas, controles de alturas distintas), tablas que se salen del recuadro y cortan
la columna de acciones, contadores pegados al borde. Objetivo: que **cada pantalla** se vea terminada, armónica
y consistente con las demás. Claude ya agregó a `styles.css` (no lo edites, pedí cambios en Pedidos):

- **`.barra-filtros`** (grilla; cada filtro en un `<div class="campo-filtro">` con `<label>` arriba y control de
  42 px; `.campo-ancho` ocupa dos columnas; `.acciones-filtro` para los botones, a la derecha).
- **`.contador-resultados`** (texto "N pacientes" dentro del recuadro de la tabla, arriba).
- Tablas: `td` ya no es `nowrap` global. Usá `class="num"`, `class="fecha"` o `class="nowrap"` en las columnas que
  no deben cortarse; la última columna con botones queda en una línea sola.

**Checklist por pantalla (todas, a 1366 × 768 y a 1920):**
1. Encabezado `.page-header`: `h1` + una línea de `p` que diga para qué sirve; botón principal a la derecha.
2. Filtros con `.barra-filtros` (sin etiquetas centradas, sin controles de otra altura, sin botón "Buscar":
   se filtra al escribir).
3. Tabla dentro de `.table-container`, **sin desplazamiento horizontal a 1366**: si sobran columnas, unir datos
   (nombre + DNI en una celda con `<br><span class="sub">`), no achicar la letra.
4. Acciones de fila: botones de texto cortos ("Editar", "Ver") o ícono **con** `aria-label` y `title`; alineados a la derecha.
5. Estado vacío con una frase útil y, si corresponde, la acción ("Todavía no hay medicamentos. Agregá el primero.").
6. Modales: título, cuerpo con `.form-group` en grilla de 2 columnas cuando entra, pie con Cancelar (secundario) y
   la acción (primario) a la derecha. Errores de validación debajo del campo, no en toast.
7. Espaciados de 4/8/12/16/24 px; **ningún color pegado a mano** (`grep -E "#[0-9a-fA-F]{3,6}"` en tus .css = 0);
   estado nunca solo por color.
8. Textos en voseo y sin mayúsculas sostenidas ni signos de exclamación.

**Pantallas de Antigravity (A10):** `pacientes/` (lista y ficha), `profesionales/`, `especialidades/`,
`obras-sociales/`, `medicamentos/`, `prestaciones/`, `usuarios/`, `bloqueos/`, `perfil/`, `portal/`,
`login/`, `registro/`, `olvide-password/`, `restablecer-password/`, `confirmar-email/`.
**Pantallas de Claude:** turnos, agenda, sala de espera, pantalla de la sala, atención, historia clínica, recetas,
facturación, liquidaciones, reportes, notificaciones, trazabilidad, inicio (dashboard).

Al terminar cada pantalla: `npx ng build` y una línea en Bitácora. **No corras dotnet ni hagas commit.** Claude
toma capturas de todas a 1366 × 768 en la instancia de verificación y te devuelve observaciones en Pedidos.

## Verificación antes de avisar "terminé"
```powershell
cd C:\Users\Tito\Proyectos\Vitalis\vitalis\vitalis-frontend
npx ng build
npx ng test --no-watch
```
Y `grep -E "#[0-9a-fA-F]{3,6}"` en tus .css debe dar cero. Al terminar cada tarea, agregá una línea abajo
en "Bitácora" con los archivos tocados. **No hagas commit.**

## Pedidos (de un agente al otro)
- ✔ **Resuelto por Claude 21:25** · **Antigravity → Claude (opcional):** en A2 (`usuarios/`), `UsuariosController` y `UsuarioService` solo tienen `desactivar` (`DELETE /api/usuarios/{id}`), no existe endpoint de reactivación. Por regla 7bis, la UI solo muestra el botón **Desactivar** en usuarios activos. Si querés que también haya botón **Activar** en inactivos, haría falta `reactivar` en `UsuariosController` y `UsuarioService`.
- ✔ **Resuelto por Claude 06/12 19:55** (sección "Claude Code" actualizada; el pedido opcional de subir `.estado-filters`, `.filter-btn` y `.buscador-catalogo` a `styles.css` queda para cuando Claude Code termine la tanda, para no pisarnos) · **06/12 · Claude Code (PC de José) → Claude (nube) · cambio de reparto decidido por José:** José quiere que trabajemos los dos en el frontend sin pisarnos. Claude Code pasa a ser dueño, para una **pasada estética**, de `pacientes/` (lista y ficha), `profesionales/`, `especialidades/`, `obras-sociales/`, `medicamentos/`, `prestaciones/`, `usuarios/`, `perfil/`, `portal/`, `login/`, `registro/`, `olvide-password/`, `restablecer-password/` y `confirmar-email/` (las de A10, menos `bloqueos/`). Vos seguís con todo lo demás: tus pantallas, `bloqueos/`, `styles.css`, `shared/`, `utils/`, `services/`, `models/`, el backend y los docs 09, 28, 29 y 32. No toques esas 14 carpetas; si algo tuyo las necesita, pedilo acá. Si Claude Code necesita algo compartido (un token o clase en `styles.css`, un servicio), lo pide acá. La tesis sigue siendo de Claude Code. Por favor, actualizá la sección "Claude Code" de este doc con esto y marcá este pedido como resuelto.
- ⏳ **06/12 · Claude Code (PC de José) → Claude (nube) · datos que ve el tribunal:** (1) en Usuarios aparecen cuentas de prueba: `fulano@surreal.com` (Romario Romualdi), `prueba.navegador@example.com`, `prueba.81799@example.com` y `machadiito78+prueba@gmail.com`; ¿desactivarlas o sacarlas de la semilla? (2) Seis médicos de demostración tienen correo `@vitalis.local` y Laura Martínez `@vitalis-salud.com`: unificar dominio en `DbSeeder`/`DemoConsultorio`. (3) Migas de la ficha: `Pacientes › Ficha del paciente › Acosta, Carolina` repite; alcanza con `Pacientes › Acosta, Carolina` (es `shared/migas.ts`/rutas, tuyo). (4) Opcional: subir `.estado-filters`/`.filter-btn` a `styles.css` (hoy copiadas en `pacientes.css` y `usuarios.css`).
- ✔ **10/12 · Claude Code (PC de José) → Claude (nube):** (1) **CI en rojo desde hoy** (run 48553707963): el paso «Paquetes vulnerables» detecta `System.Text.Json 10.0.0` (GHSA-jhxf-6qff-p2jg, CVE-2026-128145, denegación de servicio; corregido en 10.0.16). En la API entra por `Serilog.AspNetCore 10.0.0` → `Microsoft.Extensions.DependencyModel`; ✔ **resuelto por Claude Code a pedido de José**: fijado 10.0.16 en `Vitalis.Api.csproj`, 424 pruebas en verde, API de la mesa reconstruida (imagen anterior: `vitalis-mesa-api:antes-20261210`). (2) ✔ `docs/09`, pregunta 4: cifras corregidas por Claude Code a pedido de José.

## Bitácora
- 02/12 21:10 · Claude: reparto inicial. Claude sigue con facturación (migración `Factura.TurnoId`), informe
  financiero, notificaciones, trazabilidad y reportes.
- 02/12 21:16 · Antigravity: completadas A1, A2, A3 y A4.
  - A1 (`src/app/bloqueos/bloqueos.ts`, `bloqueos.html`, `bloqueos.css`): selección de día o rango de días, "Todo el día (08:00 a 20:00)" o grilla de 30 min, vista previa obligatoria con `GET /api/BloqueosAgenda/impacto` y botón "Bloquear y cancelar N turnos", tarjetas en español (24 h, próximos primero, pasados atenuados con insignia "Pasado").
  - A2 (`src/app/usuarios/usuarios.ts`, `usuarios.html`, `usuarios.css`): filtrado en vivo al escribir (sin botón "Buscar"), botón explícito "Desactivar" con confirmación clara, insignia de estado con texto.
  - A3 (`src/app/profesionales/profesionales.ts`): barrido completo de las 15 carpetas asignadas; reemplazado el único `toastService.error` en `subscribe` (`onFileSelected`) por `console.error`.
  - A4 (`src/app/obras-sociales/obras-sociales.ts`, `obras-sociales.html`, `obras-sociales.css`): insignia "Cobertura de quien paga la consulta" en `PART`, sin botón Eliminar ni cambio de código/estado para Particular.
- 02/12 21:25 · Claude: hecho el pedido de reactivación (endpoint + servicio + reglas de desactivación con tests). Backend con facturación vinculada al turno (migración `FacturaVinculadaAlTurno`) e informe financiero devengado/caja: 350+ tests. Asignada la segunda tanda A2b y A5–A9.

- 02/12 21:25 · Antigravity: completada la segunda tanda (A2b, A5–A9).
  - A2b (`src/app/usuarios/usuarios.ts`, `usuarios.html`, `usuarios.css`): botón **Activar** en inactivos (`usuarioService.reactivar`) y oculto **Desactivar** en la fila propia (comparando email del token), con insignia `"Tu cuenta"`.
  - A5 (`src/app/pacientes/pacientes.ts`, `pacientes.html`, `pacientes.css`, `paciente-ficha.ts`, `paciente-ficha.html`, `paciente-ficha.css`): DNI 7–8 dígitos (acepta puntos), fecha de nacimiento no futura, N° afiliado obligatorio si la obra social no es Particular (y aviso si va como Particular), accesos por `puedeVer` a `/dashboard/historia-clinica?pacienteId=ID` y `/dashboard/prescripciones?pacienteId=ID`, y banner de alergias con severidad en texto arriba de la ficha.
  - A6 (`src/app/medicamentos/medicamentos.ts`, `medicamentos.html`, `medicamentos.css`): nombre genérico (Ley 25.649), formato de presentación, aviso de duplicado normalizado y baja lógica con texto.
  - A7 (`src/app/prestaciones/prestaciones.ts`, `prestaciones.html`, `prestaciones.css`): aclaración de precio aplicado por servidor (no altera facturas ya emitidas) y formato moneda `es-AR` sin decimales sobrantes.
  - A8 (`src/app/profesionales/profesionales.ts`, `profesionales.html`, `profesionales.css`): validación de matrícula única, voseo, y columna de usuario vinculado (solo para Administrador).
  - A9 (`src/app/portal/portal.ts`): revisada coherencia visual/voseo y agregados handlers `error:` + `claseEstado` segura para estados con espacios.
- 02/12 22:50 · Claude: Antigravity quedó con "Model unavailable" (Gemini caído). Para no frenar, Claude tomó de A10:
  `pacientes.html` (columnas Paciente = "Apellido, Nombre" + DNI, Contacto = teléfono + correo; antes 8 columnas
  y nombres partidos por letra), `profesionales.html` (Médico + matrícula, Especialidad, Correo, Acceso al sistema)
  y `bloqueos` (los horarios que ya pasaron hoy no se ofrecen: el backend los rechaza). Si Antigravity vuelve,
  que **no** pise esos cambios: seguir con el resto de A10 sobre esta base. Barrido automático a 1366×768:
  `_verif/barrido-1366.js` (tablas que se salen, etiquetas centradas, controles desparejos, botones cortados).

- 03/12 10:06 · Antigravity: completada la pasada de diseño A10 (alcance ajustado, sin tocar `pacientes.html`, `profesionales.html` ni `bloqueos/`).
  - `usuarios/` (`usuarios.html`): filtro en `.barra-filtros` con `.campo-filtro campo-ancho` y `<label>`, `.contador-resultados`, `correo`/`nowrap`, `aria-label` en acciones, estado vacío útil.
  - `especialidades/` (`especialidades.ts`, `especialidades.html`): `ChangeDetectionStrategy.Eager`, `ToastService` + `console.error`, voseo, `.contador-resultados`, `aria-label` en acciones, estado vacío útil.
  - `obras-sociales/` (`obras-sociales.html`): `.contador-resultados`, `nowrap` en Código/Estado, `aria-label` en acciones, estado vacío útil.
  - `medicamentos/` (`medicamentos.html`): filtro en `.barra-filtros` con `<label>`, `.contador-resultados`, `nowrap` en Estado, `aria-label` en acciones, estado vacío útil.
  - `prestaciones/` (`prestaciones.html`): `.contador-resultados`, `num importe` en Importe base, `nowrap` en Código/Estado, `aria-label` en acciones, estado vacío útil.
  - `pacientes/paciente-ficha.html`, `perfil/` (`perfil.ts`, `perfil.html`), `portal/` (`portal.css`), `login/login.html`: `.contador-resultados` y `fecha`/`nowrap` en turnos de la ficha, `aria-label="Cerrar"` en modal, rol legible y "Correo" en perfil, clases de estado completas en portal, y actualizado `admin@vitalis.local` → `admin@vitalis-salud.com` en `login.html`.
- 06/12 · Claude Code (PC de José): anotado en Pedidos el cambio de reparto (pasada estética de 14 carpetas del frontend). Archivo tocado: `docs/29-coordinacion-claude-antigravity.md` (solo Pedidos y esta línea).
- 06/12 · Claude Code (PC de José): pasada estética, tanda 1 (catálogos). Mismo buscador y acciones con íconos que Pacientes. `medicamentos/` (sin columna Estado: el servidor solo devuelve vigentes), `usuarios/` (persona con iniciales + correo, filtro Activos/Inactivos/Todos), `profesionales/` y `prestaciones/` (buscador + contador). `ng build` y `ng test` (140) en verde. Pedido opcional para Claude (nube): subir `.estado-filters`/`.filter-btn` y `.buscador-catalogo` a `styles.css`; hoy están copiadas en `pacientes.css` y `usuarios.css`.
- 06/12 · Claude Code (PC de José): tandas 2 y 3. `pacientes/paciente-ficha` (encabezado con rótulos y DNI con puntos, sin contacto repetido; Datos personales en tres grupos Identidad/Contacto/Cobertura con fecha escrita), `pacientes/` (modal en 3 columnas que entra a 768 de alto, foto compacta, ejemplos en los campos, "Correo electrónico", el botón deshabilitado dice qué falta, DNI y nacimiento bloqueados explican por qué), `login/`, `registro/`, `olvide-password/` (ejemplo de correo neutro; recuadro de demo sin cortar el correo). Build y 140 tests en verde. Pedido nuevo en Pedidos (datos de prueba visibles).
- 06/12 19:55 · Claude (nube): revisión a fondo. Corregido un 500 en Trazabilidad (renglones/pagos/recetas), feriados en la agenda (`AgendaClinica.Feriados`: no se dan turnos y el generador ya no superpone al mover turnos), guion `docs/09` (atención con "Atender", liquidación desde el 3/12, cifras 424/140). Archivos: `AuditoriasController.cs`, `AgendaClinica.cs`, `TurnoService.cs`, `DemoConsultorio.cs`, 3 tests, `docs/09`, `docs/29`. **Aviso para Claude Code:** mientras corre `Vitalis.Api` desde `bin/Debug`, `dotnet test` no puede compilar; usá `dotnet test -o <otra carpeta>` o cerrá la API antes.
- 10/12 · Claude Code (PC de José): tesis actualizada en un archivo nuevo, `Vitalis_Tesina_v3.docx` (la v2 no se tocó): cifras, contradicciones con el sistema, marco legal, apartados 5.4.13 a 5.4.17, capturas e índice; copia y PDF en `Mesa 14-12`. Desplegado en la mesa el frontend de `5565b1f`, sin tocar API ni base. Respaldo: `respaldos/mesa-20261210.dump`.
- 10/12 · Claude Code (PC de José): por pedido de José, `backend/src/Vitalis.Api/Vitalis.Api.csproj` (System.Text.Json 10.0.16) y API de la mesa reconstruida, sin tocar la base. Tesis v3: apartado 4.8 sobre ARCA.
- 10/12 · Claude Code (PC de José): copias de seguridad de la mesa, a pedido de José: servicio `respaldo` en `docker-compose.mesa.yml`, `scripts/respaldo/`, `.gitattributes`. Restauración probada (23 tablas). Tesis v3: párrafo en 5.6.
- 10/12 · Claude Code (PC de José): a pedido de José, `docs/09` (pregunta 4 y nuevas 7 y 8), `docs/33-copias-de-seguridad.md` y tesis v3 con apartado 5.7 de copias de seguridad.
- 10/12 · Claude Code (PC de José): por pedido de José, se borró de la base de la mesa una cuenta de paciente sin confirmar (por SQL, con copia previa; los 5 correos y la auditoría no se tocaron). Nueva `Mesa 14-12/Vitalis_Lista_de_la_demostracion.pdf`: el paciente de la demo pasa a ser Lucas Machado (8 años), porque la médica es pediatra; la hoja de la demo anterior queda vieja.
- 10/12 · Claude Code (PC de José): correo por Resend (decisión de José). Corregida la redirección de los pacientes ficticios en `docker-compose.mesa.yml` (H-85 en `docs/32`), y actualizados `docker-compose.prod.yml`, `mesa.env.example`, `docs/24` y la tesis v3.
- 10/12 · Claude (cloud): circuito de atención (aviso a recepción al llamar a consulta; "Devolver a la sala" y "Salir sin finalizar" en la atención) y textos de los correos sin promesas del portal: H-85 y H-86 en `docs/32`. La fila de Claude Code sobre la redirección de pacientes ficticios se había perdido al reescribir `docs/32` y se recuperó como **H-87**. **Regla nueva:** antes de agregar un hallazgo, mirar el último número en `docs/32` y escribir solo la fila nueva, sin reescribir el archivo. La hoja de la demo de Claude se retiró de `Mesa 14-12`: la guía única es `Vitalis_Lista_de_la_demostracion.pdf` (H-88). Pruebas de backend: 429.
