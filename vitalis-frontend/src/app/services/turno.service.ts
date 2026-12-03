import { Injectable } from '@angular/core';
import { environment } from '../../environments/environment';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';

/** Espeja LlamadoSalaDto: lo único que llega a la pantalla pública de la sala. */
export interface LlamadoSala {
  turnoId: number;
  paciente: string;
  profesional: string;
  fechaHora: string;
  estado: string;
}
import { Turno, CrearTurno, EditarTurno, DisponibilidadDia } from '../models/turno.model';

@Injectable({ providedIn: 'root' })
export class TurnoService {
  private apiUrl = `${environment.apiUrl}/turnos`;

  constructor(private http: HttpClient) {}

  obtenerTodos(): Observable<Turno[]> {
    return this.http.get<Turno[]>(this.apiUrl);
  }

  /** Solo los turnos de hoy (la sala de espera consulta cada pocos segundos). */
  obtenerDeHoy(): Observable<Turno[]> {
    return this.http.get<Turno[]>(`${this.apiUrl}/hoy`);
  }

  /** Pantalla de la tele: en espera y en consulta, con el nombre ya reducido en el servidor (H-47). */
  obtenerPantallaSala(): Observable<LlamadoSala[]> {
    return this.http.get<LlamadoSala[]>(`${this.apiUrl}/pantalla-sala`);
  }

  obtenerPorId(id: number): Observable<Turno> {
    return this.http.get<Turno>(`${this.apiUrl}/${id}`);
  }

  crear(dto: CrearTurno): Observable<Turno> {
    return this.http.post<Turno>(this.apiUrl, dto);
  }

  editar(id: number, dto: EditarTurno): Observable<Turno> {
    return this.http.put<Turno>(`${this.apiUrl}/${id}`, dto);
  }

  /**
   * Horarios de un día de la agenda de un profesional, con su estado. Los
   * calcula el servidor con las mismas reglas que usa al reservar.
   */
  obtenerDisponibilidad(profesionalId: number, fecha: string, pacienteId?: number, excluirTurnoId?: number): Observable<DisponibilidadDia> {
    let params = new HttpParams().set('profesionalId', profesionalId).set('fecha', fecha);
    if (pacienteId) params = params.set('pacienteId', pacienteId);
    if (excluirTurnoId) params = params.set('excluirTurnoId', excluirTurnoId);
    return this.http.get<DisponibilidadDia>(`${this.apiUrl}/disponibilidad`, { params });
  }

  eliminar(id: number): Observable<any> {
    return this.http.delete(`${this.apiUrl}/${id}`);
  }
}
