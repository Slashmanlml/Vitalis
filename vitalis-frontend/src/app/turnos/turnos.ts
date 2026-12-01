import { PaginadorComponent, paginar } from '../shared/paginador';
import { Component, OnInit, ChangeDetectorRef, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { TurnoService } from '../services/turno.service';
import { PacienteService } from '../services/paciente.service';
import { ProfesionalService } from '../services/profesional.service';
import { ObraSocialService } from '../services/obra-social.service';
import { Turno, CrearTurno, EditarTurno } from '../models/turno.model';
import { Paciente } from '../models/paciente.model';
import { Profesional } from '../models/profesional.model';
import { ObraSocial } from '../models/obra-social.model';
import { ToastService } from '../services/toast.service';
import { AgendaSemanalComponent, SlotLibre } from '../agenda/agenda-semanal';
import { decodeToken, obtenerRolUsuario, obtenerEmailUsuario } from '../utils/jwt.util';

@Component({
  // Angular 22 usa OnPush por defecto. Esta pantalla guarda lo que llega del
  // servidor en propiedades comunes (no signals), así que necesita la
  // detección de cambios "de siempre" para que se dibuje al llegar la respuesta.
  changeDetection: ChangeDetectionStrategy.Eager,
  selector: 'app-turnos',
  standalone: true,
  imports: [CommonModule, FormsModule, AgendaSemanalComponent, PaginadorComponent],
  templateUrl: './turnos.html',
  styleUrls: ['./turnos.css']
})
export class TurnosComponent implements OnInit {
  turnos: Turno[] = [];
  filteredTurnos: Turno[] = [];
  turnosPagina: Turno[] = [];
  /** Con meses de agenda, por defecto se ve lo que viene, no todo el historial. */
  periodo: 'proximos' | 'hoy' | 'anteriores' | 'todos' = 'proximos';
  pagina = 1;
  readonly tamanioPagina = 20;
  pacientes: Paciente[] = [];
  profesionales: Profesional[] = [];
  obrasSociales: ObraSocial[] = [];
  touched: { [key: string]: boolean } = {};

  /** La pantalla ofrece dos lecturas del mismo dato: listado y agenda. */
  vista: 'tabla' | 'calendario' = 'tabla';

  searchTerm: string = '';
  filtroEstado: string = 'todos';
  showModal: boolean = false;
  editMode: boolean = false;
  selectedTurno: Turno | null = null;
  
  userRol: string = '';
  userEmail: string = '';
  userProfId: number | null = null;

  form: CrearTurno & { confirmado: boolean } = {
    pacienteId: 0, profesionalId: 0, obraSocialId: 0,
    fechaHora: '', confirmado: false
  };

  constructor(
    private turnoService: TurnoService,
    private pacienteService: PacienteService,
    private profesionalService: ProfesionalService,
    private obraSocialService: ObraSocialService,
    private toastService: ToastService,
    private cdr: ChangeDetectorRef
  ) {}

  ngOnInit() {
    this.cargarTurnos();
    this.pacienteService.obtenerTodos().subscribe(d => {
      this.pacientes = d;
      this.cdr.detectChanges();
    });
    this.profesionalService.obtenerTodos().subscribe(d => {
      this.profesionales = d;
      this.detectUserRole();
      this.cdr.detectChanges();
    });
    this.obraSocialService.obtenerTodas().subscribe(d => {
      this.obrasSociales = d;
      this.cdr.detectChanges();
    });
  }

  /**
   * Antes este componente decodificaba el JWT a mano con atob(), igual que hacía
   * bloqueos.ts. Esa copia arrastraba dos errores propios: no traducía base64url
   * y rompía los acentos (los nombres con tilde se mostraban como "MartÃ­nez").
   * Ahora usa jwt.util.ts, que es la única pieza que sabe leer el token.
   *
   * El filtrado por profesional que sigue acá abajo es sólo comodidad de la
   * interfaz: desde esta versión el backend ya no envía los turnos ajenos.
   */
  detectUserRole() {
    const token = localStorage.getItem('token');
    if (!token) return;

    const claims = decodeToken(token);
    if (!claims) return;

    this.userRol = obtenerRolUsuario(claims);
    this.userEmail = obtenerEmailUsuario(claims);

    if (this.userRol === 'Medico') {
      const doc = this.profesionales.find(d => (d.email || '').toLowerCase() === this.userEmail.toLowerCase());
      if (doc) {
        this.userProfId = doc.id;
        this.aplicarFiltros();
      }
    }
  }

  cargarTurnos() {
    this.turnoService.obtenerTodos().subscribe(data => {
      this.turnos = data;
      this.aplicarFiltros();
    });
  }

  aplicarFiltros() {
    let result = this.turnos;
    
    if (this.userRol === 'Medico' && this.userProfId) {
      result = result.filter(t => t.profesionalId === this.userProfId);
    }

    if (this.searchTerm) {
      const term = this.searchTerm.toLowerCase();
      result = result.filter(t =>
        t.pacienteNombre.toLowerCase().includes(term) ||
        (this.userRol !== 'Medico' && t.profesionalNombre.toLowerCase().includes(term))
      );
    }
    if (this.filtroEstado === 'confirmados') result = result.filter(t => t.estado === 'Confirmado');
    else if (this.filtroEstado === 'pendientes') result = result.filter(t => t.estado === 'Solicitado');
    else if (this.filtroEstado === 'atendidos') result = result.filter(t => t.estado === 'Atendido');
    else if (this.filtroEstado === 'cancelados') result = result.filter(t => t.estado === 'Cancelado');

    const inicioHoy = new Date(); inicioHoy.setHours(0, 0, 0, 0);
    const finHoy = new Date(inicioHoy); finHoy.setDate(finHoy.getDate() + 1);
    const fecha = (t: Turno) => new Date(t.fechaHora).getTime();
    if (this.periodo === 'proximos') {
      result = result.filter(t => fecha(t) >= inicioHoy.getTime()).sort((a, b) => fecha(a) - fecha(b));
    } else if (this.periodo === 'hoy') {
      result = result.filter(t => fecha(t) >= inicioHoy.getTime() && fecha(t) < finHoy.getTime()).sort((a, b) => fecha(a) - fecha(b));
    } else if (this.periodo === 'anteriores') {
      result = result.filter(t => fecha(t) < inicioHoy.getTime()).sort((a, b) => fecha(b) - fecha(a));
    }
    this.filteredTurnos = result;
    this.irAPagina(1);
  }

  irAPagina(p: number) {
    this.pagina = p;
    this.turnosPagina = paginar(this.filteredTurnos, p, this.tamanioPagina);
    this.cdr.detectChanges();
  }

  abrirNuevo() {
    this.editMode = false; this.selectedTurno = null;
    const now = new Date();
    const localDate = new Date(now.getTime() - now.getTimezoneOffset() * 60000);
    const local = localDate.toISOString().slice(0, 16);
    this.form = { 
      pacienteId: 0, 
      profesionalId: this.userRol === 'Medico' ? (this.userProfId || 0) : 0, 
      obraSocialId: 0, 
      fechaHora: local, 
      confirmado: false 
    };
    this.touched = {};
    this.showModal = true;
  }

  abrirEditar(t: Turno) {
    this.editMode = true; this.selectedTurno = t;
    const dt = new Date(t.fechaHora);
    const localDate = new Date(dt.getTime() - dt.getTimezoneOffset() * 60000);
    const local = localDate.toISOString().slice(0, 16);
    this.form = {
      pacienteId: t.pacienteId, profesionalId: t.profesionalId,
      obraSocialId: t.obraSocialId, fechaHora: local, confirmado: t.confirmado
    };
    this.touched = {};
    this.showModal = true;
  }

  isFieldInvalid(field: string): boolean {
    return !!this.touched[field] && !this.isFieldValid(field);
  }

  isFieldValid(field: string): boolean {
    switch (field) {
      case 'pacienteId': return !!this.form.pacienteId && this.form.pacienteId > 0;
      case 'profesionalId': return !!this.form.profesionalId && this.form.profesionalId > 0;
      case 'obraSocialId': return !!this.form.obraSocialId && this.form.obraSocialId > 0;
      case 'fechaHora': {
        if (!this.form.fechaHora) return false;
        
        const selectedDate = new Date(this.form.fechaHora);
        const day = selectedDate.getDay();
        if (day === 0 || day === 6) return false; // 0 Sunday, 6 Saturday
        
        const hour = selectedDate.getHours();
        if (hour < 8 || hour >= 20) return false;

        if (!this.editMode) {
          const now = new Date();
          return selectedDate.getTime() >= now.getTime() - 5 * 60 * 1000;
        }
        return true;
      }
      default: return true;
    }
  }

  markFieldTouched(field: string) {
    this.touched[field] = true;
  }

  isFormValid(): boolean {
    return this.isFieldValid('pacienteId') && 
           this.isFieldValid('profesionalId') && 
           this.isFieldValid('obraSocialId') &&
           this.isFieldValid('fechaHora');
  }

  getFieldError(field: string): string {
    if (!this.touched[field]) return '';
    
    switch (field) {
      case 'pacienteId': 
        if (!this.form.pacienteId || this.form.pacienteId === 0) return 'Selecciona un paciente';
        return '';
      case 'profesionalId':
        if (!this.form.profesionalId || this.form.profesionalId === 0) return 'Selecciona un profesional';
        return '';
      case 'obraSocialId':
        if (!this.form.obraSocialId || this.form.obraSocialId === 0) return 'Selecciona una obra social';
        return '';
      case 'fechaHora':
        if (!this.form.fechaHora) return 'La fecha y hora son requeridas';
        const selectedDate = new Date(this.form.fechaHora);
        const day = selectedDate.getDay();
        if (day === 0 || day === 6) {
          return 'No se pueden agendar turnos los fines de semana';
        }
        const hour = selectedDate.getHours();
        if (hour < 8 || hour >= 20) {
          return 'Los turnos deben ser entre las 08:00 y las 20:00';
        }
        if (!this.editMode) {
          const now = new Date();
          if (selectedDate.getTime() < now.getTime() - 5 * 60 * 1000) {
            return 'No se pueden programar turnos en el pasado';
          }
        }
        return '';
      default: return '';
    }
  }

  guardar() {
    ['pacienteId', 'profesionalId', 'obraSocialId', 'fechaHora'].forEach(field => {
      this.touched[field] = true;
    });

    if (!this.isFormValid()) {
      return;
    }

    const fechaHora = new Date(this.form.fechaHora).toISOString();
    if (this.editMode && this.selectedTurno) {
      const dto: EditarTurno = { ...this.form, fechaHora };
      this.turnoService.editar(this.selectedTurno.id, dto).subscribe({
        next: () => {
          this.toastService.success('Turno reprogramado exitosamente');
          this.cargarTurnos();
          this.showModal = false;
        },
        error: (err) => {
          this.toastService.error(err.error?.mensaje || 'Error al reprogramar el turno');
        }
      });
    } else {
      const dto: CrearTurno = { ...this.form, fechaHora };
      this.turnoService.crear(dto).subscribe({
        next: () => {
          this.toastService.success('Turno reservado exitosamente');
          this.cargarTurnos();
          this.showModal = false;
        },
        error: (err) => {
          this.toastService.error(err.error?.mensaje || 'Error al reservar el turno');
        }
      });
    }
  }

  /** Atendido y Cancelado son finales: el backend ya no deja editarlos. */
  cerrado(t: Turno): boolean {
    return t.estado === 'Atendido' || t.estado === 'Cancelado';
  }

  /** Se cancela antes de que empiece la consulta (mismas reglas que EstadosTurno en el backend). */
  puedeCancelar(t: Turno): boolean {
    return ['Solicitado', 'Confirmado', 'En Espera'].includes(t.estado);
  }

  etiquetaEstado(t: Turno): string {
    if (t.estado === 'Solicitado') return t.confirmado ? 'Confirmado' : 'Pendiente';
    if (t.estado === 'En Atencion') return 'En atención';
    if (t.estado === 'En Espera') return 'En espera';
    return t.estado;
  }

  claseEstado(t: Turno): string {
    switch (t.estado) {
      case 'Cancelado': return 'status-danger';
      case 'Atendido': return 'status-neutral';
      case 'En Espera': case 'En Atencion': return 'status-info';
      case 'Confirmado': return 'status-success';
      default: return t.confirmado ? 'status-success' : 'status-warning';
    }
  }

  confirmarTurno(t: Turno) {
    const dto: EditarTurno = {
      pacienteId: t.pacienteId, profesionalId: t.profesionalId,
      obraSocialId: t.obraSocialId, fechaHora: t.fechaHora, confirmado: true,
      // Antes solo se marcaba "confirmado" y el estado quedaba en Solicitado,
      // así que la sala de espera lo seguía mostrando como sin confirmar.
      estado: t.estado === 'Solicitado' ? 'Confirmado' : undefined
    };
    this.turnoService.editar(t.id, dto).subscribe({
      next: () => {
        this.toastService.success('Turno confirmado exitosamente');
        this.cargarTurnos();
      },
      error: (err) => {
        this.toastService.error(err.error?.mensaje || 'Error al confirmar el turno');
      }
    });
  }

  cancelarTurno(t: Turno) {
    // Antes esto llamaba a eliminar() (DELETE físico): borraba el turno de la base en
    // vez de marcarlo "Cancelado", perdiendo el historial y rompiendo con un error
    // genérico si el turno ya tenía una ConsultaMedica asociada (la FK Turno->ConsultaMedica
    // es Restrict). Ahora se actualiza el Estado, igual que hace BloqueoAgendaService al
    // cancelar en cascada -- conserva el registro y dispara el mail de cancelación que
    // TurnoService.EditarAsync ya envía cuando el Estado pasa a "Cancelado".
    if (confirm(`¿Cancelar turno de ${t.pacienteNombre}?`)) {
      const dto: EditarTurno = {
        pacienteId: t.pacienteId, profesionalId: t.profesionalId,
        obraSocialId: t.obraSocialId, fechaHora: t.fechaHora, confirmado: t.confirmado,
        estado: 'Cancelado'
      };
      this.turnoService.editar(t.id, dto).subscribe({
        next: () => {
          this.toastService.success('Turno cancelado exitosamente');
          this.cargarTurnos();
        },
        error: (err) => {
          this.toastService.error(err.error?.mensaje || 'Error al cancelar el turno');
        }
      });
    }
  }

  cambiarVista(v: 'tabla' | 'calendario') {
    this.vista = v;
    this.cdr.detectChanges();
  }

  /**
   * Alta de turno desde un espacio libre de la agenda: se abre el modal ya
   * posicionado en ese día/hora (y en ese profesional, si la columna lo define),
   * en vez de obligar a recargar la fecha a mano.
   */
  agendarEnSlot(slot: SlotLibre) {
    this.abrirNuevo();
    const d = slot.fechaHora;
    const local = new Date(d.getTime() - d.getTimezoneOffset() * 60000)
      .toISOString().slice(0, 16);
    this.form.fechaHora = local;
    if (slot.profesionalId) {
      this.form.profesionalId = slot.profesionalId;
    }
    this.cdr.detectChanges();
  }

  cerrarModal() { this.showModal = false; }
}
