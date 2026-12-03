import { MigasService } from '../shared/migas';
import { ChangeDetectionStrategy, ChangeDetectorRef, Component, OnDestroy, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterModule } from '@angular/router';
import { forkJoin, Subject, takeUntil } from 'rxjs';
import { PrescripcionService } from '../services/prescripcion.service';
import { PacienteService } from '../services/paciente.service';
import { ConsultaMedicaService } from '../services/consulta-medica.service';
import { ProfesionalService } from '../services/profesional.service';
import { PrintService } from '../services/print.service';
import { Prescripcion } from '../models/prescripcion.model';
import { Paciente } from '../models/paciente.model';
import { ConsultaMedica } from '../models/consulta.model';
import { Profesional } from '../models/profesional.model';
import { BuscadorPacienteComponent } from '../shared/buscador-paciente';
import { formatearDni } from '../utils/busqueda';
import { numeroEnLetras } from '../utils/numero-en-letras';
import { decodeToken, obtenerEmailUsuario } from '../utils/jwt.util';

/**
 * Recetas de un paciente: se consultan y se imprimen.
 *
 * Hallazgos H-11, H-13, H-14 y H-39 (02/12/2026):
 * - El documento se titulaba "RECETA MÉDICA OFICIAL", con "Dr/a." genérico y
 *   sin matrícula, DNI, cobertura ni diagnóstico. Ahora sigue los bloques de la
 *   receta electrónica (Ley 27.553, Dec. 98/2023, Res. 2214/2025) y declara lo
 *   que le falta para ser válida: Vitalis no está inscripto en ReNaPDiS.
 * - Las tarjetas mostraban un solo medicamento; ahora cada receta se lista
 *   completa, con quién la emitió.
 * - "Nueva receta" dejaba elegir un "profesional emisor" que el servidor
 *   ignoraba y colgar la receta de consultas ajenas. Las recetas se emiten en
 *   la atención en curso, junto con la consulta.
 */
@Component({
  selector: 'app-prescripciones',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule, BuscadorPacienteComponent],
  changeDetection: ChangeDetectionStrategy.Eager,
  templateUrl: './prescripciones.html',
  styleUrls: ['./prescripciones.css']
})
export class PrescripcionesComponent implements OnInit, OnDestroy {
  pacientes: Paciente[] = [];
  profesionales: Profesional[] = [];
  paciente: Paciente | null = null;
  recetas: Prescripcion[] = [];
  /** Sin paciente elegido, la pantalla muestra las últimas recetas que emitió la médica. */
  recientes: Prescripcion[] = [];
  cargandoRecientes = true;
  consultas: ConsultaMedica[] = [];
  cargando = false;
  soloMias = false;

  seleccionada: Prescripcion | null = null;
  private miProfesionalId: number | null = null;
  private destroy$ = new Subject<void>();

  constructor(
    private prescripcionService: PrescripcionService,
    private pacienteService: PacienteService,
    private consultaService: ConsultaMedicaService,
    private profesionalService: ProfesionalService,
    private printService: PrintService,
    private route: ActivatedRoute,
    private router: Router,
    private cdr: ChangeDetectorRef,
    private migas: MigasService
  ) {}

  ngOnInit() {
    this.prescripcionService.obtenerMisRecientes().pipe(takeUntil(this.destroy$)).subscribe({
      next: r => { this.recientes = r; this.cargandoRecientes = false; this.cdr.detectChanges(); },
      error: err => { this.cargandoRecientes = false; console.error('No se pudieron cargar las recetas recientes', err); }
    });
    forkJoin({ pacientes: this.pacienteService.obtenerTodos(), profesionales: this.profesionalService.obtenerTodos() })
      .pipe(takeUntil(this.destroy$))
      .subscribe({
        next: ({ pacientes, profesionales }) => {
          this.pacientes = pacientes;
          this.profesionales = profesionales;
          const claims = decodeToken(localStorage.getItem('token') ?? '');
          const email = claims ? obtenerEmailUsuario(claims).toLowerCase() : '';
          this.miProfesionalId = profesionales.find(p => (p.email ?? '').toLowerCase() === email)?.id ?? null;
          this.route.queryParams.pipe(takeUntil(this.destroy$)).subscribe(q => {
            const id = Number(q['pacienteId']);
            const receta = Number(q['receta']) || 0;
            if (id && id !== this.paciente?.id) this.abrir(id, receta);
            else if (receta && this.recetas.length) this.verDetalle(this.recetas.find(r => r.id === receta) ?? null);
          });
          this.cdr.detectChanges();
        },
        error: err => console.error('No se pudo cargar la lista de pacientes', err)
      });
  }

  ngOnDestroy() { this.destroy$.next(); this.destroy$.complete(); }

  /** Abre la receta dentro de la ficha de recetas de su paciente (con su encabezado completo). */
  abrirReciente(r: Prescripcion) {
    this.router.navigate([], { relativeTo: this.route, queryParams: { pacienteId: r.pacienteId, receta: r.id } });
  }

  medicamentos(r: Prescripcion): string {
    return r.detalles.map(d => d.medicamentoNombre).join(', ');
  }

  elegirPaciente(p: Paciente | null) {
    this.router.navigate([], { relativeTo: this.route, queryParams: { pacienteId: p?.id ?? null } });
    if (!p) { this.paciente = null; this.recetas = []; }
  }

  private abrir(pacienteId: number, recetaId = 0) {
    this.cargando = true;
    forkJoin({
      paciente: this.pacienteService.obtenerPorId(pacienteId),
      recetas: this.prescripcionService.obtenerPorPaciente(pacienteId),
      consultas: this.consultaService.obtenerPorPaciente(pacienteId)
    }).pipe(takeUntil(this.destroy$)).subscribe({
      next: d => {
        this.paciente = d.paciente;
        this.migas.detalle.set(`${d.paciente.apellido}, ${d.paciente.nombre}`);
        this.recetas = [...d.recetas].sort((a, b) => +new Date(b.fecha) - +new Date(a.fecha));
        this.consultas = d.consultas;
        this.cargando = false;
        if (recetaId) this.verDetalle(this.recetas.find(r => r.id === recetaId) ?? null);
        this.cdr.detectChanges();
      },
      error: err => {
        console.error('No se pudieron cargar las recetas', err);
        this.cargando = false;
        this.cdr.detectChanges();
      }
    });
  }

  // ---- datos para mostrar --------------------------------------------------

  get recetasVisibles(): Prescripcion[] {
    return this.soloMias && this.miProfesionalId ? this.recetas.filter(r => r.profesionalId === this.miProfesionalId) : this.recetas;
  }

  esMia(r: Prescripcion): boolean { return r.profesionalId === this.miProfesionalId; }
  profesional(id: number): Profesional | undefined { return this.profesionales.find(p => p.id === id); }
  consulta(r: Prescripcion): ConsultaMedica | undefined { return this.consultas.find(c => c.id === r.consultaMedicaId); }
  dni(p: Paciente | null): string { return formatearDni(p?.dni); }
  enLetras(n?: number | null): string { return n ? numeroEnLetras(n) : ''; }

  edad(p: Paciente): number {
    const nac = new Date(p.fechaNacimiento), hoy = new Date();
    let e = hoy.getFullYear() - nac.getFullYear();
    if (hoy.getMonth() < nac.getMonth() || (hoy.getMonth() === nac.getMonth() && hoy.getDate() < nac.getDate())) e--;
    return e;
  }

  // ---- detalle e impresión ---------------------------------------------------

  verDetalle(r: Prescripcion | null) {
    this.seleccionada = r;
    this.cdr.detectChanges();
  }

  cerrar() {
    this.seleccionada = null;
    this.router.navigate([], { relativeTo: this.route, queryParams: { receta: null }, queryParamsHandling: 'merge' });
  }

  /** La hoja que se imprime es la misma que se ve en el detalle. */
  imprimir(r: Prescripcion) {
    this.verDetalle(r);
    setTimeout(() => this.printService.imprimir('receta-documento', `Receta N.º ${r.id} · ${r.pacienteNombre}`, true), 100);
  }
}
