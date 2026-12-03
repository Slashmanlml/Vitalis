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
  /** Paciente al que se refiere el registro, cuando se puede saber. */
  pacienteId?: number | null;
  pacienteNombre?: string | null;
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
  pacienteId?: number | null;
  /** Fechas 'aaaa-mm-dd' (día de la clínica). */
  desde?: string;
  hasta?: string;
  pagina: number;
  tamanio: number;
}

export interface EventoSeguridad {
  fecha: string;
  tipo: 'Ingreso' | 'IntentoFallido' | 'Bloqueo' | 'CambioDeContrasena' | 'Desactivacion' | 'Reactivacion' | 'CambioDeRol' | 'AltaDeCuenta';
  cuenta: string;
  autor?: string | null;
  detalle?: string | null;
}

export interface ResumenSeguridad {
  desde: string;
  hasta: string;
  ingresos: number;
  intentosFallidos: number;
  cuentasBloqueadas: number;
  cambiosDeContrasena: number;
  desactivaciones: number;
  reactivaciones: number;
  cambiosDeRol: number;
  eventos: EventoSeguridad[];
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
    if (f.pacienteId) params = params.set('pacienteId', f.pacienteId);
    if (f.desde) params = params.set('desde', f.desde);
    if (f.hasta) params = params.set('hasta', f.hasta);
    return this.http.get<PaginaAuditoria>(this.apiUrl, { params });
  }

  /** Auditoría de seguridad de las cuentas en un período (por defecto, 30 días). */
  seguridad(desde?: string, hasta?: string): Observable<ResumenSeguridad> {
    let params = new HttpParams();
    if (desde) params = params.set('desde', desde);
    if (hasta) params = params.set('hasta', hasta);
    return this.http.get<ResumenSeguridad>(`${this.apiUrl}/seguridad`, { params });
  }

  /** Un registro con el detalle de los cambios. */
  obtenerUno(id: number): Observable<AuditoriaLog> {
    return this.http.get<AuditoriaLog>(`${this.apiUrl}/${id}`);
  }
}
