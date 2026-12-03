import { ChangeDetectionStrategy, ChangeDetectorRef, Component, EventEmitter, Input, OnChanges, OnDestroy, Output, SimpleChanges } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Subscription } from 'rxjs';
import { TurnoService } from '../services/turno.service';
import { DisponibilidadDia, HorarioAgenda } from '../models/turno.model';
import { desdeFechaLocalISO, fechaLocalISO, proximosDiasHabiles } from '../utils/fechas';

/**
 * Elección de día y horario de un turno sobre la agenda real del profesional.
 *
 * Antes era un campo fecha-hora libre: se podía elegir cualquier minuto
 * (09:47), un sábado o un horario ocupado, y el error aparecía recién al
 * guardar. Ahora el servidor devuelve los horarios del día con su estado
 * (GET /api/Turnos/disponibilidad), calculados con las mismas reglas que usa
 * al reservar, y acá solo se pueden tocar los libres. El estado no se comunica
 * solo con color: cada horario no disponible lleva un ícono y su motivo.
 */
@Component({
  selector: 'app-selector-horario',
  standalone: true,
  imports: [CommonModule],
  changeDetection: ChangeDetectionStrategy.Eager,
  template: `
    <div class="selector" *ngIf="profesionalId; else sinProfesional">
      <div class="dias" role="group" aria-label="Día del turno">
        <button type="button" *ngFor="let d of dias" class="dia" [class.elegido]="d === fecha"
                [attr.aria-pressed]="d === fecha" (click)="elegirDia(d)">
          <span class="dia-semana">{{ etiquetaDia(d) }}</span>
          <span class="dia-numero">{{ numeroDia(d) }}</span>
        </button>
        <label class="otra-fecha" title="Elegir otra fecha">
          <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><rect x="3" y="4" width="18" height="18" rx="2"/><line x1="16" y1="2" x2="16" y2="6"/><line x1="8" y1="2" x2="8" y2="6"/><line x1="3" y1="10" x2="21" y2="10"/></svg>
          <span class="sr-only">Otra fecha</span>
          <input type="date" [min]="hoy" [value]="fecha" (change)="elegirDia($any($event.target).value)" aria-label="Otra fecha" />
        </label>
      </div>

      <p class="titulo-dia">{{ tituloDia }}</p>

      <div class="estado-carga" *ngIf="cargando" role="status">Buscando horarios…</div>
      <div class="estado-carga" *ngIf="error && !cargando" role="alert">{{ error }}</div>

      <ng-container *ngIf="!cargando && !error && disponibilidad as d">
        <p class="sin-atencion" *ngIf="!d.diaDeAtencion">{{ d.motivo }}</p>
        <ng-container *ngIf="d.diaDeAtencion">
          <div class="grilla" role="radiogroup" [attr.aria-label]="'Horarios del ' + tituloDia">
            <button type="button" *ngFor="let h of d.horarios" class="horario" role="radio"
                    [class.libre]="h.estado === 'Libre'" [class.elegido]="mismo(h.fechaHora, valor)"
                    [attr.aria-checked]="mismo(h.fechaHora, valor)" [disabled]="h.estado !== 'Libre'"
                    [attr.aria-label]="h.hora + ': ' + descripcion(h)" [title]="descripcion(h)"
                    (click)="elegirHorario(h)">
              <span class="icono" aria-hidden="true" [ngSwitch]="h.estado">
                <svg *ngSwitchCase="'Bloqueado'" width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4"><rect x="5" y="11" width="14" height="10" rx="2"/><path d="M8 11V7a4 4 0 0 1 8 0v4"/></svg>
                <svg *ngSwitchCase="'Ocupado'" width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4"><circle cx="12" cy="8" r="4"/><path d="M4 21v-1a6 6 0 0 1 6-6h4a6 6 0 0 1 6 6v1"/></svg>
                <svg *ngSwitchCase="'PacienteOcupado'" width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4"><circle cx="12" cy="12" r="9"/><line x1="12" y1="8" x2="12" y2="13"/><line x1="12" y1="16.5" x2="12" y2="16.5"/></svg>
                <svg *ngSwitchCase="'Libre'" width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="3" [style.visibility]="mismo(h.fechaHora, valor) ? 'visible' : 'hidden'"><polyline points="20 6 9 17 4 12"/></svg>
              </span>
              {{ h.hora }}
            </button>
          </div>
          <p class="resumen">
            <strong>{{ libres }}</strong> {{ libres === 1 ? 'horario libre' : 'horarios libres' }}
            <span class="leyenda"><span class="muestra ocupado"></span>ocupado <span class="muestra bloqueado"></span>bloqueado por el médico <span class="muestra pasado"></span>ya pasó</span>
          </p>
        </ng-container>
      </ng-container>
    </div>
    <ng-template #sinProfesional>
      <p class="sin-atencion">Elegí primero el médico para ver su agenda.</p>
    </ng-template>
  `,
  styles: [`
    :host { display: block; }
    .sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); white-space: nowrap; }
    .dias { display: flex; gap: 6px; overflow-x: auto; padding-bottom: 2px; }
    .dia {
      display: flex; flex-direction: column; align-items: center; min-width: 54px; padding: 6px 8px;
      border: 1px solid var(--border-color); border-radius: var(--radius-sm); background: var(--bg-card);
      color: var(--text-primary); font: inherit; cursor: pointer; transition: var(--transition-fast);
    }
    .dia:hover { border-color: var(--color-primary); }
    .dia.elegido { background: var(--color-primary); border-color: var(--color-primary); color: var(--text-on-color); }
    .dia-semana { font-size: 0.7rem; text-transform: uppercase; letter-spacing: 0.04em; opacity: 0.85; }
    .dia-numero { font-size: 1.05rem; font-weight: 700; line-height: 1.2; }
    .otra-fecha {
      position: relative; display: grid; place-items: center; min-width: 44px; border: 1px dashed var(--border-color);
      border-radius: var(--radius-sm); color: var(--text-secondary); cursor: pointer;
    }
    .otra-fecha input { position: absolute; inset: 0; opacity: 0; cursor: pointer; }
    .otra-fecha:focus-within { box-shadow: var(--focus-ring); }
    .dia:focus-visible, .horario:focus-visible { outline: none; box-shadow: var(--focus-ring); }
    .titulo-dia { margin: 12px 0 8px; font-weight: 600; color: var(--text-primary); }
    .titulo-dia::first-letter { text-transform: uppercase; }
    .grilla { display: grid; grid-template-columns: repeat(auto-fill, minmax(76px, 1fr)); gap: 6px; }
    .horario {
      display: inline-flex; align-items: center; justify-content: center; gap: 4px; padding: 7px 4px;
      border-radius: var(--radius-sm); font: inherit; font-size: 0.88rem; font-variant-numeric: tabular-nums;
      border: 1px solid transparent; background: var(--bg-secondary); color: var(--text-muted); cursor: not-allowed;
    }
    .horario.libre { background: var(--bg-card); border-color: var(--border-color); color: var(--text-primary); cursor: pointer; }
    .horario.libre:hover { border-color: var(--color-primary); color: var(--color-primary); }
    .horario.elegido { background: var(--color-primary); border-color: var(--color-primary); color: var(--text-on-color); font-weight: 600; }
    .horario.elegido:hover { color: var(--text-on-color); }
    .horario:disabled { text-decoration: line-through; }
    .horario .icono { display: inline-flex; width: 12px; }
    .resumen { margin: 10px 0 0; font-size: 0.8rem; color: var(--text-secondary); display: flex; flex-wrap: wrap; gap: 4px 12px; }
    .resumen strong { color: var(--text-primary); }
    .leyenda { display: inline-flex; align-items: center; gap: 6px; flex-wrap: wrap; color: var(--text-muted); }
    .muestra { display: inline-block; width: 10px; height: 10px; border-radius: 3px; background: var(--bg-secondary); border: 1px solid var(--border-color); margin-left: 4px; }
    .sin-atencion, .estado-carga { margin: 8px 0 0; padding: 12px; border-radius: var(--radius-sm); background: var(--bg-secondary); color: var(--text-secondary); font-size: 0.88rem; }
  `]
})
export class SelectorHorarioComponent implements OnChanges, OnDestroy {
  @Input() profesionalId = 0;
  @Input() pacienteId = 0;
  /** Al reprogramar: el propio turno no cuenta como ocupado. */
  @Input() excluirTurnoId = 0;
  /** Inicio elegido (UTC, ISO) o '' si no hay. */
  @Input() valor = '';
  /** Día con el que abre (AAAA-MM-DD). Si no se indica, el primer día hábil. */
  @Input() fechaInicial = '';
  @Output() valorChange = new EventEmitter<string>();

  readonly hoy = fechaLocalISO();
  dias = proximosDiasHabiles(new Date(), 10);
  fecha = this.dias[0];
  disponibilidad: DisponibilidadDia | null = null;
  cargando = false;
  error = '';
  private pedido?: Subscription;

  constructor(private turnoService: TurnoService, private cdr: ChangeDetectorRef) {}

  ngOnChanges(cambios: SimpleChanges) {
    if (cambios['fechaInicial'] && this.fechaInicial) {
      this.fecha = this.fechaInicial;
      if (!this.dias.includes(this.fecha)) {
        this.dias = proximosDiasHabiles(desdeFechaLocalISO(this.fecha), 10);
      }
    }
    if (cambios['profesionalId'] || cambios['pacienteId'] || cambios['excluirTurnoId'] || cambios['fechaInicial']) {
      this.cargar();
    }
  }

  ngOnDestroy() { this.pedido?.unsubscribe(); }

  get tituloDia(): string {
    return desdeFechaLocalISO(this.fecha).toLocaleDateString('es-AR', { weekday: 'long', day: 'numeric', month: 'long' });
  }

  get libres(): number {
    return this.disponibilidad?.horarios.filter(h => h.estado === 'Libre').length ?? 0;
  }

  etiquetaDia(iso: string): string {
    return desdeFechaLocalISO(iso).toLocaleDateString('es-AR', { weekday: 'short' }).replace('.', '');
  }

  /** Compara instantes, no textos: "…T12:30:00Z" y "…T12:30:00.000Z" son el mismo horario. */
  mismo(a: string, b: string): boolean {
    return !!a && !!b && new Date(a).getTime() === new Date(b).getTime();
  }

  numeroDia(iso: string): number { return desdeFechaLocalISO(iso).getDate(); }

  descripcion(h: HorarioAgenda): string {
    switch (h.estado) {
      case 'Libre': return this.mismo(h.fechaHora, this.valor) ? 'elegido' : 'libre';
      case 'Ocupado': return 'ocupado: el médico ya tiene un turno';
      case 'Bloqueado': return 'agenda bloqueada por el médico';
      case 'Pasado': return 'ese horario ya pasó';
      case 'PacienteOcupado': return 'el paciente ya tiene otro turno a esa hora';
    }
  }

  elegirDia(iso: string) {
    if (!iso || iso === this.fecha) return;
    this.fecha = iso;
    if (!this.dias.includes(iso)) this.dias = proximosDiasHabiles(desdeFechaLocalISO(iso), 10);
    this.cargar();
  }

  elegirHorario(h: HorarioAgenda) {
    if (h.estado !== 'Libre') return;
    this.valor = h.fechaHora;
    this.valorChange.emit(h.fechaHora);
  }

  private cargar() {
    this.pedido?.unsubscribe();
    if (!this.profesionalId) { this.disponibilidad = null; return; }
    this.cargando = true;
    this.error = '';
    this.pedido = this.turnoService
      .obtenerDisponibilidad(this.profesionalId, this.fecha, this.pacienteId || undefined, this.excluirTurnoId || undefined)
      .subscribe({
        next: d => {
          this.disponibilidad = d;
          this.cargando = false;
          // Si el horario elegido ya no figura como libre (cambió el día, el
          // paciente o alguien lo tomó), se descarta para no reservar a ciegas.
          if (this.valor && !d.horarios.some(h => this.mismo(h.fechaHora, this.valor) && h.estado === 'Libre')
              && fechaLocalISO(new Date(this.valor)) === this.fecha) {
            this.valor = '';
            this.valorChange.emit('');
          }
          this.cdr.detectChanges();
        },
        error: () => {
          this.cargando = false;
          this.error = 'No se pudo consultar la agenda. Probá de nuevo en un momento.';
          this.cdr.detectChanges();
        }
      });
  }
}
