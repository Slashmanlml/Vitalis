import { Component, OnInit, OnDestroy, ChangeDetectorRef, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterLink } from '@angular/router';
import { TurnoService, LlamadoSala } from '../services/turno.service';

/** Un llamado a consulta tal como se muestra en la pantalla. */
interface Llamado {
  turnoId: number;
  paciente: string;
  profesional: string;
}

/**
 * Pantalla de la sala de espera: se abre en la tele de la sala (o en el
 * proyector) desde la pantalla de Sala de espera. Cuando el médico toca
 * "Llamar a consulta", el turno pasa a "En Atencion" y acá aparece el nombre
 * en grande, con un aviso sonoro y la voz del navegador.
 *
 * Privacidad: la ve cualquiera que esté en la sala, así que solo muestra el
 * primer nombre y la inicial del apellido (utils/nombre-publico.ts), nunca
 * obra social ni estado clínico.
 *
 * No necesita nada nuevo en el servidor: lee los mismos turnos que la Sala de
 * espera y detecta los cambios de estado entre una consulta y la siguiente.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.Eager,
  selector: 'app-pantalla-sala',
  standalone: true,
  imports: [CommonModule, RouterLink],
  templateUrl: './pantalla-sala.html',
  styleUrls: ['./pantalla-sala.css']
})
export class PantallaSalaComponent implements OnInit, OnDestroy {
  hora = '';
  fecha = '';
  /** Llamado que ocupa la pantalla (el último). */
  actual: Llamado | null = null;
  /** Se pone en true unos segundos al llegar un llamado nuevo, para resaltarlo. */
  destacado = false;
  /** Llamados anteriores de hoy, del más nuevo al más viejo. */
  anteriores: Llamado[] = [];
  /** Próximos pacientes que ya llegaron (en espera), en orden de turno. */
  enEspera: { paciente: string; profesional: string; hora: string }[] = [];
  /** El navegador no deja reproducir sonido hasta que alguien toca la pantalla. */
  sonidoActivo = false;

  private estadoPrevio = new Map<number, string>();
  private primeraCarga = true;
  private intervaloDatos: ReturnType<typeof setInterval> | undefined;
  private intervaloReloj: ReturnType<typeof setInterval> | undefined;
  private temporizadorDestacado: ReturnType<typeof setTimeout> | undefined;

  constructor(private turnoService: TurnoService, private cdr: ChangeDetectorRef) {}

  ngOnInit(): void {
    this.actualizarReloj();
    this.cargar();
    this.intervaloReloj = setInterval(() => this.actualizarReloj(), 1000);
    this.intervaloDatos = setInterval(() => this.cargar(), 4000);
  }

  ngOnDestroy(): void {
    clearInterval(this.intervaloDatos);
    clearInterval(this.intervaloReloj);
    clearTimeout(this.temporizadorDestacado);
    if (typeof speechSynthesis !== 'undefined') speechSynthesis.cancel();
  }

  /** Primer toque: habilita el sonido y pasa a pantalla completa. */
  activar(): void {
    this.sonidoActivo = true;
    document.documentElement.requestFullscreen?.().catch(() => { /* sin pantalla completa no pasa nada */ });
    if (this.actual) this.anunciar(this.actual);
  }

  private actualizarReloj(): void {
    const ahora = new Date();
    this.hora = ahora.toLocaleTimeString('es-AR', { hour: '2-digit', minute: '2-digit', hourCycle: 'h23' });
    const f = ahora.toLocaleDateString('es-AR', { weekday: 'long', day: 'numeric', month: 'long' });
    this.fecha = f.charAt(0).toLocaleUpperCase('es-AR') + f.slice(1);
  }

  private cargar(): void {
    this.turnoService.obtenerPantallaSala().subscribe({
      next: (data) => this.procesar(data || []),
      // Una pantalla de pared no muestra errores: si se corta la red, conserva
      // lo último que mostró y vuelve a intentar en el próximo ciclo.
      error: (err) => console.error('Pantalla de la sala: no se pudieron leer los turnos', err)
    });
  }

  /** Llegan solo los de hoy en espera o en consulta, ya ordenados y con el
   *  nombre reducido por el servidor (H-47): el apellido completo nunca llega a la tele. */
  private procesar(deHoy: LlamadoSala[]): void {

    const nuevos: Llamado[] = [];
    for (const t of deHoy) {
      const antes = this.estadoPrevio.get(t.turnoId);
      if (!this.primeraCarga && t.estado === 'En Atencion' && antes !== undefined && antes !== 'En Atencion') {
        nuevos.push(this.aLlamado(t));
      }
      this.estadoPrevio.set(t.turnoId, t.estado);
    }

    if (this.primeraCarga) {
      // Al abrir la pantalla: los que ya están en consulta, el más reciente arriba.
      const enAtencion = deHoy.filter(t => t.estado === 'En Atencion').map(t => this.aLlamado(t)).reverse();
      this.actual = enAtencion[0] ?? null;
      this.anteriores = enAtencion.slice(1, 5);
      this.primeraCarga = false;
    }

    for (const llamado of nuevos) this.mostrar(llamado);

    this.enEspera = deHoy
      .filter(t => t.estado === 'En Espera')
      .slice(0, 6)
      .map(t => ({
        paciente: t.paciente,
        profesional: t.profesional,
        hora: new Date(t.fechaHora).toLocaleTimeString('es-AR', { hour: '2-digit', minute: '2-digit', hourCycle: 'h23' })
      }));
    this.cdr.detectChanges();
  }

  private aLlamado(t: LlamadoSala): Llamado {
    return { turnoId: t.turnoId, paciente: t.paciente, profesional: t.profesional };
  }

  private mostrar(llamado: Llamado): void {
    if (this.actual && this.actual.turnoId !== llamado.turnoId) {
      this.anteriores = [this.actual, ...this.anteriores.filter(a => a.turnoId !== llamado.turnoId)].slice(0, 4);
    }
    this.actual = llamado;
    this.destacado = true;
    clearTimeout(this.temporizadorDestacado);
    this.temporizadorDestacado = setTimeout(() => { this.destacado = false; this.cdr.detectChanges(); }, 9000);
    this.anunciar(llamado);
  }

  private anunciar(llamado: Llamado): void {
    if (!this.sonidoActivo) return;
    this.campana();
    // La voz entra después de la campana, para no pisarla.
    setTimeout(() => this.hablar(`${llamado.paciente}. Por favor, pase al consultorio de ${llamado.profesional}.`), 1300);
  }

  private hablar(texto: string): void {
    if (typeof speechSynthesis === 'undefined') return;
    speechSynthesis.cancel();
    const voz = new SpeechSynthesisUtterance(texto);
    voz.lang = 'es-AR';
    voz.rate = 0.95;
    const espanol = speechSynthesis.getVoices().find(v => v.lang.toLowerCase().startsWith('es'));
    if (espanol) voz.voice = espanol;
    speechSynthesis.speak(voz);
  }

  private campana(): void {
    try {
      const Ctx = (window as any).AudioContext || (window as any).webkitAudioContext;
      if (!Ctx) return;
      const ctx = new Ctx();
      [[659.25, 0], [523.25, 0.32]].forEach(([frecuencia, inicio]) => {
        const osc = ctx.createOscillator();
        const vol = ctx.createGain();
        osc.connect(vol);
        vol.connect(ctx.destination);
        osc.frequency.setValueAtTime(frecuencia, ctx.currentTime + inicio);
        vol.gain.setValueAtTime(0.35, ctx.currentTime + inicio);
        vol.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + inicio + 1.3);
        osc.start(ctx.currentTime + inicio);
        osc.stop(ctx.currentTime + inicio + 1.3);
      });
    } catch {
      // Sin audio la pantalla sigue funcionando.
    }
  }
}
