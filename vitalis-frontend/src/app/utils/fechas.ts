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
