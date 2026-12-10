# Copias de seguridad y recuperación

Contenedor `vitalis-mesa-respaldo` (`docker-compose.mesa.yml`) y scripts en `scripts/respaldo/`.

| Aspecto | Cómo es |
|---|---|
| Qué se copia | La base completa y los archivos adjuntos |
| Cuándo | Al arrancar la mesa, cada 24 horas y cuando se pida |
| Dónde queda | `Vitalis\respaldos\automaticos`, fuera de los contenedores y del repositorio |
| Cuánto se guarda | 14 días |
| Cómo se verifica | Huella SHA-256 y restauración en una base aparte, comparando los registros de cada tabla |
| Pérdida máxima | Un día de trabajo, con el equipo encendido |

## Uso (con Docker abierto)

Con doble clic, en `scripts\respaldo`:

- **Hacer copia**: una copia en el momento.
- **Probar restauracion**: copia, restaura en una base aparte y compara. No toca los datos. **Es la que conviene mostrar.**

Volver a una copia (pide escribir RESTAURAR y antes guarda el estado actual):

```powershell
cd C:\Users\Tito\Proyectos\Vitalis\vitalis\scripts\respaldo
powershell -ExecutionPolicy Bypass -File .\respaldo.ps1 restaurar vitalis_FECHA.dump
```

Los adjuntos quedan en `adjuntos_FECHA.tar.gz`; la restauración es de la base, los adjuntos se recuperan a mano.

## Prueba del 10/12/2026

- Copia completa restaurada: 23 tablas y 15.044 registros, iguales a los del sistema.
- Pérdida simulada (una tabla vaciada en una base de ensayo): recuperada completa.
- Archivo dañado: rechazado por la huella.

## Límite conocido

Las copias están en el mismo equipo: hay que pasarlas a un pendrive. En producción (`docker-compose.prod.yml`) el respaldo también es diario.
