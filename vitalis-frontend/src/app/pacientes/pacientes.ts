import { formatearDni } from '../utils/busqueda';
import { ArchivoSeguroPipe } from '../shared/archivo-seguro.pipe';
import { PaginadorComponent, paginar } from '../shared/paginador';
import { Component, OnInit, ChangeDetectorRef, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Router, RouterModule } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { PacienteService } from '../services/paciente.service';
import { ObraSocialService } from '../services/obra-social.service';
import { UploadService } from '../services/upload.service';
import { Paciente, CrearPaciente, EditarPaciente } from '../models/paciente.model';
import { ObraSocial } from '../models/obra-social.model';
import { ToastService } from '../services/toast.service';
import { fechaLocalISO } from '../utils/fechas';
import { puedeEditar } from '../utils/permisos';

@Component({
  // Angular 22 usa OnPush por defecto. Esta pantalla guarda lo que llega del
  // servidor en propiedades comunes (no signals), así que necesita la
  // detección de cambios "de siempre" para que se dibuje al llegar la respuesta.
  changeDetection: ChangeDetectionStrategy.Eager,
  selector: 'app-pacientes',
  standalone: true,
  imports: [CommonModule, RouterModule, FormsModule, PaginadorComponent, ArchivoSeguroPipe],
  templateUrl: './pacientes.html',
  styleUrls: ['./pacientes.css']
})
export class PacientesComponent implements OnInit {
  /** Solo recepción y administración dan de alta, editan o dan de baja. */
  readonly puedeEditarFichero = puedeEditar('pacientes');
  readonly formatearDni = formatearDni;
  pacientes: Paciente[] = [];
  filteredPacientes: Paciente[] = [];
  pacientesPagina: Paciente[] = [];
  pagina = 1;
  readonly tamanioPagina = 15;
  obrasSociales: ObraSocial[] = [];
  readonly hoy = fechaLocalISO();
  searchTerm: string = '';
  filtroEstado: 'activos' | 'inactivos' | 'todos' = 'activos';
  showModal: boolean = false;
  editMode: boolean = false;
  selectedPaciente: Paciente | null = null;
  touched: { [key: string]: boolean } = {};

  form: CrearPaciente & EditarPaciente = {
    nombre: '', apellido: '', dni: '', fechaNacimiento: '', email: '',
    telefono: '', direccion: '', obraSocialId: undefined, numeroAfiliado: '',
    fotoUrl: ''
  };

  constructor(
    private router: Router,
    private pacienteService: PacienteService,
    private obraSocialService: ObraSocialService,
    private uploadService: UploadService,
    private toastService: ToastService,
    private cdr: ChangeDetectorRef
  ) {}

  ngOnInit() {
    this.cargarPacientes();
    this.cargarObrasSociales();
  }

  cargarPacientes() {
    const incluirInactivos = this.filtroEstado !== 'activos';
    this.pacienteService.obtenerTodos(this.searchTerm, incluirInactivos).subscribe({
      next: (data) => {
        this.pacientes = data;
        this.aplicarFiltro();
        this.cdr.detectChanges();
      },
      error: (err) => console.error('Error al cargar pacientes', err)
    });
  }

  cambiarFiltro(filtro: 'activos' | 'inactivos' | 'todos') {
    this.filtroEstado = filtro;
    this.cargarPacientes();
  }

  aplicarFiltro() {
    if (this.filtroEstado === 'activos') {
      this.filteredPacientes = this.pacientes.filter(p => p.activo);
    } else if (this.filtroEstado === 'inactivos') {
      this.filteredPacientes = this.pacientes.filter(p => !p.activo);
    } else {
      this.filteredPacientes = this.pacientes;
    }
    // Orden alfabético por apellido, como un fichero.
    this.filteredPacientes = [...this.filteredPacientes].sort((a, b) =>
      `${a.apellido} ${a.nombre}`.localeCompare(`${b.apellido} ${b.nombre}`, 'es'));
    this.irAPagina(1);
  }

  irAPagina(p: number) {
    this.pagina = p;
    this.pacientesPagina = paginar(this.filteredPacientes, p, this.tamanioPagina);
    this.cdr.detectChanges();
  }

  cargarObrasSociales() {
    this.obraSocialService.obtenerTodas().subscribe({
      next: (data) => {
        this.obrasSociales = data;
        this.cdr.detectChanges();
      },
      error: (err) => console.error('Error al cargar obras sociales', err)
    });
  }

  buscar() {
    this.cargarPacientes();
  }

  abrirNuevo() {
    this.editMode = false;
    this.selectedPaciente = null;
    this.form = { nombre: '', apellido: '', dni: '', fechaNacimiento: '', email: '', telefono: '', direccion: '', obraSocialId: undefined, numeroAfiliado: '', fotoUrl: '' };
    this.touched = {};
    this.showModal = true;
  }

  abrirEditar(p: Paciente) {
    this.editMode = true;
    this.selectedPaciente = p;
    this.form = {
      nombre: p.nombre, apellido: p.apellido, dni: p.dni,
      fechaNacimiento: p.fechaNacimiento ? p.fechaNacimiento.substring(0, 10) : '',
      email: p.email || '', telefono: p.telefono || '',
      direccion: p.direccion || '', obraSocialId: p.obraSocialId,
      numeroAfiliado: p.numeroAfiliado || '',
      fotoUrl: p.fotoUrl || ''
    };
    this.touched = {};
    this.showModal = true;
  }

  requiereNumeroAfiliado(): boolean {
    if (!this.form.obraSocialId) return false;
    const os = this.obrasSociales.find(o => o.id === Number(this.form.obraSocialId));
    return !!os && (os.codigo || '').toUpperCase() !== 'PART';
  }

  isFieldInvalid(field: string): boolean {
    return !!this.touched[field] && !this.isFieldValid(field);
  }

  isFieldValid(field: string): boolean {
    switch (field) {
      case 'nombre': return !!this.form.nombre && this.form.nombre.trim().length >= 2;
      case 'apellido': return !!this.form.apellido && this.form.apellido.trim().length >= 2;
      case 'dni': {
        if (!this.form.dni) return false;
        const cleanDni = this.form.dni.replace(/\./g, '').trim();
        return /^\d{7,8}$/.test(cleanDni);
      }
      case 'fechaNacimiento':
        return !!this.form.fechaNacimiento && this.form.fechaNacimiento <= this.hoy;
      case 'email': return !this.form.email || /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(this.form.email);
      case 'telefono': {
        if (!this.form.telefono) return true;
        const validChars = /^[+0-9\s()-]*$/.test(this.form.telefono);
        if (!validChars) return false;
        const cleanTel = this.form.telefono.replace(/[^\d]/g, '');
        return cleanTel.length >= 6 && cleanTel.length <= 15;
      }
      case 'numeroAfiliado':
        return !this.requiereNumeroAfiliado() || !!(this.form.numeroAfiliado && this.form.numeroAfiliado.trim());
      default: return true;
    }
  }

  markFieldTouched(field: string) {
    this.touched[field] = true;
  }

  /** Lo que falta o está mal, en palabras: el botón deshabilitado dice por qué (docs/31, regla 5). */
  camposFaltantes(): string[] {
    const rotulos: Record<string, string> = {
      nombre: 'el nombre', apellido: 'el apellido', dni: 'el DNI',
      fechaNacimiento: 'la fecha de nacimiento', email: 'un correo válido',
      telefono: 'un teléfono válido', numeroAfiliado: 'el número de afiliado'
    };
    return Object.keys(rotulos).filter(c => !this.isFieldValid(c)).map(c => rotulos[c]);
  }

  isFormValid(): boolean {
    return this.isFieldValid('nombre') &&
           this.isFieldValid('apellido') &&
           this.isFieldValid('dni') &&
           this.isFieldValid('fechaNacimiento') &&
           this.isFieldValid('email') &&
           this.isFieldValid('telefono') &&
           this.isFieldValid('numeroAfiliado');
  }

  getFieldError(field: string): string {
    if (!this.touched[field]) return '';

    switch (field) {
      case 'nombre':
        if (!this.form.nombre) return 'El nombre es requerido';
        if (this.form.nombre.trim().length < 2) return 'El nombre debe tener al menos 2 caracteres';
        return '';
      case 'apellido':
        if (!this.form.apellido) return 'El apellido es requerido';
        if (this.form.apellido.trim().length < 2) return 'El apellido debe tener al menos 2 caracteres';
        return '';
      case 'dni': {
        if (!this.form.dni) return 'El DNI es requerido';
        const cleanDni = this.form.dni.replace(/\./g, '').trim();
        if (!/^\d{7,8}$/.test(cleanDni)) return 'El DNI debe tener 7 u 8 dígitos (puede incluir puntos)';
        return '';
      }
      case 'fechaNacimiento':
        if (!this.form.fechaNacimiento) return 'La fecha de nacimiento es requerida';
        if (this.form.fechaNacimiento > this.hoy) return 'La fecha de nacimiento no puede ser futura';
        return '';
      case 'email':
        if (this.form.email && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(this.form.email)) return 'Email inválido';
        return '';
      case 'telefono': {
        if (this.form.telefono) {
          const validChars = /^[+0-9\s()-]*$/.test(this.form.telefono);
          if (!validChars) return 'El teléfono contiene caracteres no permitidos';
          const cleanTel = this.form.telefono.replace(/[^\d]/g, '');
          if (cleanTel.length < 6 || cleanTel.length > 15) return 'El teléfono debe tener entre 6 y 15 dígitos';
        }
        return '';
      }
      case 'numeroAfiliado':
        if (this.requiereNumeroAfiliado() && !(this.form.numeroAfiliado && this.form.numeroAfiliado.trim())) {
          return 'El número de afiliado es obligatorio para esta obra social';
        }
        return '';
      default: return '';
    }
  }

  guardar() {
    // Mark all fields as touched for validation
    ['nombre', 'apellido', 'dni', 'fechaNacimiento', 'email', 'telefono', 'numeroAfiliado'].forEach(field => {
      this.touched[field] = true;
    });

    if (!this.isFormValid()) {
      return;
    }

    if (this.editMode && this.selectedPaciente) {
      const dto: EditarPaciente = {
        nombre: this.form.nombre, apellido: this.form.apellido,
        telefono: this.form.telefono, email: this.form.email,
        direccion: this.form.direccion, obraSocialId: this.form.obraSocialId,
        numeroAfiliado: this.form.numeroAfiliado,
        fotoUrl: this.form.fotoUrl
      };
      this.pacienteService.editar(this.selectedPaciente.id, dto).subscribe({
        next: () => {
          this.toastService.success('Datos del paciente actualizados con éxito');
          this.cargarPacientes();
          this.showModal = false;
        },
        error: (err) => console.error('Error al actualizar paciente', err)
      });
    } else {
      const dto: CrearPaciente = {
        nombre: this.form.nombre, apellido: this.form.apellido,
        dni: this.form.dni.replace(/\./g, '').trim(),
        fechaNacimiento: this.form.fechaNacimiento,
        email: this.form.email || undefined, telefono: this.form.telefono,
        direccion: this.form.direccion, obraSocialId: this.form.obraSocialId,
        numeroAfiliado: this.form.numeroAfiliado,
        fotoUrl: this.form.fotoUrl
      };
      this.pacienteService.crear(dto).subscribe({
        next: () => {
          this.toastService.success('Paciente registrado con éxito');
          this.cargarPacientes();
          this.showModal = false;
        },
        error: (err) => console.error('Error al registrar paciente', err)
      });
    }
  }

  onFileSelected(event: any) {
    const file: File = event.target.files[0];
    if (file) {
      this.uploadService.subirImagen(file).subscribe({
        next: (res) => {
          this.form.fotoUrl = res.url;
          this.toastService.success('Imagen de perfil subida correctamente');
          this.cdr.detectChanges();
        },
        error: (err) => {
          console.error('Error al subir la imagen', err);
        }
      });
    }
  }

  darDeBaja(p: Paciente) {
    const mensaje = `¿Dar de baja al paciente ${p.nombre} ${p.apellido}?\n\nEl paciente dejará de aparecer en el listado activo, pero se conservará toda su historia clínica y turnos. Podrá reactivarlo en cualquier momento desde el filtro de inactivos.`;
    if (confirm(mensaje)) {
      this.pacienteService.desactivar(p.id).subscribe({
        next: () => {
          this.toastService.success('Paciente dado de baja correctamente');
          this.cargarPacientes();
        },
        error: (err) => console.error('Error al dar de baja al paciente', err)
      });
    }
  }

  reactivar(p: Paciente) {
    this.pacienteService.reactivar(p.id).subscribe({
      next: () => {
        this.toastService.success('Paciente reactivado correctamente');
        this.cargarPacientes();
      },
      error: (err) => console.error('Error al reactivar paciente', err)
    });
  }

  verFicha(p: Paciente) {
    this.router.navigate(['/dashboard/pacientes', p.id]);
  }

  cerrarModal() {
    this.showModal = false;
  }
}
