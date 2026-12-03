import { normalizar } from './busqueda';

export interface AlergiaRegistrada {
  sustancia: string;
  severidad?: string;
  activa?: boolean;
}

/**
 * Alergias activas del paciente que coinciden con un medicamento.
 *
 * Es una ayuda, no un sistema de interacciones: compara textos (sin tildes ni
 * mayúsculas) en los dos sentidos, para que "Penicilina" avise ante
 * "Amoxicilina + penicilina" y "AINE" no pase en silencio si el médico lo
 * escribió así. Lo que no coincide por texto no se detecta: por eso, además, la
 * ficha muestra siempre todas las alergias arriba.
 */
export function alergiasQueCoinciden<T extends AlergiaRegistrada>(alergias: T[], medicamento: string): T[] {
  const med = normalizar(medicamento);
  if (!med) return [];
  return alergias.filter(a => {
    if (a.activa === false) return false;
    const sus = normalizar(a.sustancia);
    return sus.length >= 3 && (med.includes(sus) || sus.includes(med));
  });
}

/** Severidad legible y su nivel, para ordenar y para la insignia (nunca solo color). */
export function nivelSeveridad(severidad?: string): 0 | 1 | 2 {
  const s = normalizar(severidad);
  if (s.startsWith('sever') || s.startsWith('grave') || s.startsWith('anafil')) return 2;
  if (s.startsWith('moder')) return 1;
  return 0;
}
