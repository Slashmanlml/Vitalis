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
import { BuscadorPacienteComponent } from '../shared/buscador-paciente';
import { SelectorHorarioComponent } from '../shared/selector-horario';
import { fechaLocalISO } from '../utils/fechas';
import { formatearDni } from '../utils/busqueda';
import { decodeToken, obtenerRolUsuario, obtenerEmailUsuario } from '../utils/jwt.util';

@Component({
  // Angular 22 usa OnPush por defecto. Esta pantalla guarda lo que llega del
  // servidor en propiedades comunes (no signals), así que necesita la
  // detección de cambios "de siempre" para que se dibuje al llegar la respuesta.
  changeDetection: ChangeDetectionStrategy.Eager,
  selector: 'app-turnos',
  standalone: true,
  imports: [CommonModule, FormsModule, AgendaSemanalComponent, PaginadorComponent, BuscadorPacienteComponent, SelectorHorarioComponent],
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
    else if (this.filtroEstado === 'ausentes') result = result.filter(t => t.estado === 'Ausente');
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

  /** Código de la cobertura de quien paga la consulta (igual que AgendaClinica en el backend). */
  static readonly CODIGO_PARTICULAR = 'PART';

  /** Día con el que abre el selector de horario (AAAA-MM-DD). */
  fechaInicialSelector = '';

  abrirNuevo() {
    // La agenda la maneja recepción: el médico no abre formularios de turnos
    // (el servidor igual lo rechaza; esto evita que la pantalla lo sugiera).
    if (this.esMedico) return;
    this.editMode = false; this.selectedTurno = null;
    this.form = {
      pacienteId: 0,
      profesionalId: this.userRol === 'Medico' ? (this.userProfId || 0) : 0,
      obraSocialId: 0,
      fechaHora: '',
      confirmado: false
    };
    this.fechaInicialSelector = '';
    this.touched = {};
    this.showModal = true;
  }

  /**
   * Editar un turno es reprogramarlo: paciente y médico quedan fijos (cambiarlos
   * es dar otro turno, y el servidor lo rechaza). Se puede mover el horario y
   * pasar a Particular. El check "Confirmado" que había acá se quitó: confirmar
   * tiene su propio botón y su propio estado.
   */
  abrirEditar(t: Turno) {
    if (this.esMedico || !this.puedeReprogramar(t)) return;
    this.editMode = true; this.selectedTurno = t;
    this.form = {
      pacienteId: t.pacienteId, profesionalId: t.profesionalId,
      obraSocialId: t.obraSocialId, fechaHora: t.fechaHora, confirmado: t.confirmado
    };
    this.fechaInicialSelector = fechaLocalISO(new Date(t.fechaHora));
    this.touched = {};
    this.showModal = true;
  }

  // ---- paciente y cobertura ---------------------------------------------

  get pacienteSeleccionado(): Paciente | undefined {
    return this.pacientes.find(p => p.id === this.form.pacienteId);
  }

  get obraSocialParticular(): ObraSocial | undefined {
    return this.obrasSociales.find(o => o.codigo === TurnosComponent.CODIGO_PARTICULAR);
  }

  /**
   * Las coberturas posibles para el turno: la del paciente y Particular. Antes
   * se elegía de la lista completa y se podía dar un turno "por OSDE" a un
   * afiliado de PAMI; ahora el servidor también lo rechaza.
   */
  get opcionesCobertura(): { id: number; nombre: string; detalle: string }[] {
    const p = this.pacienteSeleccionado;
    if (!p) return [];
    const opciones: { id: number; nombre: string; detalle: string }[] = [];
    if (p.obraSocialId && p.obraSocialId !== this.obraSocialParticular?.id) {
      opciones.push({
        id: p.obraSocialId,
        nombre: p.obraSocialNombre || 'Obra social del paciente',
        detalle: p.numeroAfiliado ? `Afiliado ${p.numeroAfiliado}` : 'Sin número de afiliado cargado'
      });
    }
    const part = this.obraSocialParticular;
    if (part) {
      opciones.push({ id: part.id, nombre: part.nombre, detalle: 'Paga la consulta' });
    }
    return opciones;
  }

  pacienteElegido(p: Paciente | null) {
    this.form.pacienteId = p?.id ?? 0;
    this.touched['pacienteId'] = true;
    // La cobertura por defecto es la del paciente; sin cobertura, Particular.
    this.form.obraSocialId = p ? (p.obraSocialId || this.obraSocialParticular?.id || 0) : 0;
    this.cdr.detectChanges();
  }

  profesionalCambiado() {
    // Otro médico es otra agenda: el horario elegido deja de valer.
    this.form.fechaHora = '';
    this.touched['profesionalId'] = true;
  }

  horarioElegido(fechaHoraUtc: string) {
    this.form.fechaHora = fechaHoraUtc;
    this.touched['fechaHora'] = true;
  }

  get profesionalSeleccionado(): Profesional | undefined {
    return this.profesionales.find(p => p.id === this.form.profesionalId);
  }

  /** Frase de confirmación: qué se va a reservar, antes de tocar el botón. */
  get resumen(): string {
    const p = this.pacienteSeleccionado;
    if (!p || !this.form.fechaHora) return '';
    const fecha = new Date(this.form.fechaHora);
    const dia = fecha.toLocaleDateString('es-AR', { weekday: 'long', day: 'numeric', month: 'long' });
    const hora = fecha.toLocaleTimeString('es-AR', { hour: '2-digit', minute: '2-digit', hourCycle: 'h23' });
    const os = this.opcionesCobertura.find(o => o.id === this.form.obraSocialId)?.nombre ?? '';
    const prof = this.profesionalSeleccionado;
    const medico = prof ? ` · Dr/a. ${prof.nombre} ${prof.apellido}` : '';
    return `${dia}, ${hora} hs · ${p.nombre} ${p.apellido} · ${os}${medico}`;
  }

  dniDe(p: Paciente): string { return formatearDni(p.dni); }

  // ---- validación -------------------------------------------------------

  isFieldInvalid(field: string): boolean {
    return !!this.touched[field] && !this.isFieldValid(field);
  }

  /**
   * El horario ya viene validado por el servidor (solo se pueden tocar los
   * libres), así que acá alcanza con que cada dato esté presente.
   */
  isFieldValid(field: string): boolean {
    switch (field) {
      case 'pacienteId': return this.form.pacienteId > 0;
      case 'profesionalId': return this.form.profesionalId > 0;
      case 'obraSocialId': return this.opcionesCobertura.some(o => o.id === this.form.obraSocialId);
      case 'fechaHora': return !!this.form.fechaHora;
      default: return true;
    }
  }

  markFieldTouched(field: string) {
    this.touched[field] = true;
  }

  isFormValid(): boolean {
    return ['pacienteId', 'profesionalId', 'obraSocialId', 'fechaHora'].every(f => this.isFieldValid(f));
  }

  /** Lo que falta, en palabras: el botón no queda gris sin explicación. */
  get faltante(): string {
    if (!this.isFieldValid('pacienteId')) return 'Falta elegir el paciente.';
    if (!this.isFieldValid('profesionalId')) return 'Falta elegir el médico.';
    if (!this.isFieldValid('obraSocialId')) return 'Falta elegir la cobertura.';
    if (!this.isFieldValid('fechaHora')) return 'Falta elegir un horario libre.';
    return '';
  }

  getFieldError(field: string): string {
    if (!this.touched[field] || this.isFieldValid(field)) return '';
    switch (field) {
      case 'pacienteId': return 'Elegí un paciente';
      case 'profesionalId': return 'Elegí un médico';
      case 'obraSocialId': return 'Elegí la cobertura';
      case 'fechaHora': return 'Elegí un horario libre';
      default: return '';
    }
  }

  guardar() {
    ['pacienteId', 'profesionalId', 'obraSocialId', 'fechaHora'].forEach(f => this.touched[f] = true);
    if (!this.isFormValid()) return;

    // Los errores del servidor (horario tomado mientras tanto, por ejemplo) los
    // muestra el ErrorInterceptor global; acá no se repite el aviso.
    if (this.editMode && this.selectedTurno) {
      const t = this.selectedTurno;
      // Sin cambio de horario ni de cobertura no hay nada que reprogramar:
      // no se avisa "reprogramado" si el turno quedó igual.
      const mismoHorario = new Date(this.form.fechaHora).getTime() === new Date(t.fechaHora).getTime();
      if (mismoHorario && this.form.obraSocialId === t.obraSocialId) {
        this.toastService.info('No hubo cambios: elegí otro horario para reprogramar.');
        return;
      }
      const dto: EditarTurno = {
        pacienteId: t.pacienteId, profesionalId: t.profesionalId,
        obraSocialId: this.form.obraSocialId, fechaHora: this.form.fechaHora,
        confirmado: t.confirmado, estado: t.estado
      };
      this.turnoService.editar(t.id, dto).subscribe({
        next: () => {
          this.toastService.success('Turno reprogramado');
          this.cargarTurnos();
          this.showModal = false;
        },
        error: (err) => console.error('No se pudo reprogramar el turno', err)
      });
    } else {
      const dto: CrearTurno = {
        pacienteId: this.form.pacienteId, profesionalId: this.form.profesionalId,
        obraSocialId: this.form.obraSocialId, fechaHora: this.form.fechaHora
      };
      this.turnoService.crear(dto).subscribe({
        next: () => {
          this.toastService.success('Turno reservado');
          this.cargarTurnos();
          this.showModal = false;
        },
        error: (err) => console.error('No se pudo reservar el turno', err)
      });
    }
  }

  /** Solo se reprograma lo pendiente o confirmado (mismo criterio que el servidor). */
  puedeReprogramar(t: Turno): boolean {
    return t.estado === 'Solicitado' || t.estado === 'Confirmado';
  }

  /** Atendido y Cancelado son finales: el backend ya no deja editarlos. */
  cerrado(t: Turno): boolean {
    return t.estado === 'Atendido' || t.estado === 'Cancelado' || t.estado === 'Ausente';
  }

  /** La agenda la maneja recepción: la médica la consulta, no la modifica (03/12). */
  get esMedico(): boolean { return this.userRol === 'Medico'; }

  /** Se cancela antes de que empiece la consulta (mismas reglas que EstadosTurno en el backend). */
  puedeCancelar(t: Turno): boolean {
    return ['Solicitado', 'Confirmado', 'En Espera'].includes(t.estado);
  }

  etiquetaEstado(t: Turno): string {
    if (t.estado === 'Solicitado') return t.confirmado ? 'Confirmado' : 'Pendiente';
    if (t.estado === 'En Atencion') return 'En atención';
    if (t.estado === 'En Espera') return 'En espera';
    if (t.estado === 'Ausente') return 'No vino';
    return t.estado;
  }

  claseEstado(t: Turno): string {
    switch (t.estado) {
      case 'Cancelado': return 'status-danger';
      case 'Atendido': return 'status-neutral';
      case 'Ausente': return 'status-warning';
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
        this.toastService.success('Turno confirmado');
        this.cargarTurnos();
      },
      error: (err) => console.error('No se pudo confirmar el turno', err)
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
          this.toastService.success('Turno cancelado');
          this.cargarTurnos();
        },
        error: (err) => console.error('No se pudo cancelar el turno', err)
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
    if (this.esMedico) return;
    this.abrirNuevo();
    this.form.fechaHora = slot.fechaHora.toISOString();
    this.fechaInicialSelector = fechaLocalISO(slot.fechaHora);
    if (slot.profesionalId) {
      this.form.profesionalId = slot.profesionalId;
    }
    this.cdr.detectChanges();
  }

  cerrarModal() { this.showModal = false; }
}
