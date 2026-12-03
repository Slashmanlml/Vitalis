/**
 * Fecha local (la del navegador, que es la de la clínica) en formato AAAA-MM-DD.
 *
 * Por qué existe: `toISOString()` devuelve la fecha en UTC. En Argentina
 * (UTC-3), a partir de las 21:00 UTC ya es el día siguiente, y una pantalla
 * que calculaba "hoy" así mostraba la sala de espera vacía a la noche y
 * proponía períodos que terminaban "mañana".
 */
export function fechaLocalISO(fecha: Date = new Date()): string {
  const anio = fecha.getFullYear();
  const mes = String(fecha.getMonth() + 1).padStart(2, '0');
  const dia = String(fecha.getDate()).padStart(2, '0');
  return `${anio}-${mes}-${dia}`;
}

/** Indica si un instante (ISO, normalmente en UTC) cae en el mismo día local que `dia`. */
export function esDelDiaLocal(fechaIso: string, dia: Date = new Date()): boolean {
  return fechaLocalISO(new Date(fechaIso)) === fechaLocalISO(dia);
}

/**
 * Los próximos `cantidad` días de atención (lunes a viernes) a partir de
 * `desde` inclusive, como fechas locales AAAA-MM-DD. Son los atajos de día
 * del selector de horario.
 */
export function proximosDiasHabiles(desde: Date = new Date(), cantidad = 10): string[] {
  const dias: string[] = [];
  const d = new Date(desde.getFullYear(), desde.getMonth(), desde.getDate());
  while (dias.length < cantidad) {
    if (d.getDay() !== 0 && d.getDay() !== 6) dias.push(fechaLocalISO(d));
    d.setDate(d.getDate() + 1);
  }
  return dias;
}

/** "2026-12-03" → Date local a medianoche (sin el corrimiento de `new Date('2026-12-03')`, que es UTC). */
export function desdeFechaLocalISO(iso: string): Date {
  const [a, m, d] = iso.split('-').map(Number);
  return new Date(a, m - 1, d);
}
