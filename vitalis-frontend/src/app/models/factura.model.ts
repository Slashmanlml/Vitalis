export interface Factura {
  id: number;
  pacienteId: number;
  pacienteNombre: string;
  /** Atención facturada (null en facturas anteriores al vínculo con el turno). */
  turnoId?: number | null;
  turnoFechaHora?: string | null;
  profesionalNombre?: string | null;
  obraSocialId?: number | null;
  obraSocialNombre?: string | null;
  fecha: string;
  total: number;
  estado: string;
  observaciones?: string;
  detalles: FacturaDetalle[];
  pagos: Pago[];
}

export interface FacturaDetalle {
  id: number;
  prestacionId: number;
  prestacionNombre: string;
  cantidad: number;
  precioUnitario: number;
  subtotal: number;
}

export interface Pago {
  id: number;
  fecha: string;
  medioPago: string;
  importe: number;
  observaciones?: string;
}

export interface CrearFactura {
  /** Turno atendido que se factura: el paciente y la cobertura salen de él. */
  turnoId: number;
  observaciones?: string;
  detalles: CrearFacturaDetalle[];
}

export interface CrearFacturaDetalle {
  prestacionId: number;
  cantidad: number;
}

/** Turno atendido todavía sin factura. */
export interface TurnoSinFacturar {
  turnoId: number;
  fechaHora: string;
  pacienteId: number;
  pacienteNombre: string;
  profesionalNombre: string;
  obraSocialId: number;
  obraSocialNombre: string;
  profesionalId?: number;
  especialidadNombre?: string;
  /** La consulta de la especialidad del profesional (la propone el servidor). */
  prestacionSugeridaId?: number | null;
}

export interface RegistrarPago {
  facturaId: number;
  medioPago: string;
  importe: number;
  observaciones?: string;
}
