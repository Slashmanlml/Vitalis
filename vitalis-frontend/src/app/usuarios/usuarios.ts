import { Component, OnInit, ChangeDetectorRef, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { UsuarioService } from '../services/usuario.service';
import { ToastService } from '../services/toast.service';
import { Usuario, CrearUsuario, EditarUsuario, ROLES_USUARIO } from '../models/usuario.model';
import { decodeToken, obtenerEmailUsuario } from '../utils/jwt.util';

@Component({
  changeDetection: ChangeDetectionStrategy.Eager,
  selector: 'app-usuarios',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './usuarios.html',
  styleUrls: ['./usuarios.css']
})
export class UsuariosComponent implements OnInit {
  todosUsuarios: Usuario[] = [];
  usuarios: Usuario[] = [];
  roles = [...ROLES_USUARIO];

  /** El rol escrito como lo dice una persona (el token viaja sin tildes). */
  nombreRol(rol: string): string {
    const nombres: Record<string, string> = { Medico: 'Médico', Facturacion: 'Facturación' };
    return nombres[rol] ?? rol;
  }

  buscar = '';
  emailActual = '';
  showModal = false;
  editMode = false;
  selectedUsuario: Usuario | null = null;
  touched: { [key: string]: boolean } = {};

  form = {
    nombre: '',
    apellido: '',
    email: '',
    password: '',
    rol: ''
  };

  constructor(private service: UsuarioService, private toastService: ToastService, private cdr: ChangeDetectorRef) {}

  ngOnInit() {
    const token = localStorage.getItem('token');
    const claims = token ? decodeToken(token) : null;
    this.emailActual = claims ? obtenerEmailUsuario(claims).toLowerCase() : '';
    this.cargar();
  }

  esUsuarioActual(u: Usuario): boolean {
    return !!this.emailActual && u.email.toLowerCase() === this.emailActual;
  }

  cargar() {
    this.service.obtenerTodos().subscribe({
      next: data => {
        this.todosUsuarios = data;
        this.aplicarFiltro();
        this.cdr.detectChanges();
      },
      error: err => console.error('Error al cargar usuarios', err)
    });
  }

  /** Mismo filtro de estado que el fichero de pacientes. */
  filtroEstado: 'activos' | 'inactivos' | 'todos' = 'activos';

  cambiarFiltro(estado: 'activos' | 'inactivos' | 'todos') {
    this.filtroEstado = estado;
    this.aplicarFiltro();
  }

  aplicarFiltro() {
    const q = this.buscar.trim().toLowerCase();
    this.usuarios = this.todosUsuarios.filter(u =>
      (this.filtroEstado === 'todos' || u.activo === (this.filtroEstado === 'activos'))
      && (!q
        || `${u.nombre} ${u.apellido}`.toLowerCase().includes(q)
        || u.email.toLowerCase().includes(q)
        || this.nombreRol(u.rol).toLowerCase().includes(q))
    );
  }

  abrirNuevo() {
    this.editMode = false; this.selectedUsuario = null;
    this.form = { nombre: '', apellido: '', email: '', password: '', rol: 'Medico' };
    this.touched = {};
    this.showModal = true;
  }

  abrirEditar(u: Usuario) {
    this.editMode = true; this.selectedUsuario = u;
    this.form = { nombre: u.nombre, apellido: u.apellido, email: u.email, password: '', rol: u.rol };
    this.touched = {};
    this.showModal = true;
  }

  isFieldInvalid(field: string): boolean {
    return !!this.touched[field] && !this.isFieldValid(field);
  }

  isFieldValid(field: string): boolean {
    switch (field) {
      case 'nombre': return !!this.form.nombre && this.form.nombre.trim().length >= 2;
      case 'apellido': return !!this.form.apellido && this.form.apellido.trim().length >= 2;
      case 'email': return !!this.form.email && /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(this.form.email);
      case 'rol': return !!this.form.rol && this.roles.includes(this.form.rol as any);
      case 'password': return !this.editMode && !!this.form.password && this.form.password.length >= 6;
      default: return true;
    }
  }

  markFieldTouched(field: string) {
    this.touched[field] = true;
  }

  isFormValid(): boolean {
    return this.isFieldValid('nombre')
      && this.isFieldValid('apellido')
      && this.isFieldValid('email')
      && this.isFieldValid('rol')
      && this.isFieldValid('password');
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
      case 'email':
        if (!this.form.email) return 'Escribí el correo electrónico';
        if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(this.form.email)) return 'Escribí un correo válido';
        return '';
      case 'rol':
        if (!this.form.rol) return 'El rol es requerido';
        return '';
      case 'password':
        if (!this.editMode && !this.form.password) return 'La contraseña es requerida';
        if (!this.editMode && this.form.password.length < 6) return 'La contraseña debe tener al menos 6 caracteres';
        return '';
      default: return '';
    }
  }

  guardar() {
    ['nombre', 'apellido', 'email', 'rol', 'password'].forEach(field => {
      this.touched[field] = true;
    });

    if (!this.isFormValid()) return;

    if (this.editMode && this.selectedUsuario) {
      const dto: EditarUsuario = {
        nombre: this.form.nombre, apellido: this.form.apellido, email: this.form.email, rol: this.form.rol
      };
      this.service.editar(this.selectedUsuario.id, dto).subscribe({
        next: () => {
          this.cargar();
          this.showModal = false;
          this.toastService.success('Usuario actualizado con éxito');
          this.cdr.detectChanges();
        },
        error: err => console.error('Error al actualizar usuario', err)
      });
    } else {
      const dto: CrearUsuario = {
        nombre: this.form.nombre, apellido: this.form.apellido, email: this.form.email,
        password: this.form.password, rol: this.form.rol
      };
      this.service.crear(dto).subscribe({
        next: () => {
          this.cargar();
          this.showModal = false;
          this.toastService.success('Usuario creado con éxito');
          this.cdr.detectChanges();
        },
        error: err => console.error('Error al crear usuario', err)
      });
    }
  }

  desactivar(u: Usuario) {
    if (!u.activo || this.esUsuarioActual(u)) return;
    const confirmacion = `¿Desactivar al usuario ${u.nombre} ${u.apellido} (${u.email})?\n\n` +
      'Dejará de poder iniciar sesión, pero su historial y registros se conservan intactos.';
    if (!confirm(confirmacion)) return;

    this.service.desactivar(u.id).subscribe({
      next: () => {
        this.cargar();
        this.toastService.success('Usuario desactivado correctamente');
        this.cdr.detectChanges();
      },
      error: err => console.error('Error al desactivar usuario', err)
    });
  }

  activar(u: Usuario) {
    if (u.activo) return;
    const confirmacion = `¿Activar nuevamente al usuario ${u.nombre} ${u.apellido} (${u.email})?\n\n` +
      'Volverá a poder iniciar sesión con su rol actual.';
    if (!confirm(confirmacion)) return;

    this.service.reactivar(u.id).subscribe({
      next: () => {
        this.cargar();
        this.toastService.success('Usuario activado correctamente');
        this.cdr.detectChanges();
      },
      error: err => console.error('Error al activar usuario', err)
    });
  }

  cerrarModal() { this.showModal = false; }
}
