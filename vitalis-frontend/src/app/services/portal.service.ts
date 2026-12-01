import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';

export interface MiPerfilPaciente {
  nombre: string;
  apellido: string;
  dni: string;
  fechaNacimiento: string;
  email?: string;
  telefono?: string;
  obraSocialNombre?: string;
  numeroAfiliado?: string;
}

export interface MiTurno {
  id: number;
  fechaHora: string;
  profesionalNombre: string;
  especialidad: string;
  estado: string;
  confirmado: boolean;
}

/** Indicaciones que dejó el médico en una consulta. */
export interface MiIndicacion {
  fecha: string;
  profesionalNombre: string;
  especialidad: string;
  indicaciones: string;
}

export interface MiMedicamentoRecetado {
  nombre: string;
  dosis: string;
  frecuencia: string;
  duracion: string;
  indicaciones?: string | null;
}

export interface MiReceta {
  id: number;
  fecha: string;
  profesionalNombre: string;
  especialidad: string;
  observaciones?: string | null;
  medicamentos: MiMedicamentoRecetado[];
}

/** Portal del paciente. Ninguna llamada manda un id: el backend usa el token. */
@Injectable({ providedIn: 'root' })
export class PortalService {
  private apiUrl = `${environment.apiUrl}/portal`;

  constructor(private http: HttpClient) {}

  miPerfil(): Observable<MiPerfilPaciente> {
    return this.http.get<MiPerfilPaciente>(`${this.apiUrl}/mi-perfil`);
  }

  misTurnos(): Observable<MiTurno[]> {
    return this.http.get<MiTurno[]>(`${this.apiUrl}/mis-turnos`);
  }

  /** Las indicaciones de sus consultas. Por privacidad, los correos ya no las llevan. */
  misIndicaciones(): Observable<MiIndicacion[]> {
    return this.http.get<MiIndicacion[]>(`${this.apiUrl}/mis-indicaciones`);
  }

  /** Sus recetas con los medicamentos. Por privacidad, los correos ya no las llevan. */
  misRecetas(): Observable<MiReceta[]> {
    return this.http.get<MiReceta[]>(`${this.apiUrl}/mis-recetas`);
  }
}
