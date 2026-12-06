import { Component, OnInit, ChangeDetectorRef, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { BloqueoService, BloqueoAgenda, ImpactoBloqueo } from '../services/bloqueo.service';
import { ProfesionalService } from '../services/profesional.service';
import { Profesional } from '../models/profesional.model';
import { ToastService } from '../services/toast.service';
import { decodeToken, obtenerRolUsuario, obtenerEmailUsuario } from '../utils/jwt.util';
import { desdeFechaLocalISO, fechaLocalISO, proximosDiasHabiles } from '../utils/fechas';

interface SlotHorario {
  hora: string;
  minutos: number;
}

@Component({
  changeDetection: ChangeDetectionStrategy.Eager,
  selector: 'app-bloqueos',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './bloqueos.html',
  styleUrls: ['./bloqueos.css']
})
export class BloqueosComponent implements OnInit {
  bloqueos: BloqueoAgenda[] = [];
  profesionales: Profesional[] = [];
  userRol = '';
  userProfId: number | null = null;
  profesionalFijoNombre = '';

  readonly hoy = fechaLocalISO();
  readonly diasRapidos = proximosDiasHabiles(new Date(), 8);
  readonly slots: SlotHorario[] = BloqueosComponent.generarSlots();

  modoRango: 'dia' | 'rango' = 'dia';
  /** Primer día con horarios por delante: hoy después de las 19:30 ya no queda nada para bloquear. */
  private static primerDiaDisponible(dias: string[]): string {
    const ahora = new Date();
    const hoy = fechaLocalISO(ahora);
    const pasoElUltimo = ahora.getHours() * 60 + ahora.getMinutes() >= 19 * 60 + 30;
    return dias[0] === hoy && pasoElUltimo && dias.length > 1 ? dias[1] : dias[0];
  }

  fechaInicio = BloqueosComponent.primerDiaDisponible(this.diasRapidos);
  fechaFin = this.fechaInicio;
  todoElDia = false;
  /** Franja sugerida: 08:00 a 12:00, o desde el próximo horario si el día es hoy. */
  private static inicioSugerido(dia: string): number {
    const ahora = new Date();
    if (dia !== fechaLocalISO(ahora)) return 8 * 60;
    const proximo = Math.ceil((ahora.getHours() * 60 + ahora.getMinutes() + 1) / 30) * 30;
    return Math.min(Math.max(proximo, 8 * 60), 19 * 60 + 30);
  }

  horaInicioMin = BloqueosComponent.inicioSugerido(this.fechaInicio);
  horaFinMin = Math.min(this.horaInicioMin + 4 * 60, 20 * 60);
  esperandoFin = false;

  form = {
    profesionalId: 0,
    motivo: ''
  };

  errorFormulario = '';
  cargando = false;
  impacto: ImpactoBloqueo | null = null;
  consultandoImpacto = false;
  guardando = false;

  constructor(
    private bloqueoService: BloqueoService,
    private profesionalService: ProfesionalService,
    private toastService: ToastService,
    private cdr: ChangeDetectorRef
  ) {}

  private static generarSlots(): SlotHorario[] {
    const lista: SlotHorario[] = [];
    for (let m = 8 * 60; m <= 19 * 60 + 30; m += 30) {
      const h = String(Math.floor(m / 60)).padStart(2, '0');
      const min = String(m % 60).padStart(2, '0');
      lista.push({ hora: `${h}:${min}`, minutos: m });
    }
    return lista;
  }

  ngOnInit() {
    this.profesionalService.obtenerTodos().subscribe({
      next: docs => {
        this.profesionales = docs;
        this.aplicarRol(docs);
        this.cargarBloqueos();
        this.cdr.detectChanges();
      },
      error: err => console.error('Error al cargar profesionales', err)
    });
  }

  private aplicarRol(profesionales: Profesional[]) {
    const token = localStorage.getItem('token');
    if (!token) return;
    const claims = decodeToken(token);
    if (!claims) return;

    this.userRol = obtenerRolUsuario(claims);
    const email = obtenerEmailUsuario(claims);

    if (this.userRol === 'Medico' && email) {
      const doc = profesionales.find(d => (d.email || '').toLowerCase() === email.toLowerCase());
      if (doc) {
        this.userProfId = doc.id;
        this.form.profesionalId = doc.id;
        this.profesionalFijoNombre = `${doc.apellido}, ${doc.nombre}`;
      }
    }
  }

  cargarBloqueos() {
    this.cargando = true;
    const peticion = this.userProfId
      ? this.bloqueoService.obtenerPorProfesional(this.userProfId)
      : this.bloqueoService.obtenerTodos();

    peticion.subscribe({
      next: data => {
        this.bloqueos = data;
        this.cargando = false;
        this.cdr.detectChanges();
      },
      error: err => {
        console.error('Error al cargar bloqueos', err);
        this.cargando = false;
        this.cdr.detectChanges();
      }
    });
  }

  // ------------------------------------------------------- selección de fechas y grilla

  cambiarModo(modo: 'dia' | 'rango') {
    this.modoRango = modo;
    if (modo === 'dia') {
      this.fechaFin = this.fechaInicio;
    } else if (this.fechaFin < this.fechaInicio) {
      this.fechaFin = this.fechaInicio;
    }
    this.invalidarImpacto();
  }

  elegirDiaRapido(iso: string) {
    this.fechaInicio = iso;
    if (this.modoRango === 'dia' || this.fechaFin < iso) {
      this.fechaFin = iso;
    }
    this.invalidarImpacto();
  }

  onFechaInicioChange(iso: string) {
    this.fechaInicio = iso;
    if (this.modoRango === 'dia' || this.fechaFin < iso) {
      this.fechaFin = iso;
    }
    this.invalidarImpacto();
  }

  /** Hoy, un horario que ya empezó no se puede bloquear: el servidor lo rechaza
   *  ("No se pueden crear bloqueos en el pasado"), así que tampoco se ofrece. */
  slotPasado(m: number): boolean {
    const ahora = new Date();
    return this.fechaInicio === fechaLocalISO(ahora) && m < ahora.getHours() * 60 + ahora.getMinutes();
  }

  /** La franja elegida empieza antes de ahora (por ejemplo, "todo el día" hoy a la tarde). */
  get empiezaEnElPasado(): boolean {
    const inicio = this.todoElDia ? 8 * 60 : this.horaInicioMin;
    return this.slotPasado(inicio);
  }

  tocarSlot(slot: SlotHorario) {
    if (this.slotPasado(slot.minutos)) return;
    if (!this.esperandoFin || slot.minutos < this.horaInicioMin) {
      this.horaInicioMin = slot.minutos;
      this.horaFinMin = slot.minutos + 30;
      this.esperandoFin = true;
    } else {
      this.horaFinMin = slot.minutos + 30;
      this.esperandoFin = false;
    }
    this.invalidarImpacto();
  }

  slotEnRango(m: number): boolean {
    return m >= this.horaInicioMin && m < this.horaFinMin;
  }

  slotEsInicio(m: number): boolean {
    return m === this.horaInicioMin;
  }

  slotEsFin(m: number): boolean {
    return m === this.horaFinMin - 30;
  }

  formatearMinutos(m: number): string {
    const h = String(Math.floor(m / 60)).padStart(2, '0');
    const min = String(m % 60).padStart(2, '0');
    return `${h}:${min}`;
  }

  etiquetaDiaCorto(iso: string): string {
    const d = desdeFechaLocalISO(iso).toLocaleDateString('es-AR', { weekday: 'short' }).replace('.', '');
    return d.charAt(0).toUpperCase() + d.slice(1);
  }

  numeroDia(iso: string): number {
    return desdeFechaLocalISO(iso).getDate();
  }

  get resumenSeleccion(): string {
    if (!this.fechaInicio) return '';
    const dIni = desdeFechaLocalISO(this.fechaInicio);
    const fechaIniTxt = dIni.toLocaleDateString('es-AR', { weekday: 'long', day: 'numeric', month: 'long' });
    const hIni = this.todoElDia ? '08:00' : this.formatearMinutos(this.horaInicioMin);
    const hFin = this.todoElDia ? '20:00' : this.formatearMinutos(this.horaFinMin);

    if (this.modoRango === 'dia' || this.fechaFin === this.fechaInicio) {
      return this.todoElDia
        ? `${fechaIniTxt}, todo el día (${hIni} a ${hFin})`
        : `${fechaIniTxt}, ${hIni} a ${hFin}`;
    }
    const dFin = desdeFechaLocalISO(this.fechaFin);
    const fechaFinTxt = dFin.toLocaleDateString('es-AR', { weekday: 'long', day: 'numeric', month: 'long' });
    return `${fechaIniTxt} ${hIni} al ${fechaFinTxt} ${hFin}`;
  }

  // ------------------------------------------------------- vigentes / pasados

  get bloqueosVigentes(): BloqueoAgenda[] {
    const ahora = Date.now();
    return this.bloqueos
      .filter(b => new Date(b.fechaHoraFin).getTime() >= ahora)
      .sort((a, b) => new Date(a.fechaHoraInicio).getTime() - new Date(b.fechaHoraInicio).getTime());
  }

  get bloqueosPasados(): BloqueoAgenda[] {
    const ahora = Date.now();
    return this.bloqueos
      .filter(b => new Date(b.fechaHoraFin).getTime() < ahora)
      .sort((a, b) => new Date(b.fechaHoraInicio).getTime() - new Date(a.fechaHoraInicio).getTime());
  }

  estaEnCurso(b: BloqueoAgenda): boolean {
    const ahora = Date.now();
    return new Date(b.fechaHoraInicio).getTime() <= ahora
        && new Date(b.fechaHoraFin).getTime() >= ahora;
  }

  formatearRangoTarjeta(inicioIso: string, finIso: string): string {
    const ini = new Date(inicioIso);
    const fin = new Date(finIso);
    const mismoDia = fechaLocalISO(ini) === fechaLocalISO(fin);
    const fechaIni = ini.toLocaleDateString('es-AR', { weekday: 'long', day: 'numeric', month: 'long' });
    const horaIni = ini.toLocaleTimeString('es-AR', { hour: '2-digit', minute: '2-digit', hour12: false });
    const horaFin = fin.toLocaleTimeString('es-AR', { hour: '2-digit', minute: '2-digit', hour12: false });

    if (mismoDia) {
      return `${fechaIni}, ${horaIni} a ${horaFin}`;
    }
    const fechaFin = fin.toLocaleDateString('es-AR', { weekday: 'long', day: 'numeric', month: 'long' });
    return `${fechaIni} ${horaIni} al ${fechaFin} ${horaFin}`;
  }

  formatearFechaHora24(iso: string): string {
    const d = new Date(iso);
    const fecha = d.toLocaleDateString('es-AR', { weekday: 'short', day: 'numeric', month: 'short' });
    const hora = d.toLocaleTimeString('es-AR', { hour: '2-digit', minute: '2-digit', hour12: false });
    return `${fecha}, ${hora}`;
  }

  // ---------------------------------------------------------------- impacto

  /**
   * Qué falta para poder revisar el bloqueo, dicho en palabras (03/12). Antes el
   * botón quedaba gris sin explicar por qué (por ejemplo, faltaba el motivo).
   */
  get faltantes(): string[] {
    const f: string[] = [];
    const fin = this.modoRango === 'dia' ? this.fechaInicio : this.fechaFin;
    if (!this.form.profesionalId) f.push('elegir el profesional');
    if (!this.form.motivo.trim()) f.push('escribir el motivo');
    if (!this.fechaInicio) f.push('elegir el día');
    else if (this.fechaInicio < this.hoy) f.push('un día que no haya pasado');
    if (this.modoRango === 'rango' && fin && this.fechaInicio && fin < this.fechaInicio) f.push('que "hasta" sea igual o posterior a "desde"');
    if (this.empiezaEnElPasado) f.push('un horario que todavía no pasó');
    return f;
  }

  get rangoInvertido(): boolean {
    return this.modoRango === 'rango' && !!this.fechaFin && !!this.fechaInicio && this.fechaFin < this.fechaInicio;
  }

  /** "jueves 3 de diciembre de 2026": la fecha escrita, aunque el navegador muestre mm/dd. */
  fechaLarga(iso: string): string {
    if (!iso) return '';
    const [a, m, d] = iso.split('-').map(Number);
    return new Date(a, m - 1, d).toLocaleDateString('es-AR', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' });
  }

  get formCompleto(): boolean {
    return this.faltantes.length === 0;
  }

  invalidarImpacto() {
    this.impacto = null;
    this.errorFormulario = '';
  }

  private construirRango(): { inicio: Date; fin: Date } | null {
    this.errorFormulario = '';
    if (!this.form.profesionalId) {
      this.errorFormulario = 'Elegí un profesional.';
      return null;
    }
    if (!this.fechaInicio) {
      this.errorFormulario = 'Elegí la fecha del bloqueo.';
      return null;
    }
    const fFinIso = this.modoRango === 'dia' ? this.fechaInicio : this.fechaFin;
    if (!fFinIso || fFinIso < this.fechaInicio) {
      this.errorFormulario = 'La fecha final no puede ser anterior a la inicial.';
      return null;
    }
    if (!this.form.motivo.trim()) {
      this.errorFormulario = 'Indicá un motivo para el bloqueo.';
      return null;
    }

    const hIni = this.todoElDia ? 8 * 60 : this.horaInicioMin;
    const hFin = this.todoElDia ? 20 * 60 : this.horaFinMin;

    const inicio = desdeFechaLocalISO(this.fechaInicio);
    inicio.setHours(Math.floor(hIni / 60), hIni % 60, 0, 0);

    const fin = desdeFechaLocalISO(fFinIso);
    fin.setHours(Math.floor(hFin / 60), hFin % 60, 0, 0);

    if (inicio >= fin) {
      this.errorFormulario = 'La hora de inicio debe ser anterior a la de fin.';
      return null;
    }
    if (fin <= new Date()) {
      this.errorFormulario = 'No se pueden crear bloqueos completamente en el pasado.';
      return null;
    }
    return { inicio, fin };
  }

  verificarImpacto() {
    const rango = this.construirRango();
    if (!rango) return;

    this.consultandoImpacto = true;
    this.bloqueoService
      .obtenerImpacto(Number(this.form.profesionalId), rango.inicio.toISOString(), rango.fin.toISOString())
      .subscribe({
        next: data => {
          this.impacto = data;
          this.consultandoImpacto = false;
          this.cdr.detectChanges();
        },
        error: err => {
          console.error('Error al consultar el impacto del bloqueo', err);
          this.consultandoImpacto = false;
          this.cdr.detectChanges();
        }
      });
  }

  // ---------------------------------------------------------------- guardar

  confirmar() {
    const rango = this.construirRango();
    if (!rango) return;

    this.guardando = true;
    this.bloqueoService.crear({
      profesionalId: Number(this.form.profesionalId),
      fechaHoraInicio: rango.inicio.toISOString(),
      fechaHoraFin: rango.fin.toISOString(),
      motivo: this.form.motivo.trim()
    }).subscribe({
      next: () => {
        const n = this.impacto?.cantidadTurnos ?? 0;
        this.toastService.success(
          n > 0
            ? `Agenda bloqueada. Se cancelaron ${n} turno${n === 1 ? '' : 's'} y se notificó a los pacientes.`
            : 'Agenda bloqueada. No había turnos en ese rango.'
        );
        this.limpiarFormulario();
        this.cargarBloqueos();
        this.guardando = false;
      },
      error: err => {
        console.error('Error al guardar el bloqueo', err);
        this.guardando = false;
        this.cdr.detectChanges();
      }
    });
  }

  limpiarFormulario() {
    this.form.motivo = '';
    this.todoElDia = false;
    this.esperandoFin = false;
    this.errorFormulario = '';
    this.impacto = null;
  }

  eliminar(id: number) {
    const mensaje = '¿Eliminar este bloqueo?\n\n' +
      'El horario vuelve a estar disponible, pero los turnos que se cancelaron ' +
      'al crearlo NO se restauran ni se avisa a los pacientes.';
    if (!confirm(mensaje)) return;

    this.bloqueoService.eliminar(id).subscribe({
      next: () => {
        this.toastService.success('Bloqueo eliminado');
        this.cargarBloqueos();
      },
      error: err => console.error('Error al eliminar el bloqueo', err)
    });
  }
}
