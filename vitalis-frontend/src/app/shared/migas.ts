import { ChangeDetectionStrategy, Component, HostListener, Injectable, OnDestroy, signal } from '@angular/core';
import { CommonModule, Location } from '@angular/common';
import { NavigationEnd, NavigationStart, Router, RouterLink } from '@angular/router';
import { Subscription, filter } from 'rxjs';
import { decodeToken, obtenerRolUsuario } from '../utils/jwt.util';

/**
 * Migas de pan del panel (03/12). Cada pantalla sabe en qué sección vive y,
 * si es un detalle, cuál es su pantalla "madre". El último eslabón lo puede
 * completar la propia pantalla con un dato (el nombre del paciente, por ejemplo)
 * llamando a MigasService.detalle.set(...).
 */
@Injectable({ providedIn: 'root' })
export class MigasService {
  /** Texto del último eslabón (por ejemplo, "Ríos, Martina"). */
  readonly detalle = signal<string | null>(null);
}

interface Pantalla {
  titulo: string;
  seccion: 'Atención' | 'Administración' | 'Catálogos y sistema' | 'Mi cuenta';
  /** Pantalla madre para los detalles (ruta bajo /dashboard). */
  madre?: string;
}

/** Ruta (primer segmento bajo /dashboard) → cómo se nombra. */
export const PANTALLAS: Record<string, Pantalla> = {
  'pacientes': { titulo: 'Pacientes', seccion: 'Atención' },
  'pacientes/:id': { titulo: 'Ficha del paciente', seccion: 'Atención', madre: 'pacientes' },
  'turnos': { titulo: 'Turnos y agenda', seccion: 'Atención' },
  'sala-espera': { titulo: 'Sala de espera', seccion: 'Atención' },
  'atencion/:id': { titulo: 'Atención en curso', seccion: 'Atención', madre: 'sala-espera' },
  'historia-clinica': { titulo: 'Historia clínica', seccion: 'Atención' },
  'prescripciones': { titulo: 'Recetas', seccion: 'Atención' },
  'bloqueos': { titulo: 'Bloquear agenda', seccion: 'Atención' },
  'facturacion': { titulo: 'Facturación', seccion: 'Administración' },
  'liquidaciones': { titulo: 'Liquidaciones', seccion: 'Administración' },
  'prestaciones': { titulo: 'Prestaciones', seccion: 'Administración' },
  'reportes': { titulo: 'Reportes', seccion: 'Administración' },
  'profesionales': { titulo: 'Médicos', seccion: 'Catálogos y sistema' },
  'medicamentos': { titulo: 'Medicamentos', seccion: 'Catálogos y sistema' },
  'obras-sociales': { titulo: 'Obras sociales', seccion: 'Catálogos y sistema' },
  'especialidades': { titulo: 'Especialidades', seccion: 'Catálogos y sistema' },
  'usuarios': { titulo: 'Usuarios', seccion: 'Catálogos y sistema' },
  'auditorias': { titulo: 'Trazabilidad y seguridad', seccion: 'Catálogos y sistema' },
  'notificaciones': { titulo: 'Notificaciones', seccion: 'Catálogos y sistema' },
  'perfil': { titulo: 'Mi perfil', seccion: 'Mi cuenta' }
};

/** "/dashboard/pacientes/17?x=1" → clave de PANTALLAS ("pacientes/:id"). */
export function claveDePantalla(url: string): string | null {
  const ruta = url.split('?')[0].split('#')[0].replace(/^\/dashboard\/?/, '');
  if (!ruta) return null;
  const partes = ruta.split('/').filter(Boolean);
  const clave = partes.length > 1 ? `${partes[0]}/:id` : partes[0];
  return PANTALLAS[clave] ? clave : (PANTALLAS[partes[0]] ? partes[0] : null);
}

@Component({
  selector: 'app-migas',
  standalone: true,
  imports: [CommonModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.Eager,
  template: `
    <div class="migas-barra" *ngIf="pantalla">
      <button type="button" class="migas-volver" (click)="volver()" [attr.aria-label]="'Volver a ' + destinoVolver.titulo">
        <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><polyline points="15 18 9 12 15 6"/></svg>
        Volver
      </button>
      <nav aria-label="Migas de pan">
        <ol>
          <li><a routerLink="/dashboard">Inicio</a></li>
          <li><span class="migas-seccion">{{ pantalla.seccion }}</span></li>
          <li *ngIf="madre"><a [routerLink]="'/dashboard/' + pantalla.madre">{{ madre.titulo }}</a></li>
          <li *ngIf="!detalle()"><span aria-current="page">{{ titulo }}</span></li>
          <ng-container *ngIf="detalle() as d">
            <li *ngIf="!esDetalle"><a [routerLink]="'/dashboard/' + rutaPropia">{{ titulo }}</a></li>
            <li *ngIf="esDetalle"><span>{{ titulo }}</span></li>
            <li><span aria-current="page">{{ d }}</span></li>
          </ng-container>
        </ol>
      </nav>
    </div>
  `,
  styles: [`
    .migas-barra { display: flex; align-items: center; gap: 14px; padding: 18px 48px 0; max-width: 1440px; }
    .migas-volver {
      display: inline-flex; align-items: center; gap: 4px; height: 32px; padding: 0 10px 0 6px;
      border: 1px solid var(--border-color); border-radius: 8px; background: var(--bg-card);
      color: var(--text-secondary); font: inherit; font-size: 0.8125rem; font-weight: 550; cursor: pointer;
    }
    .migas-volver:hover { color: var(--color-primary); border-color: var(--color-primary); }
    nav ol { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; margin: 0; padding: 0; list-style: none; font-size: 0.8125rem; }
    nav li { display: inline-flex; align-items: center; gap: 6px; color: var(--text-muted); }
    nav li + li::before { content: '›'; color: var(--text-muted); }
    nav a { color: var(--text-secondary); text-decoration: none; }
    nav a:hover { color: var(--color-primary); text-decoration: underline; }
    .migas-seccion { color: var(--text-muted); }
    [aria-current="page"] { color: var(--text-primary); font-weight: 600; }
    @media (max-width: 760px) { .migas-barra { padding: 12px 16px 0; } .migas-seccion { display: none; } }
  `]
})
export class MigasComponent implements OnDestroy {
  clave: string | null = null;
  pantalla: Pantalla | null = null;
  madre: Pantalla | null = null;
  rutaPropia = '';
  readonly detalle;
  private sub: Subscription;
  private navegaciones = 0;
  private rol = '';

  constructor(private router: Router, private location: Location, migas: MigasService) {
    this.detalle = migas.detalle;
    const claims = decodeToken(localStorage.getItem('token') ?? '');
    this.rol = claims ? obtenerRolUsuario(claims) : '';
    this.actualizar(router.url);
    this.sub = router.events.pipe(filter(e => e instanceof NavigationStart || e instanceof NavigationEnd)).subscribe(e => {
      if (e instanceof NavigationStart) migas.detalle.set(null);
      else { this.navegaciones++; this.actualizar((e as NavigationEnd).urlAfterRedirects); }
    });
  }

  /** El título de la sala cambia para la médica: ella ve a SUS pacientes del día. */
  get titulo(): string {
    if (this.clave === 'sala-espera' && this.rol === 'Medico') return 'Mis pacientes de hoy';
    if (this.clave === 'turnos' && this.rol === 'Medico') return 'Mi agenda';
    return this.pantalla?.titulo ?? '';
  }

  /** Pantallas con id en la ruta (ficha, atención): no tienen una dirección propia sin el id. */
  get esDetalle(): boolean { return !!this.clave?.includes('/:id'); }

  get destinoVolver(): { titulo: string; ruta: string } {
    if (this.detalle() && this.pantalla && !this.esDetalle) return { titulo: this.titulo, ruta: '/dashboard/' + this.rutaPropia };
    if (this.madre && this.pantalla?.madre) return { titulo: this.madre.titulo, ruta: '/dashboard/' + this.pantalla.madre };
    return { titulo: 'Inicio', ruta: '/dashboard' };
  }

  private actualizar(url: string) {
    this.clave = claveDePantalla(url);
    this.pantalla = this.clave ? PANTALLAS[this.clave] : null;
    this.madre = this.pantalla?.madre ? PANTALLAS[this.pantalla.madre] : null;
    this.rutaPropia = (this.clave ?? '').split('/')[0];
  }

  /** Volver a la pantalla anterior si se llegó navegando; si se entró por un enlace directo, a la "madre". */
  volver() {
    if (this.navegaciones > 1 && !this.detalle()) this.location.back();
    else this.router.navigateByUrl(this.destinoVolver.ruta);
  }

  /**
   * Teclado en todo el panel (06/12, pedido de José):
   * - Esc cierra el modal abierto; si el foco está en un campo, primero lo
   *   suelta; y si no hay nada abierto, vuelve como el botón "Volver".
   * - Enter dentro de un modal confirma con su botón principal (no en textos
   *   largos, donde Enter baja de renglón).
   * Lo que ya manejó un componente (la lista del buscador, por ejemplo) llega
   * con defaultPrevented y no se toca.
   */
  @HostListener('document:keydown', ['$event'])
  alTeclado(e: KeyboardEvent) {
    if (e.defaultPrevented || e.isComposing || e.altKey || e.ctrlKey || e.metaKey) return;
    if (e.key === 'Escape') this.alEscape(e);
    else if (e.key === 'Enter' && !e.shiftKey) this.alEnter(e);
  }

  private alEscape(e: KeyboardEvent) {
    const modales = document.querySelectorAll<HTMLElement>('.modal-overlay');
    const modal = modales[modales.length - 1];
    if (modal) {
      e.preventDefault();
      modal.click();
      return;
    }
    const activo = document.activeElement as HTMLElement | null;
    if (activo && activo.matches('input, textarea, select, [contenteditable="true"]')) {
      e.preventDefault();
      activo.blur();
      return;
    }
    // En la atención en curso, Esc no saca a la médica de un formulario a medio escribir.
    if (!this.pantalla || this.clave === 'inicio' || this.clave?.startsWith('atencion')) return;
    e.preventDefault();
    this.volver();
  }

  private alEnter(e: KeyboardEvent) {
    const campo = e.target as HTMLElement | null;
    if (!campo || !campo.matches('input, select') || campo.matches('input[type="checkbox"], input[type="radio"], input[type="file"]')) return;
    const modal = campo.closest('.modal-overlay');
    if (!modal) return;
    const confirmar = modal.querySelector<HTMLButtonElement>('.modal-footer .btn-primary, .modal-footer .btn-danger');
    if (!confirmar) return;
    e.preventDefault();
    if (!confirmar.disabled) confirmar.click();
  }

  ngOnDestroy() { this.sub.unsubscribe(); }
}
