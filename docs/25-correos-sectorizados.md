# Correos sectorizados

Cada correo que manda Vitalis pertenece a un **sector** del consultorio. El
sector decide de qué casilla sale, a quién le llega la respuesta y quién lo
puede ver en el sistema. Además, los correos no llevan datos de salud.

## 1. Los tres sectores

| Sector | Correos | Sale de | Si el paciente responde | Lo ve en Notificaciones |
| --- | --- | --- | --- | --- |
| Recepción | Turno creado, confirmado, reprogramado, cancelado y recordatorio | `recepcion@vitalis-salud.com` | Le llega a recepción | Recepcionista y Administrador |
| Médicos | Aviso de consulta registrada y de receta nueva | `medicos@vitalis-salud.com` | Le llega a los médicos | El médico (solo sus pacientes) y Administrador |
| Cuenta y seguridad | Confirmar el correo, bienvenida, recuperar la contraseña, contraseña cambiada | `no-responder@vitalis-salud.com` | No se responde | Solo Administrador |

Facturación no tiene correos al paciente, así que no accede al historial.

El sector se deduce del evento que generó el correo
(`Vitalis.Domain/Constants/SectorCorreo.cs`). Un evento nuevo sin sector cae
en "Cuenta y seguridad": nunca sale desde la casilla de otro sector y solo lo
ve el Administrador. Una prueba automática falla si alguien agrega un evento
sin asignarle sector.

## 2. Quién ve qué (y por qué es seguro)

El filtro lo hace la API con el **rol del token**, no el navegador:

- `GET /api/EmailLogs` como Recepcionista devuelve solo correos de turnos,
  aunque el pedido diga `?sector=Medicos`.
- Como Médico, solo los avisos de consultas y recetas de **sus** turnos (el
  profesional se toma del token, nunca del pedido).
- Como Facturación o Paciente: 403.
- Simular y borrar registros de prueba: solo Administrador.

El historial guarda en cada correo de qué casilla salió (columna `Remitente`,
migración `RemitenteEnEmailLog`). Los registros anteriores quedan sin ese dato
y la pantalla lo indica.

## 3. Los datos de salud no viajan por correo

Antes, el correo de la consulta llevaba las indicaciones del médico y el de la
receta, los medicamentos con su dosis. Un correo se reenvía, queda abierto en
una compu compartida o lo lee otra persona en el celular: son datos de salud
(Ley 26.529, derechos del paciente e historia clínica; Ley 25.326, datos
personales).

Ahora esos correos **solo avisan** ("tenés una receta nueva") y tienen un
botón al portal. El contenido se ve en el portal, con sesión iniciada:

- **Indicaciones de tus consultas**: fecha, profesional e indicaciones. El
  motivo, el diagnóstico y la evolución quedan en la historia clínica.
- **Mis recetas**: medicamentos, dosis, frecuencia, duración y observaciones.

Los dos endpoints (`/api/portal/mis-indicaciones` y `/api/portal/mis-recetas`)
resuelven el paciente desde el token: nadie puede pedir lo de otro cambiando
un número.

## 4. Las casillas del personal

Cada usuario del personal entra a Vitalis con la casilla de su sector. Así,
si la recepcionista se olvida la contraseña, el enlace llega a la casilla de
recepción, que solo ella abre.

| Usuario de Vitalis | Casilla en Zoho Mail |
| --- | --- |
| Administrador | `admin@vitalis-salud.com`, alias de `jmachado@` |
| Médico (Dra. Laura Martínez) | `medicos@vitalis-salud.com` |
| Recepcionista | `recepcion@vitalis-salud.com` |
| Facturación | `facturacion@vitalis-salud.com` |

Con `no-responder@` y `jmachado@` son las 5 casillas del plan gratis de Zoho
Mail. El administrador usa un alias (hasta 30 por casilla, también en el plan
gratis) para no gastar una sexta.

En la demo hay una casilla por sector. En un consultorio real habría una por
persona (por ejemplo, cada médico la suya), con el mismo esquema.

Una base creada antes de este cambio se actualiza sola al arrancar: el correo
de cada usuario `@vitalis.local` pasa a la casilla de su sector, sin tocar
contraseñas, roles ni datos.

## 5. Configuración paso a paso

### 5.1 Crear las casillas en Zoho Mail

En <https://mailadmin.zoho.com>, como `jmachado@`:

1. **Usuarios → Agregar**, tres veces: `recepcion`, `medicos` y `facturacion`.
   Contraseña generada en Bitwarden (con símbolos), sin enviar las
   credenciales por correo.
2. Entrar una vez a cada casilla (ventana de incógnito) y activar la
   verificación en dos pasos con Google Authenticator. Guardar los códigos de
   recuperación en Bitwarden.
3. **Usuarios → jmachado → Direcciones de correo → Agregar alias**: `admin`.

### 5.2 Autorizar los remitentes en ZeptoMail

En <https://zeptomail.zoho.com> → Configuración → Correo electrónico →
`vitalis-salud.com` → **Agregar dirección del remitente**: `recepcion` y
`medicos`. La restricción de remitente queda activada: solo esas dos y
`no-responder` pueden mandar.

### 5.3 Decirle a Vitalis de qué casilla sale cada sector

```powershell
cd C:\Users\Tito\Proyectos\Vitalis\vitalis\backend\src\Vitalis.Api
dotnet user-secrets set "Notificaciones:Remitentes:Recepcion:Email" "recepcion@vitalis-salud.com"
dotnet user-secrets set "Notificaciones:Remitentes:Medicos:Email" "medicos@vitalis-salud.com"
```

Sin estas dos líneas todo sigue saliendo de `no-responder@`, como antes: nada
se rompe mientras no se configuren. En Docker son las variables
`Notificaciones__Remitentes__Recepcion__Email` y
`Notificaciones__Remitentes__Medicos__Email`.

### 5.4 Comprobar

1. Reiniciar la API.
2. Como Recepcionista, crear un turno para un paciente de prueba: el correo
   llega a tu Gmail (los `@email.com` se redirigen) **de**
   `recepcion@vitalis-salud.com`.
3. Como Médico, registrar la consulta y una receta: llegan dos avisos **de**
   `medicos@vitalis-salud.com`, sin indicaciones ni medicamentos.
4. En Notificaciones, cada rol ve solo lo suyo.

## 6. Para la defensa

- **Separación de funciones:** cada sector tiene su casilla y su acceso; nadie
  lee los correos de otro sector.
- **Mínimo privilegio:** cada rol ve en el sistema solo los correos de su
  sector, y el médico solo los de sus pacientes. Lo decide el servidor.
- **Privacidad por diseño:** los datos de salud nunca viajan por correo; se
  ven en el portal, con autenticación.
- **Trazabilidad:** cada correo queda registrado con remitente, destinatario,
  evento, fecha y estado (enviado, fallido o simulado).
