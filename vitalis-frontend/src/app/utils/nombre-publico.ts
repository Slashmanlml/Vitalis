/**
 * Nombre de un paciente tal como puede mostrarse en un lugar público (la
 * pantalla de la sala de espera): primer nombre e inicial del apellido.
 *
 * "Felipe Kowalski" → "Felipe K."; "María José Pérez Gil" → "María G.".
 * La pantalla la ve cualquiera que esté en la sala: el apellido completo
 * junto con el nombre del médico ya dice qué especialidad consulta cada uno.
 */
export function nombrePublico(nombreCompleto: string | null | undefined): string {
  const partes = (nombreCompleto ?? '').trim().split(/\s+/).filter(p => p.length > 0);
  if (partes.length === 0) return 'Paciente';
  if (partes.length === 1) return partes[0];
  const inicial = partes[partes.length - 1].charAt(0).toLocaleUpperCase('es-AR');
  return `${partes[0]} ${inicial}.`;
}
