import { PaginadorComponent, paginar } from '../shared/paginador';
import { Component, OnInit, ChangeDetectorRef, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { FacturaService } from '../services/factura.service';
import { PrestacionService } from '../services/prestacion.service';
import { ToastService } from '../services/toast.service';
import { nombreMedioPago } from '../utils/medio-pago';
import { Factura, CrearFactura, RegistrarPago, TurnoSinFacturar } from '../models/factura.model';
import { Prestacion } from '../models/prestacion.model';
import { PrintService } from '../services/print.service';
import { fechaLocalISO } from '../utils/fechas';
import { descargarXlsx } from '../utils/xlsx';
import { normalizar } from '../utils/busqueda';

interface ItemFactura { prestacionId: number; cantidad: number; }

/**
 * Facturación: de la atención a la factura y de la factura al cobro.
 *
 * Hallazgo H-41 (02/12/2026): se facturaba a un paciente elegido de una lista,
 * sin relación con la atención, con el precio que se escribiera en pantalla.
 * Ahora se parte de las atenciones sin facturar: el paciente y la cobertura son
 * los del turno, el precio es el de la prestación (lo aplica el servidor) y
 * una atención no se factura dos veces.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.Eager,
  selector: 'app-facturacion',
  standalone: true,
  imports: [CommonModule, FormsModule, PaginadorComponent],
  templateUrl: './facturacion.html',
  styleUrls: ['./facturacion.css']
})
export class FacturacionComponent implements OnInit {
  facturas: Factura[] = [];
  sinFacturar: TurnoSinFacturar[] = [];
  prestaciones: Prestacion[] = [];
  filtroEstado = 'todas';
  busqueda = '';
  pagina = 1;
  readonly tamanioPagina = 20;
  filteredFacturas: Factura[] = [];
  facturasPagina: Factura[] = [];
  verTodasPendientes = false;

  // Facturar una atención
  atencion: TurnoSinFacturar | null = null;
  items: ItemFactura[] = [];
  observaciones = '';
  emitiendo = false;

  // Pago
  showPagoModal = false;
  selectedFactura: Factura | null = null;
  pagoForm: RegistrarPago = { facturaId: 0, medioPago: 'Efectivo', importe: 0, observaciones: '' };
  saldoPendiente = 0;

  // Comprobante a imprimir
  imprimiendo: Factura | null = null;

  constructor(
    private facturaService: FacturaService,
    private prestacionService: PrestacionService,
    private printService: PrintService,
    private toast: ToastService,
    private cdr: ChangeDetectorRef
  ) {}

  ngOnInit() {
    this.cargarFacturas();
    this.cargarSinFacturar();
    this.prestacionService.obtenerTodas().subscribe({
      next: d => { this.prestaciones = d.filter(p => p.activa).sort((a, b) => a.nombre.localeCompare(b.nombre, 'es')); this.cdr.detectChanges(); },
      error: err => console.error('No se pudieron cargar las prestaciones', err)
    });
  }

  cargarFacturas() {
    this.facturaService.obtenerTodas().subscribe({
      next: d => { this.facturas = d; this.aplicarFiltro(); },
      error: err => console.error('No se pudieron cargar las facturas', err)
    });
  }

  cargarSinFacturar() {
    this.facturaService.obtenerSinFacturar().subscribe({
      // Una respuesta que llega tarde no vuelve a mostrar lo ya facturado.
      next: d => { this.sinFacturar = d.filter(t => !this.facturadasRecien.has(t.turnoId)); this.cdr.detectChanges(); },
      error: err => console.error('No se pudieron cargar las atenciones sin facturar', err)
    });
  }

  // Filtros de "Atenciones por facturar" (06/12): para hacer, por ejemplo,
  // todas las de OSDE juntas. Se factura igual de a una, revisando cada una.
  filtroCobertura = '';
  filtroProfesional = '';
  readonly nombreMedioPago = nombreMedioPago;
  /** Al emitir, se abre sola la siguiente atención pendiente del filtro. */
  seguirConLaSiguiente = true;
  /**
   * Turnos facturados en esta pantalla. Facturando rápido, la lista del
   * servidor puede llegar atrasada y proponer como "siguiente" una atención
   * ya facturada: el servidor la rechaza y el formulario quedaba trabado.
   */
  private facturadasRecien = new Set<number>();

  get coberturasPendientes(): string[] {
    return [...new Set(this.sinFacturar.map(t => t.obraSocialNombre))].sort((a, b) => a.localeCompare(b, 'es'));
  }
  get profesionalesPendientes(): string[] {
    return [...new Set(this.sinFacturar.map(t => t.profesionalNombre))].sort((a, b) => a.localeCompare(b, 'es'));
  }
  get pendientesFiltradas(): TurnoSinFacturar[] {
    return this.sinFacturar.filter(t =>
      (!this.filtroCobertura || t.obraSocialNombre === this.filtroCobertura) &&
      (!this.filtroProfesional || t.profesionalNombre === this.filtroProfesional));
  }
  get pendientesVisibles(): TurnoSinFacturar[] {
    const lista = this.pendientesFiltradas;
    return this.verTodasPendientes ? lista : lista.slice(0, 8);
  }

  /** Prestaciones agrupadas para el desplegable: primero las consultas. */
  get consultasCatalogo(): Prestacion[] { return this.prestaciones.filter(p => p.codigo.startsWith('CONS')); }
  get practicasCatalogo(): Prestacion[] { return this.prestaciones.filter(p => !p.codigo.startsWith('CONS')); }

  aplicarFiltro() {
    const texto = normalizar(this.busqueda);
    this.filteredFacturas = this.facturas.filter(f =>
      (this.filtroEstado === 'todas' || f.estado === this.filtroEstado) &&
      (!texto || normalizar(`${f.pacienteNombre} ${f.obraSocialNombre ?? ''} ${f.profesionalNombre ?? ''}`).includes(texto) || String(f.id) === texto));
    this.irAPagina(1);
  }

  irAPagina(p: number) {
    this.pagina = p;
    this.facturasPagina = paginar(this.filteredFacturas, p, this.tamanioPagina);
    this.cdr.detectChanges();
  }

  // ---- facturar una atención -------------------------------------------------

  facturar(t: TurnoSinFacturar) {
    this.atencion = t;
    this.observaciones = '';
    // Se propone la consulta de la especialidad del profesional (la elige el
    // servidor); facturación la puede cambiar y sumar prácticas o estudios.
    const sugerida = this.prestaciones.find(p => p.id === t.prestacionSugeridaId)
      ?? this.prestaciones.find(p => p.codigo === 'CONS-GEN') ?? this.prestaciones[0];
    this.items = sugerida ? [{ prestacionId: sugerida.id, cantidad: 1 }] : [];
  }

  agregarItem() { this.items.push({ prestacionId: 0, cantidad: 1 }); }
  quitarItem(i: number) { this.items.splice(i, 1); }
  prestacion(id: number): Prestacion | undefined { return this.prestaciones.find(p => p.id === id); }
  subtotal(i: ItemFactura): number { return (this.prestacion(i.prestacionId)?.importeBase ?? 0) * (i.cantidad || 0); }
  get total(): number { return this.items.reduce((s, i) => s + this.subtotal(i), 0); }

  get faltanteFactura(): string {
    if (!this.items.length) return 'Agregá al menos una prestación.';
    if (this.items.some(i => !i.prestacionId)) return 'Elegí la prestación de cada renglón.';
    if (this.items.some(i => !i.cantidad || i.cantidad < 1 || i.cantidad > 99)) return 'La cantidad va de 1 a 99.';
    return '';
  }

  emitir() {
    if (!this.atencion || this.faltanteFactura || this.emitiendo) return;
    this.emitiendo = true;
    const dto: CrearFactura = {
      turnoId: this.atencion.turnoId,
      observaciones: this.observaciones.trim() || undefined,
      detalles: this.items.map(i => ({ prestacionId: i.prestacionId, cantidad: i.cantidad }))
    };
    // La siguiente se calcula antes de recargar: la de abajo en la lista filtrada.
    const lista = this.pendientesFiltradas.filter(x => !this.facturadasRecien.has(x.turnoId));
    const actual = lista.findIndex(x => x.turnoId === dto.turnoId);
    const siguiente = this.seguirConLaSiguiente
      ? (lista[actual + 1] ?? lista.find(x => x.turnoId !== dto.turnoId) ?? null)
      : null;
    this.facturaService.crear(dto).subscribe({
      next: f => {
        this.facturadasRecien.add(dto.turnoId);
        this.sinFacturar = this.sinFacturar.filter(x => x.turnoId !== dto.turnoId);
        this.toast.success(`Factura N.º ${f.id} emitida`);
        this.atencion = null;
        this.emitiendo = false;
        this.cargarFacturas();
        this.cargarSinFacturar();
        if (siguiente) this.facturar(siguiente);
        this.cdr.detectChanges();
      },
      error: err => {
        console.error('No se pudo emitir la factura', err);
        this.emitiendo = false;
        // 409: la atención ya está facturada (el aviso lo da el interceptor).
        // Se cierra el formulario y se recarga la lista, en vez de dejarlo
        // abierto con una atención que el servidor ya no acepta.
        if (err?.status === 409) {
          this.facturadasRecien.add(dto.turnoId);
          this.atencion = null;
          this.cargarFacturas();
          this.cargarSinFacturar();
        }
        this.cdr.detectChanges();
      }
    });
  }

  // ---- pagos ------------------------------------------------------------------

  get errorImportePago(): string {
    const importe = Number(this.pagoForm.importe);
    if (!importe || importe <= 0) return 'El importe tiene que ser mayor a cero.';
    if (importe > this.saldoPendiente) return `No puede superar el saldo pendiente ($ ${this.saldoPendiente.toLocaleString('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}).`;
    return '';
  }

  abrirPago(f: Factura) {
    this.selectedFactura = f;
    this.saldoPendiente = Math.round(this.getSaldo(f) * 100) / 100;
    this.pagoForm = { facturaId: f.id, medioPago: 'Efectivo', importe: this.saldoPendiente, observaciones: '' };
    this.showPagoModal = true;
  }

  guardarPago() {
    if (this.errorImportePago) return;
    this.facturaService.registrarPago(this.pagoForm).subscribe({
      next: () => { this.toast.success('Pago registrado'); this.cargarFacturas(); this.showPagoModal = false; this.cdr.detectChanges(); },
      error: err => console.error('No se pudo registrar el pago', err)
    });
  }

  pagado(f: Factura): number { return f.pagos.reduce((s, p) => s + p.importe, 0); }
  getSaldo(f: Factura): number { return f.total - this.pagado(f); }

  getEstadoClass(estado: string): string {
    const map: Record<string, string> = { 'Pagada': 'status-success', 'Pendiente': 'status-warning', 'Pago Parcial': 'status-info' };
    return map[estado] || 'status-pending';
  }

  // ---- comprobante y exportación ---------------------------------------------

  imprimirFactura(f: Factura) {
    this.imprimiendo = f;
    this.cdr.detectChanges();
    setTimeout(() => this.printService.imprimir('comprobante', `Comprobante N.º ${f.id} · ${f.pacienteNombre}`, true), 50);
  }

  /** Planilla de Excel con formato (06/12): antes era un CSV plano. */
  exportarFacturasExcel() {
    if (!this.filteredFacturas.length) return;
    const filtro = [
      this.filtroEstado !== 'todas' ? `estado: ${this.filtroEstado}` : '',
      this.busqueda.trim() ? `búsqueda: "${this.busqueda.trim()}"` : ''
    ].filter(Boolean).join(' · ');
    descargarXlsx({
      nombreHoja: 'Facturas',
      titulo: 'Vitalis · Facturas',
      subtitulo: `Exportado el ${new Date().toLocaleString('es-AR', { dateStyle: 'long', timeStyle: 'short' })} · ${this.filteredFacturas.length} facturas${filtro ? ' · ' + filtro : ''}`,
      columnas: [
        { titulo: 'N.º', ancho: 8, tipo: 'numero' },
        { titulo: 'Fecha', ancho: 12, tipo: 'fecha' },
        { titulo: 'Paciente', ancho: 28 },
        { titulo: 'Cobertura', ancho: 16 },
        { titulo: 'Atención', ancho: 17, tipo: 'fechaHora' },
        { titulo: 'Profesional', ancho: 22 },
        { titulo: 'Prestaciones', ancho: 44 },
        { titulo: 'Total', ancho: 15, tipo: 'moneda', total: true },
        { titulo: 'Cobrado', ancho: 15, tipo: 'moneda', total: true },
        { titulo: 'Saldo', ancho: 15, tipo: 'moneda', total: true },
        { titulo: 'Estado', ancho: 14 }
      ],
      filas: this.filteredFacturas.map(f => [
        f.id,
        new Date(f.fecha),
        f.pacienteNombre,
        f.obraSocialNombre ?? '',
        f.turnoFechaHora ? new Date(f.turnoFechaHora) : null,
        f.profesionalNombre ?? '',
        f.detalles.map(d => d.cantidad > 1 ? `${d.prestacionNombre} ×${d.cantidad}` : d.prestacionNombre).join(' + '),
        f.total,
        this.pagado(f),
        this.getSaldo(f),
        f.estado
      ])
    }, `facturas_${fechaLocalISO()}`);
  }

  cerrarModal() { this.atencion = null; this.showPagoModal = false; }
}
