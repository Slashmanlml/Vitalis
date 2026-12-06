import { Component, OnInit, ChangeDetectorRef, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { PrestacionService } from '../services/prestacion.service';
import { ToastService } from '../services/toast.service';
import { Prestacion } from '../models/prestacion.model';
import { puedeEditar } from '../utils/permisos';
import { normalizar } from '../utils/busqueda';

@Component({
  changeDetection: ChangeDetectionStrategy.Eager,
  selector: 'app-prestaciones',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './prestaciones.html',
  styleUrls: ['./prestaciones.css']
})
export class PrestacionesComponent implements OnInit {
  puedeEditar = puedeEditar('prestaciones');
  prestaciones: Prestacion[] = [];
  /** Buscador del listado: nombre o código, sin importar tildes. */
  buscar = '';
  get prestacionesFiltradas(): Prestacion[] {
    const palabras = normalizar(this.buscar).split(' ').filter(Boolean);
    if (palabras.length === 0) return this.prestaciones;
    return this.prestaciones.filter(p => {
      const texto = normalizar(`${p.nombre} ${p.codigo}`);
      return palabras.every(w => texto.includes(w));
    });
  }
  showModal = false;
  editMode = false;
  selectedP: Prestacion | null = null;
  form: any = { nombre: '', codigo: '', importeBase: 0, activa: true };

  private readonly formatoMoneda = new Intl.NumberFormat('es-AR', {
    style: 'currency',
    currency: 'ARS',
    minimumFractionDigits: 0,
    maximumFractionDigits: 2
  });

  constructor(
    private service: PrestacionService,
    private toastService: ToastService,
    private cdr: ChangeDetectorRef
  ) {}

  ngOnInit() { this.cargar(); }

  formatearImporte(valor: number): string {
    return this.formatoMoneda.format(valor ?? 0);
  }

  cargar() {
    this.service.obtenerTodas().subscribe({
      next: d => {
        this.prestaciones = d;
        this.cdr.detectChanges();
      },
      error: err => console.error('Error al cargar prestaciones', err)
    });
  }

  abrirNuevo() {
    this.editMode = false;
    this.selectedP = null;
    this.form = { nombre: '', codigo: '', importeBase: 0, activa: true };
    this.showModal = true;
  }

  abrirEditar(p: Prestacion) {
    this.editMode = true;
    this.selectedP = p;
    this.form = { nombre: p.nombre, codigo: p.codigo, importeBase: p.importeBase, activa: p.activa };
    this.showModal = true;
  }

  guardar() {
    if (this.editMode && this.selectedP) {
      this.service.editar(this.selectedP.id, this.form).subscribe({
        next: () => {
          this.toastService.success('Prestación actualizada');
          this.cargar();
          this.showModal = false;
          this.cdr.detectChanges();
        },
        error: err => console.error('Error al actualizar prestación', err)
      });
    } else {
      this.service.crear(this.form).subscribe({
        next: () => {
          this.toastService.success('Prestación creada');
          this.cargar();
          this.showModal = false;
          this.cdr.detectChanges();
        },
        error: err => console.error('Error al crear prestación', err)
      });
    }
  }

  eliminar(p: Prestacion) {
    if (confirm(`¿Eliminar ${p.nombre}?`)) {
      this.service.eliminar(p.id).subscribe({
        next: () => {
          this.toastService.success('Prestación eliminada');
          this.cargar();
          this.cdr.detectChanges();
        },
        error: err => console.error('Error al eliminar prestación', err)
      });
    }
  }

  cerrarModal() { this.showModal = false; }
}
