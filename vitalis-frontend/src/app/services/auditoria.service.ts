import { Injectable } from '@angular/core';
import { environment } from '../../environments/environment';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';

export interface AuditoriaLog {
  id: number;
  usuarioEmail: string | null;
  accion: string;
  tabla: string;
  clavePrimaria: string;
  fecha: string;
  /** Solo vienen al pedir un registro (detalle). */
  valoresAnteriores?: string | null;
  valoresNuevos?: string | null;
  /** True si el detalle se omitió por ser una tabla clínica. */
  contenidoClinicoOculto?: boolean;
}

export interface PaginaAuditoria {
  items: AuditoriaLog[];
  total: number;
  pagina: number;
  tamanio: number;
  tablas: string[];
}

export interface FiltroAuditoria {
  texto?: string;
  accion?: string;
  tabla?: string;
  pagina: number;
  tamanio: number;
}

@Injectable({ providedIn: 'root' })
export class AuditoriaService {
  private apiUrl = `${environment.apiUrl}/auditorias`;

  constructor(private http: HttpClient) {}

  /** Una página del registro, filtrada en el servidor. */
  obtenerPagina(f: FiltroAuditoria): Observable<PaginaAuditoria> {
    let params = new HttpParams().set('pagina', f.pagina).set('tamanio', f.tamanio);
    if (f.texto) params = params.set('texto', f.texto);
    if (f.accion) params = params.set('accion', f.accion);
    if (f.tabla) params = params.set('tabla', f.tabla);
    return this.http.get<PaginaAuditoria>(this.apiUrl, { params });
  }

  /** Un registro con el detalle de los cambios. */
  obtenerUno(id: number): Observable<AuditoriaLog> {
    return this.http.get<AuditoriaLog>(`${this.apiUrl}/${id}`);
  }
}
