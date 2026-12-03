import { Component, OnInit, ChangeDetectorRef, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { LiquidacionService } from '../services/liquidacion.service';
import { ProfesionalService } from '../services/profesional.service';
import { Liquidacion, CrearLiquidacion } from '../models/liquidacion.model';
import { Profesional } from '../models/profesional.model';
import { fechaLocalISO } from '../utils/fechas';

@Component({
  // Angular 22 usa OnPush por defecto. Esta pantalla guarda lo que llega del
  // servidor en propiedades comunes (no signals), así que necesita la
  // detección de cambios "de siempre" para que se dibuje al llegar la respuesta.
  changeDetection: ChangeDetectionStrategy.Eager,
  selector: 'app-liquidaciones',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './liquidaciones.html',
  styleUrls: ['./liquidaciones.css']
})
export class LiquidacionesComponent implements OnInit {
  liquidaciones: Liquidacion[] = [];
  profesionales: Profesional[] = [];
  filtroEstado: string = 'todas';
  showModal: boolean = false;
  form: CrearLiquidacion = { profesionalId: 0, periodoDesde: '', periodoHasta: '' };

  constructor(
    private service: LiquidacionService,
    private profesionalService: ProfesionalService,
    private cdr: ChangeDetectorRef
  ) {}

  ngOnInit() {
    this.cargar();
    this.profesionalService.obtenerTodos().subscribe(d => {
      this.profesionales = d;
      this.cdr.detectChanges();
    });
  }

  get filtered() {
    if (this.filtroEstado === 'todas') return this.liquidaciones;
    return this.liquidaciones.filter(l => l.estado === this.filtroEstado);
  }

  cargar() {
    this.service.obtenerTodas().subscribe(d => {
      this.liquidaciones = d;
      this.cdr.detectChanges();
    });
  }

  /** Último día que se puede liquidar: ayer. El servidor solo liquida períodos
   *  cerrados (H-46); si el período llegara a hoy, las atenciones que falten
   *  registrar quedarían afuera de toda liquidación. */
  get ultimoDiaLiquidable(): string {
    const hoy = new Date();
    return fechaLocalISO(new Date(hoy.getFullYear(), hoy.getMonth(), hoy.getDate() - 1));
  }

  get periodoAbierto(): boolean {
    return !!this.form.periodoHasta && this.form.periodoHasta > this.ultimoDiaLiquidable;
  }

  get periodoInvertido(): boolean {
    return !!this.form.periodoDesde && !!this.form.periodoHasta && this.form.periodoDesde > this.form.periodoHasta;
  }

  abrirModal() {
    // Del 1 del mes hasta ayer (el 1 de cada mes: el mes anterior completo).
    const ayer = new Date();
    ayer.setDate(ayer.getDate() - 1);
    const inicio = new Date(ayer.getFullYear(), ayer.getMonth(), 1);
    this.form = {
      profesionalId: 0,
      periodoDesde: fechaLocalISO(inicio),
      periodoHasta: fechaLocalISO(ayer)
    };
    this.showModal = true;
  }

  guardar() {
    this.service.crear(this.form).subscribe(() => {
      this.cargar();
      this.showModal = false;
      this.cdr.detectChanges();
    });
  }

  liquidar(l: Liquidacion) {
    this.service.liquidar(l.id).subscribe(() => {
      this.cargar();
      this.cdr.detectChanges();
    });
  }

  getEstadoClass(e: string): string {
    const map: any = { 'Liquidada': 'status-success', 'Pendiente': 'status-warning' };
    return map[e] || 'status-pending';
  }

  cerrarModal() { this.showModal = false; }
}
