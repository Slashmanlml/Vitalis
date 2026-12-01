import { ChangeDetectionStrategy, Component, EventEmitter, Input, Output } from '@angular/core';
import { CommonModule } from '@angular/common';

/**
 * Paginador de las listas largas (turnos, pacientes, facturas, correos,
 * auditoría). Con meses de actividad, una tabla de mil filas tarda en
 * dibujarse y obliga a scrollear sin fin. Este componente no pagina: solo
 * muestra dónde se está y avisa la página elegida; quien lo usa decide si
 * recorta la lista en el navegador o le pide la página al servidor.
 */
@Component({
  selector: 'app-paginador',
  standalone: true,
  imports: [CommonModule],
  changeDetection: ChangeDetectionStrategy.Eager,
  template: `
    <nav class="paginador" *ngIf="total > 0" aria-label="Paginación">
      <span class="resumen">
        Mostrando <strong>{{ desde }}–{{ hasta }}</strong> de <strong>{{ total | number:'1.0-0':'es-AR' }}</strong>
      </span>
      <div class="controles" *ngIf="paginas > 1">
        <button type="button" class="paso" (click)="ir(pagina - 1)" [disabled]="pagina <= 1" aria-label="Página anterior">‹</button>
        <ng-container *ngFor="let p of numeros">
          <span class="hueco" *ngIf="p === 0">…</span>
          <button *ngIf="p !== 0" type="button" class="numero" [class.actual]="p === pagina"
                  [attr.aria-current]="p === pagina ? 'page' : null" (click)="ir(p)">{{ p }}</button>
        </ng-container>
        <button type="button" class="paso" (click)="ir(pagina + 1)" [disabled]="pagina >= paginas" aria-label="Página siguiente">›</button>
      </div>
    </nav>
  `,
  styles: [`
    .paginador {
      display: flex; align-items: center; justify-content: space-between; gap: 12px;
      flex-wrap: wrap; padding: 12px 16px; border-top: 1px solid var(--border-light);
      color: var(--text-secondary); font-size: 0.85rem;
    }
    .resumen strong { color: var(--text-primary); font-weight: 600; }
    .controles { display: flex; align-items: center; gap: 4px; flex-wrap: wrap; }
    .numero, .paso {
      min-width: 34px; height: 34px; padding: 0 8px; border-radius: var(--radius-sm);
      border: 1px solid var(--border-color); background: var(--bg-card); color: var(--text-primary);
      font: inherit; font-size: 0.85rem; cursor: pointer; transition: var(--transition-fast);
    }
    .paso { font-size: 1.1rem; line-height: 1; }
    .numero:hover:not(.actual), .paso:hover:not(:disabled) { background: var(--bg-secondary); }
    .numero.actual { background: var(--color-primary); border-color: var(--color-primary); color: var(--text-on-color); font-weight: 600; }
    .paso:disabled { opacity: 0.4; cursor: default; }
    .numero:focus-visible, .paso:focus-visible { outline: none; box-shadow: var(--focus-ring); }
    .hueco { padding: 0 4px; color: var(--text-muted); }
  `]
})
export class PaginadorComponent {
  @Input() total = 0;
  @Input() pagina = 1;
  @Input() tamanio = 25;
  @Output() paginaChange = new EventEmitter<number>();

  get paginas(): number { return Math.max(1, Math.ceil(this.total / this.tamanio)); }
  get desde(): number { return this.total === 0 ? 0 : (this.pagina - 1) * this.tamanio + 1; }
  get hasta(): number { return Math.min(this.total, this.pagina * this.tamanio); }

  /** Páginas a mostrar: la primera, la última y dos a cada lado de la actual; 0 es "…". */
  get numeros(): number[] {
    const n = this.paginas, a = this.pagina;
    if (n <= 7) return Array.from({ length: n }, (_, i) => i + 1);
    const set = new Set([1, n, a - 1, a, a + 1].filter(p => p >= 1 && p <= n));
    if (a <= 3) [2, 3, 4].forEach(p => set.add(p));
    if (a >= n - 2) [n - 3, n - 2, n - 1].forEach(p => set.add(p));
    const orden = Array.from(set).sort((x, y) => x - y);
    const res: number[] = [];
    orden.forEach((p, i) => { if (i > 0 && p - orden[i - 1] > 1) res.push(0); res.push(p); });
    return res;
  }

  ir(p: number) {
    if (p < 1 || p > this.paginas || p === this.pagina) return;
    this.paginaChange.emit(p);
  }
}

/** Recorta una lista a la página pedida (paginación en el navegador). */
export function paginar<T>(lista: T[], pagina: number, tamanio: number): T[] {
  const inicio = (pagina - 1) * tamanio;
  return lista.slice(inicio, inicio + tamanio);
}
