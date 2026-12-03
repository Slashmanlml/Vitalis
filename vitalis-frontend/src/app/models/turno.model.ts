export interface Turno {
  id: number;
  pacienteId: number;
  pacienteNombre: string;
  profesionalId: number;
  profesionalNombre: string;
  obraSocialId: number;
  obraSocialNombre: string;
  fechaHora: string;
  confirmado: boolean;
  estado: string;
}

export interface CrearTurno {
  pacienteId: number;
  profesionalId: number;
  obraSocialId: number;
  fechaHora: string;
}

export interface EditarTurno {
  pacienteId: number;
  profesionalId: number;
  obraSocialId: number;
  fechaHora: string;
  confirmado: boolean;
  estado?: string;
}

/** Estado de un horario de la agenda, tal como lo calcula el servidor. */
export type EstadoHorario = 'Libre' | 'Ocupado' | 'Bloqueado' | 'Pasado' | 'PacienteOcupado';

export interface HorarioAgenda {
  /** Inicio en UTC (ISO): es el valor que se manda al reservar. */
  fechaHora: string;
  /** Hora de la clínica, "HH:mm". */
  hora: string;
  estado: EstadoHorario;
}

export interface DisponibilidadDia {
  fecha: string;
  profesionalId: number;
  diaDeAtencion: boolean;
  motivo?: string;
  horarios: HorarioAgenda[];
}
