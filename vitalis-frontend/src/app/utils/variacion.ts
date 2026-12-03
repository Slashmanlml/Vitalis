/**
 * Comparación con el período anterior, dicha en palabras (H-25).
 * El signo va en el texto ("más" / "menos"), no solo en un color.
 */
export interface Variacion {
  texto: string;
  sentido: 'sube' | 'baja' | 'igual' | 'sin-base';
}

/** Variación de una cantidad: "12 % más que el período anterior (25)". */
export function variacion(actual: number, anterior: number): Variacion {
  if (anterior === 0) {
    return actual === 0
      ? { texto: 'igual que el período anterior (0)', sentido: 'igual' }
      : { texto: `el período anterior no tuvo (0)`, sentido: 'sin-base' };
  }
  const cambio = Math.round(((actual - anterior) / anterior) * 100);
  if (cambio === 0) return { texto: `igual que el período anterior (${anterior})`, sentido: 'igual' };
  return cambio > 0
    ? { texto: `${cambio} % más que el período anterior (${anterior})`, sentido: 'sube' }
    : { texto: `${-cambio} % menos que el período anterior (${anterior})`, sentido: 'baja' };
}

/** Variación de una proporción, en puntos: "3 puntos más que el período anterior (12 %)". */
export function variacionEnPuntos(actual: number | null | undefined, anterior: number | null | undefined): Variacion {
  if (actual == null || anterior == null) return { texto: 'sin base de comparación', sentido: 'sin-base' };
  const a = Math.round(actual * 100), b = Math.round(anterior * 100);
  if (a === b) return { texto: `igual que el período anterior (${b} %)`, sentido: 'igual' };
  const d = Math.abs(a - b);
  return { texto: `${d} ${d === 1 ? 'punto' : 'puntos'} ${a > b ? 'más' : 'menos'} que el período anterior (${b} %)`, sentido: a > b ? 'sube' : 'baja' };
}

/** "2/11 al 6/11/2026" a partir de dos fechas 'aaaa-mm-dd'. */
export function etiquetaPeriodo(desde: string, hasta: string): string {
  const [ad, md, dd] = desde.split('-').map(Number);
  const [ah, mh, dh] = hasta.split('-').map(Number);
  const inicio = ad === ah ? `${dd}/${md}` : `${dd}/${md}/${ad}`;
  return `${inicio} al ${dh}/${mh}/${ah}`;
}
