import { ChangeDetectionStrategy, Component, ElementRef, EventEmitter, Input, Output, ViewChild } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Paciente } from '../models/paciente.model';
import { filtrarPersonas, formatearDni } from '../utils/busqueda';

let secuencia = 0;

/**
 * Buscador de pacientes para los formularios (turnos, recetas, historia clínica).
 *
 * Reemplaza al <select> con todos los pacientes: con más de cien nombres había
 * que bajar con la ruedita hasta encontrar a alguien. Acá se escribe parte del
 * nombre, del apellido o del DNI (sin importar tildes ni puntos) y se elige con
 * el mouse o con el teclado. Sigue el patrón "combobox" de WAI-ARIA para que
 * también funcione con lector de pantalla.
 *
 * Una vez elegido, muestra la ficha corta del paciente (DNI, edad, cobertura):
 * quien carga ve a quién le está dando el turno antes de confirmarlo.
 */
@Component({
  selector: 'app-buscador-paciente',
  standalone: true,
  imports: [CommonModule],
  changeDetection: ChangeDetectionStrategy.Eager,
  template: `
    <div class="buscador" *ngIf="!seleccionado; else ficha">
      <div class="campo" [class.invalido]="invalido">
        <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><circle cx="11" cy="11" r="8"/><line x1="21" y1="21" x2="16.65" y2="16.65"/></svg>
        <input #entrada type="text" role="combobox" autocomplete="off" spellcheck="false"
               [id]="idCampo" [attr.aria-expanded]="abierto" [attr.aria-controls]="idLista"
               aria-autocomplete="list" [attr.aria-activedescendant]="activo >= 0 ? idOpcion(activo) : null"
               [attr.aria-invalid]="invalido || null"
               placeholder="Nombre, apellido o DNI"
               [value]="termino" (input)="escribir($any($event.target).value)"
               (keydown)="teclado($event)" (focus)="abierto = termino.length > 0" (blur)="alSalir()" />
      </div>
      <ul class="resultados" *ngIf="abierto" [id]="idLista" role="listbox" aria-label="Pacientes encontrados">
        <li *ngFor="let p of resultados; let i = index" [id]="idOpcion(i)" role="option"
            [attr.aria-selected]="i === activo" [class.activo]="i === activo"
            (mousedown)="$event.preventDefault()" (click)="elegir(p)" (mouseenter)="activo = i">
          <span class="nombre">{{ p.apellido }}, {{ p.nombre }}</span>
          <span class="meta">DNI {{ dni(p) }}</span>
          <span class="cobertura">{{ p.obraSocialNombre || 'Sin cobertura' }}</span>
        </li>
        <li class="vacio" *ngIf="resultados.length === 0" role="presentation">
          No hay pacientes que coincidan con "{{ termino }}".
        </li>
      </ul>
      <p class="ayuda" *ngIf="!abierto">Escribí al menos una parte del nombre, del apellido o del DNI. Flechas para moverte y Enter para elegir.</p>
    </div>

    <ng-template #ficha>
      <div class="ficha" *ngIf="seleccionado as p">
        <div class="iniciales" aria-hidden="true">{{ iniciales(p) }}</div>
        <div class="datos">
          <span class="nombre">{{ p.nombre }} {{ p.apellido }}</span>
          <span class="meta">DNI {{ dni(p) }} · {{ edad(p) }} años · {{ p.obraSocialNombre || 'Sin cobertura' }}<ng-container *ngIf="p.numeroAfiliado"> ({{ p.numeroAfiliado }})</ng-container></span>
        </div>
        <button type="button" class="cambiar" *ngIf="!bloqueado" (click)="cambiar()">Cambiar</button>
      </div>
    </ng-template>
  `,
  styles: [`
    :host { display: block; position: relative; }
    .campo {
      display: flex; align-items: center; gap: 8px; padding: 0 0.8rem; min-height: 42px; box-sizing: border-box;
      border: 1px solid var(--border-color); border-radius: var(--radius-sm); background: var(--bg-card);
      color: var(--text-muted); transition: var(--transition-fast);
    }
    .campo:focus-within { border-color: var(--color-primary); box-shadow: var(--focus-ring); color: var(--color-primary); }
    .campo.invalido { border-color: var(--color-danger); }
    .campo input { flex: 1; border: none; outline: none; background: transparent; padding: 0.6rem 0; font: inherit; color: var(--text-primary); min-width: 0; }
    .resultados {
      position: absolute; z-index: 20; left: 0; right: 0; margin: 4px 0 0; padding: 4px; list-style: none;
      background: var(--bg-card); border: 1px solid var(--border-color); border-radius: var(--radius-md);
      box-shadow: var(--shadow-lg); max-height: 300px; overflow-y: auto;
    }
    .resultados li {
      display: grid; grid-template-columns: 1fr auto; grid-template-areas: "nombre cobertura" "meta cobertura";
      gap: 0 12px; padding: 8px 10px; border-radius: var(--radius-sm); cursor: pointer;
    }
    .resultados li.activo { background: var(--color-primary-bg); }
    .resultados .nombre { grid-area: nombre; font-weight: 600; color: var(--text-primary); }
    .resultados .meta { grid-area: meta; font-size: 0.8rem; color: var(--text-secondary); }
    .resultados .cobertura { grid-area: cobertura; align-self: center; font-size: 0.8rem; color: var(--text-secondary); }
    .resultados li.vacio { display: block; cursor: default; color: var(--text-secondary); font-size: 0.875rem; }
    .ayuda { margin: 6px 0 0; font-size: 0.78rem; color: var(--text-muted); }
    .ficha {
      display: flex; align-items: center; gap: 12px; padding: 10px 12px;
      border: 1px solid var(--border-color); border-radius: var(--radius-md); background: var(--bg-secondary);
    }
    .iniciales {
      width: 38px; height: 38px; flex-shrink: 0; border-radius: 50%; display: grid; place-items: center;
      background: var(--color-primary-bg); color: var(--color-primary); font-weight: 700; font-size: 0.85rem;
    }
    .datos { flex: 1; display: flex; flex-direction: column; min-width: 0; }
    .datos .nombre { font-weight: 600; color: var(--text-primary); }
    .datos .meta { font-size: 0.82rem; color: var(--text-secondary); }
    .cambiar {
      border: 1px solid var(--border-color); background: var(--bg-card); color: var(--text-primary);
      border-radius: var(--radius-sm); padding: 0.35rem 0.75rem; font: inherit; font-size: 0.82rem; cursor: pointer;
    }
    .cambiar:hover { background: var(--bg-primary); }
    .cambiar:focus-visible { outline: none; box-shadow: var(--focus-ring); }
  `]
})
export class BuscadorPacienteComponent {
  @Input() pacientes: Paciente[] = [];
  /** Id del paciente elegido (0 o null = ninguno). */
  @Input() set pacienteId(id: number | null | undefined) { this._pacienteId = id ?? 0; }
  /** Con true muestra la ficha sin el botón "Cambiar" (al reprogramar). */
  @Input() bloqueado = false;
  @Input() invalido = false;
  /** Id del <input>, para asociarle un <label for>. */
  @Input() idCampo = `buscador-paciente-${++secuencia}`;
  @Output() pacienteElegido = new EventEmitter<Paciente | null>();

  @ViewChild('entrada') entrada?: ElementRef<HTMLInputElement>;

  termino = '';
  resultados: Paciente[] = [];
  abierto = false;
  activo = -1;
  get idLista(): string { return `${this.idCampo}-lista`; }
  private _pacienteId = 0;

  get seleccionado(): Paciente | undefined {
    return this._pacienteId ? this.pacientes.find(p => p.id === this._pacienteId) : undefined;
  }

  idOpcion(i: number): string { return `${this.idLista}-${i}`; }
  dni(p: Paciente): string { return formatearDni(p.dni); }
  iniciales(p: Paciente): string { return `${p.nombre?.[0] ?? ''}${p.apellido?.[0] ?? ''}`.toUpperCase(); }

  edad(p: Paciente): number {
    const nac = new Date(p.fechaNacimiento);
    const hoy = new Date();
    let e = hoy.getFullYear() - nac.getFullYear();
    if (hoy.getMonth() < nac.getMonth() || (hoy.getMonth() === nac.getMonth() && hoy.getDate() < nac.getDate())) e--;
    return e;
  }

  escribir(valor: string) {
    this.termino = valor;
    this.resultados = filtrarPersonas(this.pacientes.filter(p => p.activo !== false), valor);
    this.abierto = valor.trim().length > 0;
    this.activo = this.resultados.length ? 0 : -1;
  }

  teclado(e: KeyboardEvent) {
    if (e.key === 'ArrowDown' && this.resultados.length) {
      e.preventDefault();
      this.abierto = true;
      this.activo = (this.activo + 1) % this.resultados.length;
      this.asegurarVisible();
    } else if (e.key === 'ArrowUp' && this.resultados.length) {
      e.preventDefault();
      this.activo = (this.activo - 1 + this.resultados.length) % this.resultados.length;
      this.asegurarVisible();
    } else if (e.key === 'Enter') {
      if (this.abierto && this.activo >= 0) {
        e.preventDefault();
        this.elegir(this.resultados[this.activo]);
      }
    } else if (e.key === 'Escape') {
      // Si la lista estaba abierta, Esc solo la cierra (no cierra el modal ni sale de la pantalla).
      if (this.abierto) e.preventDefault();
      this.abierto = false;
    }
  }

  elegir(p: Paciente) {
    this._pacienteId = p.id;
    this.termino = '';
    this.resultados = [];
    this.abierto = false;
    this.pacienteElegido.emit(p);
  }

  cambiar() {
    this._pacienteId = 0;
    this.pacienteElegido.emit(null);
    setTimeout(() => this.entrada?.nativeElement.focus());
  }

  alSalir() {
    // Se cierra después del click: el mousedown de la opción evita el blur.
    this.abierto = false;
  }

  private asegurarVisible() {
    setTimeout(() => document.getElementById(this.idOpcion(this.activo))?.scrollIntoView({ block: 'nearest' }));
  }
}
