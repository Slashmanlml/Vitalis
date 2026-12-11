import { nombrePublico } from '../utils/nombre-publico';
import { Component, OnInit, OnDestroy, ChangeDetectorRef, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { TurnoService } from '../services/turno.service';
import { ToastService } from '../services/toast.service';
import { Turno } from '../models/turno.model';
import { esDelDiaLocal } from '../utils/fechas';
import { ROLES_PANTALLA_SALA } from '../guards/auth.guard';
import { rolActual } from '../utils/permisos';

@Component({
  // Angular 22 usa OnPush por defecto. Esta pantalla guarda lo que llega del
  // servidor en propiedades comunes (no signals), así que necesita la
  // detección de cambios "de siempre" para que se dibuje al llegar la respuesta.
  changeDetection: ChangeDetectionStrategy.Eager,
  selector: 'app-sala-espera',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './sala-espera.html',
  styleUrls: ['./sala-espera.css']
})
export class SalaEsperaComponent implements OnInit, OnDestroy {
  turnosHoy: Turno[] = [];
  filtroEstado: string = 'todos';
  horaActual: string = '';
  
  // Real-time call variables
  showCallAlert: boolean = false;
  pacienteLlamado: Turno | null = null;
  private pollingInterval: any;

  /** La pantalla de la tele la maneja recepción (y administración). */
  readonly puedeAbrirPantalla = ROLES_PANTALLA_SALA.includes(rolActual());
  /** La médica atiende desde la pantalla de atención; recepción solo llama. */
  readonly esMedico = rolActual() === 'Medico';
  /** El aviso a pantalla completa se ve desde la sala: nombre e inicial del apellido, sin cobertura (Ley 25.326). */
  readonly nombrePublico = nombrePublico;

  /** El estado como se lee (el backend lo guarda sin tilde: "En Atencion"). */
  etiquetaEstado(estado: string): string {
    return ({ 'Solicitado': 'Sin confirmar', 'Confirmado': 'Confirmado', 'En Espera': 'En sala', 'En Atencion': 'En consulta', 'Atendido': 'Atendido', 'Cancelado': 'Cancelado', 'Ausente': 'No vino' } as Record<string, string>)[estado] ?? estado;
  }
  private relojInterval: any;

  constructor(
    private router: Router,
    private turnoService: TurnoService,
    private cdr: ChangeDetectorRef,
    private toast: ToastService
  ) {}

  ngOnInit() {
    this.actualizarReloj();
    this.cargarTurnos();
    
    // Reloj en tiempo real
    this.relojInterval = setInterval(() => {
      this.actualizarReloj();
    }, 1000);

    // Polling de sincronización cada 5 segundos
    this.pollingInterval = setInterval(() => {
      this.cargarTurnos();
    }, 5000);
  }

  ngOnDestroy() {
    if (this.pollingInterval) clearInterval(this.pollingInterval);
    if (this.relojInterval) clearInterval(this.relojInterval);
  }

  actualizarReloj() {
    const ahora = new Date();
    this.horaActual = ahora.toLocaleTimeString('es-AR', {
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit',
      hour12: false
    });
  }

  cargarTurnos() {
    this.turnoService.obtenerDeHoy().subscribe({
      next: (data) => {
        const ahora = new Date();
        const nuevosTurnos = (data || [])
          .filter(t => esDelDiaLocal(t.fechaHora, ahora))
          .sort((a, b) => new Date(a.fechaHora).getTime() - new Date(b.fechaHora).getTime());
        
        // Detectar si algún turno cambió a 'En Atencion' para disparar el llamado automático
        if (this.turnosHoy.length > 0) {
          nuevosTurnos.forEach(nuevo => {
            const viejo = this.turnosHoy.find(t => t.id === nuevo.id);
            if (viejo && viejo.estado !== 'En Atencion' && nuevo.estado === 'En Atencion') {
              this.llamarPaciente(nuevo);
            }
          });
        }
        
        this.turnosHoy = nuevosTurnos;
        this.cdr.detectChanges();
      },
      error: (err) => console.error('Error al actualizar sala de espera:', err)
    });
  }

  llamarPaciente(turno: Turno) {
    this.pacienteLlamado = turno;
    this.showCallAlert = true;
    this.playChime();
    
    // Cierre automático tras 7 segundos
    setTimeout(() => {
      this.showCallAlert = false;
      this.pacienteLlamado = null;
      this.cdr.detectChanges();
    }, 7000);
  }

  /** Abre la pantalla de la sala en otra ventana, para llevarla a la tele o al proyector. */
  abrirPantallaSala() {
    window.open('/pantalla-sala', 'vitalis-pantalla-sala');
  }

  cerrarLlamadoManual() {
    this.showCallAlert = false;
    this.pacienteLlamado = null;
  }

  playChime() {
    try {
      const AudioContextClass = (window as any).AudioContext || (window as any).webkitAudioContext;
      if (!AudioContextClass) return;
      const ctx = new AudioContextClass();
      
      // Primer tono (agudo)
      const osc1 = ctx.createOscillator();
      const gain1 = ctx.createGain();
      osc1.connect(gain1);
      gain1.connect(ctx.destination);
      osc1.frequency.setValueAtTime(659.25, ctx.currentTime); // E5
      gain1.gain.setValueAtTime(0.35, ctx.currentTime);
      gain1.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + 1.2);
      
      // Segundo tono armónico
      const osc2 = ctx.createOscillator();
      const gain2 = ctx.createGain();
      osc2.connect(gain2);
      gain2.connect(ctx.destination);
      osc2.frequency.setValueAtTime(523.25, ctx.currentTime + 0.3); // C5
      gain2.gain.setValueAtTime(0.35, ctx.currentTime + 0.3);
      gain2.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + 1.6);
      
      osc1.start();
      osc1.stop(ctx.currentTime + 1.2);
      osc2.start(ctx.currentTime + 0.3);
      osc2.stop(ctx.currentTime + 1.6);
    } catch (e) {
      console.warn('AudioContext no inicializado por interacción de usuario.', e);
    }
  }

  get filteredTurnos(): Turno[] {
    if (this.filtroEstado === 'todos') return this.turnosHoy;
    return this.turnosHoy.filter(t => t.estado === this.filtroEstado);
  }

  // Contadores de estado en tiempo real
  get countEnEspera(): number {
    return this.turnosHoy.filter(t => t.estado === 'En Espera').length;
  }

  get countEnAtencion(): number {
    return this.turnosHoy.filter(t => t.estado === 'En Atencion').length;
  }

  get countAtendidos(): number {
    return this.turnosHoy.filter(t => t.estado === 'Atendido').length;
  }

  get countSolicitadosOConfirmados(): number {
    return this.turnosHoy.filter(t => t.estado === 'Solicitado' || t.estado === 'Confirmado').length;
  }

  cambiarEstado(turno: Turno, nuevoEstado: string) {
    this.turnoService.editar(turno.id, {
      pacienteId: turno.pacienteId,
      profesionalId: turno.profesionalId,
      obraSocialId: turno.obraSocialId,
      fechaHora: turno.fechaHora,
      confirmado: nuevoEstado === 'Ausente' || nuevoEstado === 'Cancelado' ? turno.confirmado : true,
      estado: nuevoEstado
    }).subscribe({
      next: () => {
        // H-85 (10/12): recepción hace pasar al paciente, pero la atención la
        // registra la médica desde su cuenta. Se lo decimos en el momento.
        if (nuevoEstado === 'En Atencion' && !this.esMedico) {
          this.toast.info(`${turno.pacienteNombre} pasó al consultorio. La médica registra la atención desde "Mis pacientes de hoy".`);
        }
        this.cargarTurnos();
      },
      error: (err) => console.error('Error al cambiar estado de turno:', err)
    });
  }

  /** Igual que el servidor: solo un turno sin llegada cuya hora ya pasó. */
  puedeMarcarAusente(turno: Turno): boolean {
    return (turno.estado === 'Solicitado' || turno.estado === 'Confirmado')
      && new Date(turno.fechaHora).getTime() < Date.now();
  }

  marcarAusente(turno: Turno) {
    if (!confirm(`¿Registrar que ${turno.pacienteNombre} no vino al turno?`)) return;
    this.cambiarEstado(turno, 'Ausente');
  }

  /**
   * Abre la atención del turno. Antes había un botón "Finalizar" que marcaba
   * Atendido sin registrar la consulta (H-15/H-37); ahora el turno se cierra
   * desde la atención, al guardar la consulta.
   */
  atender(turno: Turno) {
    this.router.navigate(['/dashboard/atencion', turno.id]);
  }

  // Cálculo de tiempo transcurrido y demoras
  calcularMinutosEspera(fechaHoraIso: string): number {
    const horaTurno = new Date(fechaHoraIso).getTime();
    const ahora = new Date().getTime();
    const difMin = Math.floor((ahora - horaTurno) / (1000 * 60));
    return Math.max(0, difMin);
  }

  esDemorado(turno: Turno): boolean {
    if (turno.estado !== 'En Espera' && turno.estado !== 'Solicitado' && turno.estado !== 'Confirmado') {
      return false;
    }
    return this.calcularMinutosEspera(turno.fechaHora) > 20;
  }
}
