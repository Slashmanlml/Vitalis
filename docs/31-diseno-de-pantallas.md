# 31 · Diseño de pantallas de Vitalis (regla para Claude, Antigravity y DeepSeek)

Vigente desde el 03/12/2026. Complementa `AGENTS.md` (colores, toasts, roles). Si una pantalla
no cumple esto, **no está terminada**, aunque compile y pase los tests.

## 1. Para quién es y qué tiene que transmitir
Un consultorio chico: **recepción** (rápido, buscar y confirmar), **la médica** (leer la historia y
registrar sin clics de más), **administración** (cuentas, control, trazabilidad). El tono es el de un
**registro clínico**: sobrio, legible, confiable. Nada de "dashboard de startup".

## 2. Tokens (ya existen en `styles.css`; no inventar otros)
| Rol | Token | Uso |
|---|---|---|
| Fondo | `--bg-primary` (porcelana #F1F4F3) | Fondo de página |
| Superficie | `--bg-card` | Recuadros |
| Tinta | `--text-primary` (#13262C) | Texto principal |
| Acento | `--color-primary` (verde clínico #0B6B66) | **Solo** acción principal, selección y foco |
| Alerta | `--color-danger` | **Solo** alergias, errores y acciones destructivas |
| Tipografía | Newsreader (títulos de página) + Geist (todo lo demás) | Nunca más de estas dos |

## 3. Esqueleto único de pantalla
```
┌ migas: Inicio › Sección › Pantalla › (detalle)          [‹ Volver] ┐
│ Título (Newsreader)                              [Acción principal] │
│ Una línea: para qué sirve la pantalla                               │
├─────────────────────────────────────────────────────────────────────┤
│ Contexto (paciente elegido / período) — UNA sola vez                │
├─────────────────────────────────────────────────────────────────────┤
│ Filtros (.barra-filtros)                                            │
│ Contenido: tabla para listas, recuadros solo para resúmenes         │
└─────────────────────────────────────────────────────────────────────┘
```
- Texto alineado a la izquierda. Números a la derecha en tablas.
- **El paciente aparece una sola vez** por pantalla (banda de contexto). Nunca en un buscador *y* en una cabecera.
- Una sola acción principal (botón lleno) por pantalla; el resto, secundarios.

## 4. Reglas que se notan
1. **Sin mayúsculas sostenidas** en etiquetas ("ATENCIÓN EN CURSO" → "Atención en curso").
2. **Sin cadenas con puntos medios** para datos ("4 años · DNI · OSDE"): cada dato con su rótulo
   (`<dl>`: Edad 4 años — DNI 57.345.384 — Cobertura OSDE).
3. Listas = **tablas**; tarjetas solo para resúmenes de 3 a 5 números.
4. **Estado = ícono + texto**, nunca solo color.
5. **Botón deshabilitado siempre dice por qué** ("Para continuar falta: el motivo").
6. Errores de un campo debajo del campo; el foco va al primer campo con error.
7. **Placeholders como ejemplo** ("Ej.: dolor lumbar de tres días"), nunca parecidos a un dato cargado.
8. Fechas en español y escritas ("jueves 3 de diciembre"), aunque el navegador muestre mm/dd.
9. Nada se sale del recuadro a **1366 × 768**; ninguna palabra se parte; acciones de fila a la derecha.
10. Movimiento solo como respuesta a una acción (abrir, desplegar, confirmar). Nada que se mueva solo.

## 5. Por rol
| Rol | Ve | No ve |
|---|---|---|
| Médica | Sus pacientes de hoy, atención, historia clínica, recetas, su agenda y bloqueos | Acciones de recepción (confirmar, "en sala", altavoz, pantalla de la tele), facturación |
| Recepción | Agenda, sala, pacientes, bloqueos | Contenido clínico |
| Administración | Todo lo administrativo, trazabilidad y seguridad | Contenido clínico (Ley 26.529) |

## 6. Datos clínicos y privacidad (visible en la interfaz)
- La historia clínica muestra el aviso de confidencialidad con su marco legal y **quién la abrió**.
- Fuera del sistema (correos, pantalla de la sala) van los **datos mínimos**: nombre e inicial, sin diagnóstico ni cobertura.

## 7. Cómo se verifica
`_verif/barrido-1366.js` (desbordes, etiquetas, controles, botones cortados, consola) **y** captura mirada
por una persona o por Claude con la skill `frontend-design` / `design-critique`. Sin las dos, no se entrega.
