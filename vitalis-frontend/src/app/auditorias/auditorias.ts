import { Component, OnInit, OnDestroy, ChangeDetectorRef, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { AuditoriaService, AuditoriaLog } from '../services/auditoria.service';
import { PaginadorComponent } from '../shared/paginador';

/** Nombres legibles de las tablas que audita el sistema. */
const NOMBRES_TABLA: Record<string, string> = {
  pacientes: 'Pacientes', turnos: 'Turnos', consultas_medicas: 'Consultas médicas',
  prescripciones: 'Recetas', prescripcion_detalles: 'Recetas (medicamentos)',
  facturas: 'Facturas', factura_detalles: 'Facturas (prestaciones)', pagos: 'Pagos',
  liquidaciones: 'Liquidaciones', profesionales: 'Profesionales', usuarios: 'Usuarios',
  obras_sociales: 'Obras sociales', especialidades: 'Especialidades', medicamentos: 'Medicamentos',
  prestaciones: 'Prestaciones', email_logs: 'Correos', bloqueos_agenda: 'Bloqueos de agenda',
  antecedentes_clinicos: 'Antecedentes clínicos', alergias: 'Alergias', roles: 'Roles',
  tokens_verificacion: 'Tokens de verificación'
};

const NOMBRES_ACCION: Record<string, string> = {
  CREAR: 'Alta', MODIFICAR: 'Modificación', ELIMINAR: 'Baja', CONSULTAR: 'Lectura de HC'
};

@Component({
  // Angular 22 usa OnPush por defecto. Esta pantalla guarda lo que llega del
  // servidor en propiedades comunes (no signals), así que necesita la
  // detección de cambios "de siempre" para que se dibuje al llegar la respuesta.
  changeDetection: ChangeDetectionStrategy.Eager,
  selector: 'app-auditorias',
  standalone: true,
  imports: [CommonModule, FormsModule, PaginadorComponent],
  templateUrl: './auditorias.html',
  styleUrls: ['./auditorias.css']
})
export class AuditoriasComponent implements OnInit, OnDestroy {
  logs: AuditoriaLog[] = [];
  total = 0;
  pagina = 1;
  readonly tamanioPagina = 25;
  cargando = false;

  searchTerm = '';
  selectedAccion = '';
  selectedTabla = '';
  uniqueTablas: string[] = [];

  showModal = false;
  selectedLog: AuditoriaLog | null = null;
  parsedValoresAnteriores: any = null;
  parsedValoresNuevos: any = null;
  /** Detalle de una lectura de historia clínica (texto, no JSON). */
  detalleLectura: string | null = null;

  // Las claves se calculan al abrir el detalle, no en la plantilla. Object.keys()
  // devuelve un array nuevo en cada llamada, y una función dentro de un *ngFor se
  // ejecuta en cada ciclo de detección de cambios.
  clavesAnteriores: string[] = [];
  clavesNuevas: string[] = [];

  private esperaBusqueda?: ReturnType<typeof setTimeout>;

  constructor(
    private auditoriaService: AuditoriaService,
    private cdr: ChangeDetectorRef
  ) {}

  ngOnInit() {
    this.cargarLogs();
  }

  ngOnDestroy() {
    clearTimeout(this.esperaBusqueda);
  }

  nombreTabla(t: string): string { return NOMBRES_TABLA[t] ?? t; }
  nombreAccion(a: string): string { return NOMBRES_ACCION[a] ?? a; }

  cargarLogs() {
    this.cargando = true;
    this.auditoriaService.obtenerPagina({
      texto: this.searchTerm.trim(), accion: this.selectedAccion, tabla: this.selectedTabla,
      pagina: this.pagina, tamanio: this.tamanioPagina
    }).subscribe({
      next: (data) => {
        this.logs = data.items;
        this.total = data.total;
        this.uniqueTablas = data.tablas;
        this.cargando = false;
        this.cdr.detectChanges();
      },
      error: (err) => {
        this.cargando = false;
        console.error('Error al cargar la auditoría', err);
      }
    });
  }

  /** Cambio de filtro: vuelve a la primera página. La búsqueda espera a que se termine de escribir. */
  filtrar(conEspera = false) {
    clearTimeout(this.esperaBusqueda);
    const ejecutar = () => { this.pagina = 1; this.cargarLogs(); };
    if (conEspera) this.esperaBusqueda = setTimeout(ejecutar, 300);
    else ejecutar();
  }

  irAPagina(p: number) {
    this.pagina = p;
    this.cargarLogs();
  }

  verDetalles(log: AuditoriaLog) {
    this.auditoriaService.obtenerUno(log.id).subscribe({
      next: (detalle) => {
        this.selectedLog = detalle;
        this.detalleLectura = detalle.accion === 'CONSULTAR' ? (detalle.valoresNuevos ?? null) : null;
        const anteriores = detalle.accion === 'CONSULTAR' ? null : detalle.valoresAnteriores;
        const nuevos = detalle.accion === 'CONSULTAR' ? null : detalle.valoresNuevos;
        this.parsedValoresAnteriores = anteriores ? this.parseJson(anteriores) : null;
        this.parsedValoresNuevos = nuevos ? this.parseJson(nuevos) : null;
        this.clavesAnteriores = this.getObjectKeys(this.parsedValoresAnteriores);
        this.clavesNuevas = this.getObjectKeys(this.parsedValoresNuevos);
        this.showModal = true;
        this.cdr.detectChanges();
      },
      error: (err) => console.error('Error al abrir el registro de auditoría', err)
    });
  }

  cerrarModal() {
    this.showModal = false;
    this.selectedLog = null;
    this.parsedValoresAnteriores = null;
    this.parsedValoresNuevos = null;
    this.detalleLectura = null;
    this.clavesAnteriores = [];
    this.clavesNuevas = [];
  }

  private parseJson(jsonStr: string): any {
    try {
      return JSON.parse(jsonStr);
    } catch (e) {
      console.warn('Error parsing JSON from audit log', e);
      return { valor: jsonStr };
    }
  }

  getObjectKeys(obj: any): string[] {
    if (!obj || typeof obj !== 'object') return [];
    return Object.keys(obj);
  }
}
