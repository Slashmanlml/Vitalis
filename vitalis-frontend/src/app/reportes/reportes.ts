import { Component, OnInit, ChangeDetectorRef, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ReporteService, EstadisticasGenerales, ConteoPorCategoria, ReporteAgenda } from '../services/reporte.service';
import { Variacion, etiquetaPeriodo, variacion, variacionEnPuntos } from '../utils/variacion';
import { nombreMedioPago } from '../utils/medio-pago';
import { ReporteFacturacionService, ResumenFinanciero, FacturacionPorObraSocialItem, CobranzaPorMedioPagoItem, LiquidacionProfesionalItem } from '../services/reporte-facturacion.service';
import { ProfesionalService } from '../services/profesional.service';
import { PacienteService } from '../services/paciente.service';
import { ObraSocialService } from '../services/obra-social.service';
import { PrintService } from '../services/print.service';
import { RouterModule } from '@angular/router';
import { Profesional } from '../models/profesional.model';
import { Paciente } from '../models/paciente.model';
import { ObraSocial } from '../models/obra-social.model';
import { Turno } from '../models/turno.model';
import { fechaLocalISO } from '../utils/fechas';
import { descargarXlsx } from '../utils/xlsx';
import { rolActual } from '../utils/permisos';

export interface Barra {
  etiqueta: string;
  cantidad: number;
  porcentaje: number;
}

export interface BarraMonto {
  etiqueta: string;
  subetiqueta?: string;
  monto: number;
  porcentaje: number;
  cantidad?: number;
  badge?: string;
}

export interface PuntoSerie {
  etiqueta: string;
  etiquetaCorta: string;
  cantidad: number;
  x: number;
  y: number;
}

type Dimension = 'profesional' | 'paciente' | 'obraSocial';
type PestanaReporte = 'agenda' | 'financiero';

@Component({
  // Angular 22 usa OnPush por defecto. Esta pantalla guarda lo que llega del
  // servidor en propiedades comunes (no signals), así que necesita la
  // detección de cambios "de siempre" para que se dibuje al llegar la respuesta.
  changeDetection: ChangeDetectionStrategy.Eager,
  selector: 'app-reportes',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule],
  templateUrl: './reportes.html',
  styleUrls: ['./reportes.css']
})
export class ReportesComponent implements OnInit {
  pestanaActiva: PestanaReporte = 'agenda';
  /**
   * Facturación ve solo el informe financiero de su sector (H-65, 03/12): los
   * endpoints de ReportesFacturacion ya admiten su rol; la agenda sigue siendo
   * del administrador (ReportesController).
   */
  readonly soloFinanzas = rolActual() === 'Facturacion';

  // --- Reporte de agenda por período (H-25) ---
  reporteAgenda: ReporteAgenda | null = null;
  cargandoAgenda = false;
  desdeAgenda = '';
  hastaAgenda = '';
  barrasCobertura: Barra[] = [];
  barrasDemanda: Barra[] = [];
  /** Comparaciones con el período anterior, calculadas al llegar los datos. */
  comparacion: Record<'atendidos' | 'pacientes' | 'ocupacion' | 'sinAtender' | 'cancelados', Variacion> | null = null;

  // --- Evolución mensual (todo el historial) ---
  estadisticas: EstadisticasGenerales | null = null;

  // Las barras se calculan UNA VEZ, al llegar los datos, y la plantilla itera
  // estas propiedades.
  //
  // Antes el HTML hacía *ngFor="let b of barras(...)". Angular ejecuta las
  // funciones de la plantilla en cada ciclo de detección de cambios, y esa
  // función devuelve un array NUEVO cada vez: Angular veía una lista distinta,
  // destruía el DOM de las barras y lo reconstruía; reconstruirlo disparaba otro
  // ciclo, que volvía a llamar la función. La pantalla de reportes se trababa.
  cargando = true;

  profesionales: Profesional[] = [];
  pacientes: Paciente[] = [];
  obrasSociales: ObraSocial[] = [];

  dimension: Dimension = 'profesional';
  entidadId: number = 0;
  desde = '';
  hasta = '';
  detalle: Turno[] = [];
  consultaHecha = false;
  consultando = false;

  readonly ANCHO = 640;
  readonly ALTO = 200;
  readonly MARGEN = { arriba: 16, derecha: 16, abajo: 28, izquierda: 40 };
  serieMensual: PuntoSerie[] = [];
  pathLinea = '';
  pathArea = '';
  gridY: { y: number; valor: number }[] = [];
  puntoActivo: PuntoSerie | null = null;

  private readonly MESES = ['ene', 'feb', 'mar', 'abr', 'may', 'jun',
                            'jul', 'ago', 'sep', 'oct', 'nov', 'dic'];

  // --- Reporte Financiero (nuevo) ---
  resumenFinanciero: ResumenFinanciero | null = null;
  barrasTopObrasSociales: BarraMonto[] = [];
  barrasTopMediosPago: BarraMonto[] = [];
  cargandoFinanciero = false;
  desdeFinanciero = '';
  hastaFinanciero = '';

  constructor(
    private reporteService: ReporteService,
    private reporteFacturacionService: ReporteFacturacionService,
    private profesionalService: ProfesionalService,
    private pacienteService: PacienteService,
    private obraSocialService: ObraSocialService,
    private printService: PrintService,
    private cdr: ChangeDetectorRef
  ) {}

  ngOnInit() {
    this.inicializarFechasFinanciero();
    if (this.soloFinanzas) {
      this.pestanaActiva = 'financiero';
      this.cargarReporteFinanciero();
      return;
    }
    this.periodoAgenda('mes');
    this.cargarEstadisticas();
    this.cargarReporteFinanciero();

    this.profesionalService.obtenerTodos().subscribe(d => {
      this.profesionales = d;
      this.cdr.detectChanges();
    });
    this.pacienteService.obtenerTodos().subscribe(d => {
      this.pacientes = d;
      this.cdr.detectChanges();
    });
    this.obraSocialService.obtenerTodas().subscribe(d => {
      this.obrasSociales = d;
      this.cdr.detectChanges();
    });
  }

  cambiarPestana(pestana: PestanaReporte) {
    this.pestanaActiva = pestana;
    if (pestana === 'financiero' && !this.resumenFinanciero && !this.cargandoFinanciero) {
      this.cargarReporteFinanciero();
    }
  }

  // ------------------------------------------------------ Agenda por período

  /** Atajos de período: este mes (hasta hoy), el mes anterior completo o los últimos 30 días. */
  periodoAgenda(cual: 'mes' | 'mesAnterior' | '30') {
    const hoy = new Date();
    if (cual === 'mes') {
      this.desdeAgenda = fechaLocalISO(new Date(hoy.getFullYear(), hoy.getMonth(), 1));
      this.hastaAgenda = fechaLocalISO(hoy);
    } else if (cual === 'mesAnterior') {
      this.desdeAgenda = fechaLocalISO(new Date(hoy.getFullYear(), hoy.getMonth() - 1, 1));
      this.hastaAgenda = fechaLocalISO(new Date(hoy.getFullYear(), hoy.getMonth(), 0));
    } else {
      this.desdeAgenda = fechaLocalISO(new Date(hoy.getFullYear(), hoy.getMonth(), hoy.getDate() - 29));
      this.hastaAgenda = fechaLocalISO(hoy);
    }
    this.cargarAgenda();
  }

  cargarAgenda() {
    if (!this.desdeAgenda || !this.hastaAgenda || this.hastaAgenda < this.desdeAgenda) return;
    this.cargandoAgenda = true;
    this.reporteService.agenda(this.desdeAgenda, this.hastaAgenda).subscribe({
      next: r => {
        this.reporteAgenda = r;
        this.barrasCobertura = this.barras(r.atendidosPorObraSocial);
        this.barrasDemanda = this.barras(r.demandaPorDia, 5);
        this.comparacion = {
          atendidos: variacion(r.actual.atendidos, r.anterior.atendidos),
          pacientes: variacion(r.actual.pacientesAtendidos, r.anterior.pacientesAtendidos),
          ocupacion: variacionEnPuntos(r.actual.ocupacion, r.anterior.ocupacion),
          sinAtender: variacion(r.actual.sinAtender, r.anterior.sinAtender),
          cancelados: variacion(r.actual.cancelados, r.anterior.cancelados)
        };
        this.cargandoAgenda = false;
        this.cdr.detectChanges();
      },
      error: err => {
        console.error('No se pudo cargar el reporte de agenda', err);
        this.cargandoAgenda = false;
        this.cdr.detectChanges();
      }
    });
  }

  periodo(desde: string, hasta: string): string {
    return etiquetaPeriodo(desde, hasta);
  }

  imprimirInformeAgenda() {
    if (!this.reporteAgenda) return;
    this.printService.imprimir('informe-agenda', 'Informe de agenda', true);
  }

  // ------------------------------------------------- Evolución mensual / detalle

  cargarEstadisticas() {
    this.cargando = true;
    this.reporteService.estadisticas().subscribe({
      next: data => {
        this.estadisticas = data;
        this.construirSerieMensual(data.porMes);
        this.cargando = false;
        this.cdr.detectChanges();
      },
      error: err => {
        console.error('No se pudieron cargar las estadísticas', err);
        this.cargando = false;
        this.cdr.detectChanges();
      }
    });
  }

  barras(datos: ConteoPorCategoria[] | undefined, tope = 8): Barra[] {
    if (!datos || !datos.length) return [];
    const recortado = datos.slice(0, tope);
    const max = Math.max(...recortado.map(d => d.cantidad), 1);
    return recortado.map(d => ({
      etiqueta: d.etiqueta,
      cantidad: d.cantidad,
      porcentaje: Math.round((d.cantidad / max) * 100)
    }));
  }

  restantes(datos: ConteoPorCategoria[] | undefined, tope = 8): number {
    return !datos || datos.length <= tope ? 0 : datos.length - tope;
  }

  private construirSerieMensual(datos: ConteoPorCategoria[]) {
    this.serieMensual = [];
    this.pathLinea = '';
    this.pathArea = '';
    this.gridY = [];
    if (!datos || !datos.length) return;

    const max = Math.max(...datos.map(d => d.cantidad), 1);
    const pasoEje = this.pasoAgradable(max);
    const escalaMax = Math.ceil(max / pasoEje) * pasoEje;
    const x0 = this.MARGEN.izquierda;
    const x1 = this.ANCHO - this.MARGEN.derecha;
    const y0 = this.MARGEN.arriba;
    const y1 = this.ALTO - this.MARGEN.abajo;
    const paso = datos.length > 1 ? (x1 - x0) / (datos.length - 1) : 0;

    this.serieMensual = datos.map((d, i) => {
      const x = datos.length > 1 ? x0 + paso * i : (x0 + x1) / 2;
      const y = y1 - (d.cantidad / escalaMax) * (y1 - y0);
      return {
        etiqueta: d.etiqueta,
        etiquetaCorta: this.mesCorto(d.etiqueta),
        cantidad: d.cantidad,
        x: Math.round(x * 10) / 10,
        y: Math.round(y * 10) / 10
      };
    });

    this.pathLinea = this.serieMensual
      .map((p, i) => `${i === 0 ? 'M' : 'L'}${p.x},${p.y}`)
      .join(' ');
    const primero = this.serieMensual[0];
    const ultimo = this.serieMensual[this.serieMensual.length - 1];
    this.pathArea = `${this.pathLinea} L${ultimo.x},${y1} L${primero.x},${y1} Z`;

    for (let valor = 0; valor <= escalaMax; valor += pasoEje) {
      this.gridY.push({ y: y1 - (valor / escalaMax) * (y1 - y0), valor });
    }
  }

  private pasoAgradable(max: number, divisiones = 4): number {
    if (max <= 0) return 1;
    const bruto = max / divisiones;
    const magnitud = Math.pow(10, Math.floor(Math.log10(bruto)));
    const normalizado = bruto / magnitud;
    const paso = normalizado <= 1 ? 1 : normalizado <= 2 ? 2 : normalizado <= 5 ? 5 : 10;
    return Math.max(1, Math.round(paso * magnitud));
  }

  private mesCorto(etiqueta: string): string {
    const [anio, mes] = etiqueta.split('-');
    const i = Number(mes) - 1;
    return i >= 0 && i < 12 ? `${this.MESES[i]} ${anio.slice(2)}` : etiqueta;
  }

  moverSobreSerie(evento: MouseEvent, svg: Element) {
    if (!this.serieMensual.length) return;
    const caja = svg.getBoundingClientRect();
    const x = ((evento.clientX - caja.left) / caja.width) * this.ANCHO;
    let cercano = this.serieMensual[0];
    for (const p of this.serieMensual) {
      if (Math.abs(p.x - x) < Math.abs(cercano.x - x)) cercano = p;
    }
    this.puntoActivo = cercano;
  }

  salirDeSerie() {
    this.puntoActivo = null;
  }

  get entidades(): { id: number; nombre: string }[] {
    if (this.dimension === 'profesional') {
      return this.profesionales.map(p => ({ id: p.id, nombre: `${p.apellido}, ${p.nombre}` }));
    }
    if (this.dimension === 'paciente') {
      return this.pacientes.map(p => ({ id: p.id, nombre: `${p.apellido}, ${p.nombre}` }));
    }
    return this.obrasSociales.map(o => ({ id: o.id, nombre: o.nombre }));
  }

  /** Identidad estable de cada opción: sin esto, el desplegable se rearmaba en
   *  cada ciclo de detección de cambios y Angular entraba en un bucle (NG0103). */
  porId(_: number, e: { id: number }): number {
    return e.id;
  }

  cambiarDimension() {
    this.entidadId = 0;
    this.detalle = [];
    this.consultaHecha = false;
  }

  consultar() {
    if (!this.entidadId) return;
    this.consultando = true;
    this.consultaHecha = true;

    const listo = (data: Turno[]) => {
      this.detalle = data;
      this.consultando = false;
      this.cdr.detectChanges();
    };
    const falla = (err: unknown) => {
      console.error('No se pudo obtener el detalle del reporte', err);
      this.detalle = [];
      this.consultando = false;
      this.cdr.detectChanges();
    };

    if (this.dimension === 'profesional') {
      const desde = this.desde ? new Date(this.desde).toISOString() : undefined;
      const hasta = this.hasta
        ? new Date(new Date(this.hasta).setHours(23, 59, 59, 999)).toISOString()
        : undefined;
      this.reporteService.turnosPorProfesional(this.entidadId, desde, hasta)
        .subscribe({ next: listo, error: falla });
    } else if (this.dimension === 'paciente') {
      this.reporteService.turnosPorPaciente(this.entidadId)
        .subscribe({ next: listo, error: falla });
    } else {
      this.reporteService.turnosPorObraSocial(this.entidadId)
        .subscribe({ next: listo, error: falla });
    }
  }

  limpiar() {
    this.entidadId = 0;
    this.desde = '';
    this.hasta = '';
    this.detalle = [];
    this.consultaHecha = false;
  }

  get nombreEntidad(): string {
    return this.entidades.find(e => e.id === Number(this.entidadId))?.nombre ?? '';
  }

  claseEstado(t: Turno): string {
    if (t.estado === 'Cancelado') return 'estado-cancelado';
    if (t.estado === 'Atendido') return 'estado-atendido';
    return t.confirmado ? 'estado-confirmado' : 'estado-pendiente';
  }

  // -------------------------------------------------------- Reporte Financiero

  inicializarFechasFinanciero() {
    const ahora = new Date();
    const primerDiaMes = new Date(ahora.getFullYear(), ahora.getMonth(), 1);
    this.desdeFinanciero = fechaLocalISO(primerDiaMes);
    this.hastaFinanciero = fechaLocalISO(ahora);
  }

  cargarReporteFinanciero() {
    this.cargandoFinanciero = true;
    this.reporteFacturacionService.obtenerResumenFinanciero(
      this.desdeFinanciero || undefined,
      this.hastaFinanciero || undefined
    ).subscribe({
      next: (data) => {
        this.resumenFinanciero = data;
        this.barrasTopObrasSociales = this.barrasObrasSociales(data.topObrasSociales);
        this.barrasTopMediosPago = this.barrasMediosPago(data.mediosPago);
        this.cargandoFinanciero = false;
        this.cdr.detectChanges();
      },
      error: (err) => {
        console.error('Error al cargar reporte financiero:', err);
        this.cargandoFinanciero = false;
        this.cdr.detectChanges();
      }
    });
  }

  establecerMesActual() {
    this.inicializarFechasFinanciero();
    this.cargarReporteFinanciero();
  }

  establecerUltimos30Dias() {
    const ahora = new Date();
    const hace30 = new Date(ahora.getTime() - (30 * 24 * 60 * 60 * 1000));
    this.desdeFinanciero = fechaLocalISO(hace30);
    this.hastaFinanciero = fechaLocalISO(ahora);
    this.cargarReporteFinanciero();
  }

  barrasObrasSociales(items: FacturacionPorObraSocialItem[] | undefined): BarraMonto[] {
    if (!items || !items.length) return [];
    const max = Math.max(...items.map(i => i.totalFacturado), 1);
    return items.map(i => ({
      etiqueta: i.obraSocialNombre,
      monto: i.totalFacturado,
      cantidad: i.cantidadFacturas,
      porcentaje: Math.round((i.totalFacturado / max) * 100)
    }));
  }

  barrasMediosPago(items: CobranzaPorMedioPagoItem[] | undefined): BarraMonto[] {
    if (!items || !items.length) return [];
    const max = Math.max(...items.map(i => i.totalCobrado), 1);
    return items.map(i => ({
      etiqueta: nombreMedioPago(i.medioPago),
      monto: i.totalCobrado,
      cantidad: i.cantidadPagos,
      porcentaje: Math.round((i.totalCobrado / max) * 100)
    }));
  }

  barrasLiquidaciones(items: LiquidacionProfesionalItem[] | undefined): BarraMonto[] {
    if (!items || !items.length) return [];
    const max = Math.max(...items.map(i => i.totalLiquidado), 1);
    return items.map(i => ({
      etiqueta: i.profesionalNombre,
      subetiqueta: i.especialidad,
      monto: i.totalLiquidado,
      cantidad: i.cantidadLiquidaciones,
      badge: i.estado,
      porcentaje: Math.round((i.totalLiquidado / max) * 100)
    }));
  }

  // ------------------------------------------------------------- Exportaciones

  exportarDetalle() {
    if (!this.detalle.length) return;
    descargarXlsx({
      nombreHoja: 'Turnos',
      titulo: 'Vitalis · Detalle de turnos',
      subtitulo: `Exportado el ${new Date().toLocaleString('es-AR', { dateStyle: 'long', timeStyle: 'short' })} · ${this.detalle.length} turnos`,
      columnas: [
        { titulo: 'Fecha y hora', ancho: 17, tipo: 'fechaHora' },
        { titulo: 'Paciente', ancho: 28 },
        { titulo: 'Profesional', ancho: 24 },
        { titulo: 'Obra social', ancho: 18 },
        { titulo: 'Estado', ancho: 14 }
      ],
      filas: this.detalle.map(t => [new Date(t.fechaHora), t.pacienteNombre, t.profesionalNombre, t.obraSocialNombre, t.estado])
    }, `reporte_${this.dimension}_${this.marcaDeTiempo()}`);
  }

  /**
   * El "CSV financiero" se eliminó (H-24): salía con acentos rotos, sin período
   * ni criterio y con indicadores que no conciliaban. En su lugar, el informe
   * del período se imprime (o se guarda como PDF desde el diálogo) con su
   * encabezado, su criterio contable y la conciliación.
   */
  imprimirInformeFinanciero() {
    if (!this.resumenFinanciero) return;
    this.printService.imprimir('informe-financiero', 'Informe financiero', true);
  }

  readonly ahora = new Date();

  private marcaDeTiempo(): string {
    return fechaLocalISO();
  }
}
