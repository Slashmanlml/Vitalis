import { Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';

export interface FacturacionPorObraSocialItem {
  obraSocialId: number | null;
  obraSocialNombre: string;
  totalFacturado: number;
  cantidadFacturas: number;
  porcentajeDelTotal: number;
}

export interface ReporteFacturacionPorPeriodo {
  periodoDesde: string;
  periodoHasta: string;
  totalFacturado: number;
  cantidadFacturas: number;
  promedioPorFactura: number;
  porObraSocial: FacturacionPorObraSocialItem[];
}

export interface CobranzaPorMedioPagoItem {
  medioPago: string;
  totalCobrado: number;
  cantidadPagos: number;
  porcentajeDelTotal: number;
}

export interface ReporteCobranzas {
  periodoDesde: string;
  periodoHasta: string;
  totalFacturado: number;
  totalCobrado: number;
  saldoPendiente: number;
  tasaCobranzaPorcentaje: number;
  cantidadPagos: number;
  porMedioPago: CobranzaPorMedioPagoItem[];
}

export interface LiquidacionProfesionalItem {
  profesionalId: number;
  profesionalNombre: string;
  especialidad: string;
  totalLiquidado: number;
  cantidadLiquidaciones: number;
  estado: string;
  porcentajeDelTotal: number;
}

export interface ReporteLiquidacionesPorPeriodo {
  periodoDesde: string;
  periodoHasta: string;
  totalLiquidado: number;
  cantidadLiquidaciones: number;
  porProfesional: LiquidacionProfesionalItem[];
}

/** Cuenta de una obra social en el período: lo facturado, lo cobrado de eso y lo que debe. */
export interface CuentaObraSocialItem {
  obraSocialId: number | null;
  obraSocialNombre: string;
  cantidadFacturas: number;
  facturado: number;
  cobrado: number;
  pendiente: number;
}

/**
 * Informe financiero con dos lecturas que no se mezclan (H-23): DEVENGADO (lo
 * facturado en el período y cuánto de eso se cobró) y CAJA (todo lo que entró
 * en el período). Conciliación: facturado = cobrado de lo facturado + pendiente.
 */
export interface ResumenFinanciero {
  periodoDesde: string;
  periodoHasta: string;
  totalFacturado: number;
  cantidadFacturas: number;
  cobradoDeLoFacturado: number;
  saldoPendiente: number;
  tasaCobranzaPorcentaje: number;
  ingresosDeCaja: number;
  ingresosDeFacturasAnteriores: number;
  cantidadPagos: number;
  totalLiquidado: number;
  cantidadLiquidaciones: number;
  resultadoDelPeriodo: number;
  atencionesSinFacturar: number;
  porObraSocial: CuentaObraSocialItem[];
  /** Compatibilidad: caja del período. */
  totalCobrado: number;
  /** Compatibilidad: resultado del período. */
  margenBruto: number;
  topObrasSociales: FacturacionPorObraSocialItem[];
  mediosPago: CobranzaPorMedioPagoItem[];
  topLiquidacionesProfesionales: LiquidacionProfesionalItem[];
}

@Injectable({ providedIn: 'root' })
export class ReporteFacturacionService {
  private apiUrl = `${environment.apiUrl}/ReportesFacturacion`;

  constructor(private http: HttpClient) {}

  obtenerResumenFinanciero(desde?: string, hasta?: string): Observable<ResumenFinanciero> {
    let params = new HttpParams();
    if (desde) params = params.set('desde', desde);
    if (hasta) params = params.set('hasta', hasta);
    return this.http.get<ResumenFinanciero>(`${this.apiUrl}/resumen-financiero`, { params });
  }

  obtenerFacturacion(desde?: string, hasta?: string): Observable<ReporteFacturacionPorPeriodo> {
    let params = new HttpParams();
    if (desde) params = params.set('desde', desde);
    if (hasta) params = params.set('hasta', hasta);
    return this.http.get<ReporteFacturacionPorPeriodo>(`${this.apiUrl}/facturacion`, { params });
  }

  obtenerCobranzas(desde?: string, hasta?: string): Observable<ReporteCobranzas> {
    let params = new HttpParams();
    if (desde) params = params.set('desde', desde);
    if (hasta) params = params.set('hasta', hasta);
    return this.http.get<ReporteCobranzas>(`${this.apiUrl}/cobranzas`, { params });
  }

  obtenerLiquidaciones(desde?: string, hasta?: string): Observable<ReporteLiquidacionesPorPeriodo> {
    let params = new HttpParams();
    if (desde) params = params.set('desde', desde);
    if (hasta) params = params.set('hasta', hasta);
    return this.http.get<ReporteLiquidacionesPorPeriodo>(`${this.apiUrl}/liquidaciones`, { params });
  }
}
