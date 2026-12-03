import { PaginadorComponent, paginar } from '../shared/paginador';
import { Component, OnInit, ChangeDetectorRef, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { FacturaService } from '../services/factura.service';
import { PrestacionService } from '../services/prestacion.service';
import { CsvExportService } from '../services/csv-export.service';
import { ToastService } from '../services/toast.service';
import { Factura, CrearFactura, RegistrarPago, TurnoSinFacturar } from '../models/factura.model';
import { Prestacion } from '../models/prestacion.model';
import { PrintService } from '../services/print.service';
import { fechaLocalISO } from '../utils/fechas';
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
    private csvExportService: CsvExportService,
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
      next: d => { this.sinFacturar = d; this.cdr.detectChanges(); },
      error: err => console.error('No se pudieron cargar las atenciones sin facturar', err)
    });
  }

  get pendientesVisibles(): TurnoSinFacturar[] {
    return this.verTodasPendientes ? this.sinFacturar : this.sinFacturar.slice(0, 8);
  }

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
    // La consulta es lo que casi siempre se factura: se propone de entrada.
    const consulta = this.prestaciones.find(p => p.codigo === 'CONS-GEN') ?? this.prestaciones[0];
    this.items = consulta ? [{ prestacionId: consulta.id, cantidad: 1 }] : [];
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
    this.facturaService.crear(dto).subscribe({
      next: f => {
        this.toast.success(`Factura N.º ${f.id} emitida`);
        this.atencion = null;
        this.emitiendo = false;
        this.cargarFacturas();
        this.cargarSinFacturar();
      },
      error: err => { console.error('No se pudo emitir la factura', err); this.emitiendo = false; this.cdr.detectChanges(); }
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

  exportarFacturasCSV() {
    const data = this.filteredFacturas.map(f => ({
      'N.º': f.id,
      'Fecha': new Date(f.fecha).toLocaleDateString('es-AR'),
      'Paciente': f.pacienteNombre,
      'Cobertura': f.obraSocialNombre ?? '',
      'Atención': f.turnoFechaHora ? new Date(f.turnoFechaHora).toLocaleString('es-AR', { hourCycle: 'h23' }) : 'Anterior al vínculo con el turno',
      'Profesional': f.profesionalNombre ?? '',
      'Total': f.total.toFixed(2),
      'Cobrado': this.pagado(f).toFixed(2),
      'Saldo': this.getSaldo(f).toFixed(2),
      'Estado': f.estado
    }));
    this.csvExportService.exportToCSV(data, `facturas_${fechaLocalISO()}`);
  }

  cerrarModal() { this.atencion = null; this.showPagoModal = false; }
}
