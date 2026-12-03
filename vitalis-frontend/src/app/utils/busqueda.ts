/**
 * Búsqueda de personas tolerante a la forma en que se escribe un nombre.
 *
 * En recepción se busca como se puede: "rodriguez" sin tilde, el DNI con o sin
 * puntos, el apellido antes que el nombre. Antes había que bajar con la ruedita
 * por un desplegable de más de cien pacientes.
 */

/** Minúsculas, sin tildes ni diéresis, sin espacios de más. */
export function normalizar(texto: string | null | undefined): string {
  return (texto ?? '')
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .toLowerCase()
    .replace(/\s+/g, ' ')
    .trim();
}

export interface PersonaBuscable {
  nombre: string;
  apellido: string;
  dni: string;
}

/**
 * Devuelve las personas que contienen TODAS las palabras buscadas, en nombre,
 * apellido o DNI (el DNI se compara sin puntos). Primero las que empiezan con
 * lo escrito, después el resto; dentro de cada grupo, por apellido.
 */
export function filtrarPersonas<T extends PersonaBuscable>(personas: T[], termino: string, maximo = 8): T[] {
  const palabras = normalizar(termino).replace(/\./g, '').split(' ').filter(Boolean);
  if (palabras.length === 0) return [];

  const conPuntaje = personas
    .map(p => {
      const nombre = normalizar(p.nombre);
      const apellido = normalizar(p.apellido);
      const dni = (p.dni ?? '').replace(/\D/g, '');
      const texto = `${nombre} ${apellido} ${dni}`;
      if (!palabras.every(w => texto.includes(w))) return null;
      const empieza = palabras.some(w => nombre.startsWith(w) || apellido.startsWith(w) || dni.startsWith(w));
      return { p, puntaje: empieza ? 0 : 1, orden: `${apellido} ${nombre}` };
    })
    .filter((x): x is { p: T; puntaje: number; orden: string } => x !== null);

  conPuntaje.sort((a, b) => a.puntaje - b.puntaje || a.orden.localeCompare(b.orden, 'es'));
  return conPuntaje.slice(0, maximo).map(x => x.p);
}

/** DNI con separador de miles, como se lee en Argentina: 30.123.456. */
export function formatearDni(dni: string | null | undefined): string {
  const digitos = (dni ?? '').replace(/\D/g, '');
  return digitos ? Number(digitos).toLocaleString('es-AR') : '';
}
