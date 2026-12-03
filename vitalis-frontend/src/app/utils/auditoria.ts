/**
 * Lectura humana de los registros de auditoría (H-29).
 *
 * El backend guarda la foto de cada fila como JSON con los nombres de las
 * propiedades (`FechaHora`, `ObraSocialId`). Quien audita necesita leer
 * "Fecha y hora: 14/12/2026 09:30 → 15/12/2026 10:00", no un volcado técnico.
 */

/** Propiedades que no aportan a una auditoría legible. */
const OCULTAS = new Set(['ConcurrencyStamp', 'SecurityStamp', 'RowVersion']);

const ETIQUETAS: Record<string, string> = {
  Id: 'N.º de registro',
  Estado: 'Estado',
  FechaHora: 'Fecha y hora',
  Fecha: 'Fecha',
  FechaNacimiento: 'Fecha de nacimiento',
  FechaEmision: 'Fecha de emisión',
  FechaCreacion: 'Fecha de alta',
  PacienteId: 'Paciente (N.º)',
  ProfesionalId: 'Profesional (N.º)',
  ObraSocialId: 'Obra social (N.º)',
  EspecialidadId: 'Especialidad (N.º)',
  TurnoId: 'Turno (N.º)',
  UsuarioId: 'Usuario (N.º)',
  RolId: 'Rol (N.º)',
  PrestacionId: 'Prestación (N.º)',
  MedicamentoId: 'Medicamento (N.º)',
  FacturaId: 'Factura (N.º)',
  Dni: 'DNI',
  Email: 'Correo',
  Telefono: 'Teléfono',
  NumeroAfiliado: 'N.º de afiliado',
  Matricula: 'Matrícula',
  Activo: 'Activo',
  Confirmado: 'Confirmado',
  EmailConfirmado: 'Correo confirmado',
  PasswordHash: 'Contraseña',
  ImporteBase: 'Importe base',
  PrecioUnitario: 'Precio unitario',
  Total: 'Total',
  Monto: 'Monto',
  Observaciones: 'Observaciones',
  Motivo: 'Motivo',
  Codigo: 'Código',
  Nombre: 'Nombre',
  Apellido: 'Apellido',
  Direccion: 'Domicilio',
  Desde: 'Desde',
  Hasta: 'Hasta',
  TodoElDia: 'Todo el día'
};

/** "ObraSocialId" → "Obra social (N.º)"; si no está en la tabla, separa las palabras. */
export function etiquetaCampo(nombre: string): string {
  if (ETIQUETAS[nombre]) return ETIQUETAS[nombre];
  const palabras = nombre.replace(/([a-záéíóúñ])([A-ZÁÉÍÓÚÑ])/g, '$1 $2').toLowerCase();
  return palabras.charAt(0).toUpperCase() + palabras.slice(1);
}

const FECHA_ISO = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/;

/** Valor de un campo como lo lee una persona. */
export function formatearValor(valor: unknown): string {
  if (valor === null || valor === undefined || valor === '') return '—';
  if (typeof valor === 'boolean') return valor ? 'Sí' : 'No';
  if (typeof valor === 'string' && FECHA_ISO.test(valor)) {
    const d = new Date(/[zZ]|[+-]\d{2}:\d{2}$/.test(valor) ? valor : valor + 'Z');
    if (!isNaN(d.getTime())) {
      const dos = (n: number) => String(n).padStart(2, '0');
      return `${dos(d.getDate())}/${dos(d.getMonth() + 1)}/${d.getFullYear()} ${dos(d.getHours())}:${dos(d.getMinutes())}`;
    }
  }
  if (typeof valor === 'object') return JSON.stringify(valor);
  return String(valor);
}

export interface CambioLegible {
  campo: string;
  etiqueta: string;
  antes: string;
  despues: string;
}

function leer(json: string | null | undefined): Record<string, unknown> | null {
  if (!json) return null;
  try {
    const v = JSON.parse(json);
    return v && typeof v === 'object' ? v as Record<string, unknown> : { valor: v };
  } catch {
    return { valor: json };
  }
}

/**
 * Los campos de un registro, listos para mostrar.
 * - Modificación: solo los que cambiaron, con antes y después.
 * - Alta: los valores cargados (sin los vacíos).
 * - Baja: los valores que tenía.
 */
export function cambiosLegibles(accion: string, anteriores?: string | null, nuevos?: string | null): CambioLegible[] {
  const a = leer(anteriores) ?? {};
  const n = leer(nuevos) ?? {};
  const campos = [...new Set([...Object.keys(a), ...Object.keys(n)])].filter(c => !OCULTAS.has(c));

  return campos
    .map(campo => ({
      campo,
      etiqueta: etiquetaCampo(campo),
      antes: formatearValor(a[campo]),
      despues: formatearValor(n[campo])
    }))
    .filter(c => {
      if (accion === 'MODIFICAR') return c.antes !== c.despues;
      if (accion === 'CREAR') return c.despues !== '—';
      if (accion === 'ELIMINAR') return c.antes !== '—';
      return true;
    });
}

/** Usuario del registro; los procesos automáticos guardan "sistema" o nada. */
export function nombreUsuario(email: string | null | undefined): string {
  return !email || email === 'sistema' ? 'Sistema (automático)' : email;
}
