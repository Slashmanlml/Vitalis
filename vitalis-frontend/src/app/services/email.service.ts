import { Injectable } from '@angular/core';
import { environment } from '../../environments/environment';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';

/** Sector del consultorio al que pertenece un correo (lo decide el backend). */
export type SectorCorreo = 'Sistema' | 'Recepcion' | 'Medicos';

export interface EmailLog {
  id: number;
  destinatario: string;
  /** Casilla de la que salió. Vacío en registros anteriores a la sectorización. */
  remitente?: string | null;
  sector?: SectorCorreo;
  asunto: string;
  /** HTML del correo: solo viene en el detalle (obtenerUno). */
  cuerpo?: string | null;
  fechaEnvio: string;
  origen: string;
  evento: string;
  turnoId?: number;
  estado: string;
  mensajeError?: string;
}

export interface SimularEmailDto {
  destinatario: string;
  tipoNotificacion: string;
  asunto?: string;
  cuerpo?: string;
}

@Injectable({ providedIn: 'root' })
export class EmailService {
  private apiUrl = `${environment.apiUrl}/EmailLogs`;

  constructor(private http: HttpClient) {}

  /**
   * Historial de correos. El backend devuelve solo los del sector del rol del
   * token; `sector` solo lo tiene en cuenta para el Administrador.
   */
  obtenerTodos(origen?: string, evento?: string, estado?: string, sector?: string): Observable<EmailLog[]> {
    let params = new HttpParams();
    if (origen) params = params.set('origen', origen);
    if (evento) params = params.set('evento', evento);
    if (estado) params = params.set('estado', estado);
    if (sector) params = params.set('sector', sector);
    return this.http.get<EmailLog[]>(this.apiUrl, { params });
  }

  /** Un correo con su contenido; el backend aplica las mismas reglas por rol. */
  obtenerUno(id: number): Observable<EmailLog> {
    return this.http.get<EmailLog>(`${this.apiUrl}/${id}`);
  }

  simularEnvio(dto: SimularEmailDto): Observable<EmailLog> {
    return this.http.post<EmailLog>(`${this.apiUrl}/simular`, dto);
  }

  eliminar(id: number): Observable<void> {
    return this.http.delete<void>(`${this.apiUrl}/${id}`);
  }
}
