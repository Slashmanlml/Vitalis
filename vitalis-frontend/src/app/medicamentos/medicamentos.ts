import { Component, OnInit, ChangeDetectorRef, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { MedicamentoService } from '../services/medicamento.service';
import { ToastService } from '../services/toast.service';
import { Medicamento, CrearMedicamento } from '../models/medicamento.model';
import { puedeEditar } from '../utils/permisos';
import { normalizar } from '../utils/busqueda';

@Component({
  changeDetection: ChangeDetectionStrategy.Eager,
  selector: 'app-medicamentos',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './medicamentos.html',
  styleUrls: ['./medicamentos.css']
})
export class MedicamentosComponent implements OnInit {
  puedeEditar = puedeEditar('medicamentos');
  medicamentos: Medicamento[] = [];
  searchTerm = '';
  showModal = false;
  editMode = false;
  selectedMed: Medicamento | null = null;
  form: CrearMedicamento = { nombre: '', presentacion: '' };
  errorFormulario = '';

  constructor(
    private service: MedicamentoService,
    private toastService: ToastService,
    private cdr: ChangeDetectorRef
  ) {}

  ngOnInit() { this.cargar(); }

  cargar() {
    this.service.obtenerTodos(this.searchTerm).subscribe({
      next: d => {
        this.medicamentos = d;
        this.cdr.detectChanges();
      },
      error: err => console.error('Error al cargar medicamentos', err)
    });
  }

  buscar() { this.cargar(); }

  abrirNuevo() {
    this.editMode = false;
    this.selectedMed = null;
    this.form = { nombre: '', presentacion: '' };
    this.errorFormulario = '';
    this.showModal = true;
  }

  abrirEditar(m: Medicamento) {
    this.editMode = true;
    this.selectedMed = m;
    this.form = { nombre: m.nombre, presentacion: m.presentacion || '' };
    this.errorFormulario = '';
    this.showModal = true;
  }

  get posibleDuplicado(): Medicamento | null {
    const nom = normalizar(this.form.nombre);
    if (!nom) return null;
    const pres = normalizar(this.form.presentacion);
    return this.medicamentos.find(m =>
      (!this.editMode || m.id !== this.selectedMed?.id)
      && normalizar(m.nombre) === nom
      && normalizar(m.presentacion) === pres
    ) ?? null;
  }

  guardar() {
    this.errorFormulario = '';
    if (!this.form.nombre || !this.form.nombre.trim()) {
      this.errorFormulario = 'Indicá el nombre genérico del medicamento.';
      return;
    }

    if (this.editMode && this.selectedMed) {
      this.service.editar(this.selectedMed.id, { ...this.form, activo: this.selectedMed.activo }).subscribe({
        next: () => {
          this.toastService.success('Medicamento actualizado');
          this.cargar();
          this.showModal = false;
          this.cdr.detectChanges();
        },
        error: err => console.error('Error al actualizar medicamento', err)
      });
    } else {
      this.service.crear(this.form).subscribe({
        next: () => {
          this.toastService.success('Medicamento registrado');
          this.cargar();
          this.showModal = false;
          this.cdr.detectChanges();
        },
        error: err => console.error('Error al crear medicamento', err)
      });
    }
  }

  eliminar(m: Medicamento) {
    const msg = `¿Dar de baja ${m.nombre}${m.presentacion ? ' (' + m.presentacion + ')' : ''}?\n\n` +
      'Es una baja lógica: deja de aparecer para nuevas recetas, pero las prescripciones históricas se conservan.';
    if (!confirm(msg)) return;

    this.service.eliminar(m.id).subscribe({
      next: () => {
        this.toastService.success('Medicamento dado de baja');
        this.cargar();
        this.cdr.detectChanges();
      },
      error: err => console.error('Error al dar de baja medicamento', err)
    });
  }

  cerrarModal() { this.showModal = false; }
}
