import { MigasService } from '../shared/migas';
import { ArchivosService } from '../services/archivos.service';
import { Component, OnInit, OnDestroy, ChangeDetectorRef, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterModule } from '@angular/router';
import { Subject, takeUntil, forkJoin } from 'rxjs';
import { ConsultaMedicaService } from '../services/consulta-medica.service';
import { PacienteService } from '../services/paciente.service';
import { TurnoService } from '../services/turno.service';
import { PrescripcionService } from '../services/prescripcion.service';
import { ProfesionalService } from '../services/profesional.service';
import { Paciente } from '../models/paciente.model';
import { Turno } from '../models/turno.model';
import { Profesional } from '../models/profesional.model';
import { Prescripcion } from '../models/prescripcion.model';
import { ConsultaMedica, Antecedente, CrearAntecedente, Alergia, CrearAlergia } from '../models/consulta.model';
import { PrintService } from '../services/print.service';
import { ToastService } from '../services/toast.service';
import { BuscadorPacienteComponent } from '../shared/buscador-paciente';
import { esDelDiaLocal } from '../utils/fechas';
import { formatearDni, normalizar } from '../utils/busqueda';
import { nivelSeveridad } from '../utils/alergias';
import { decodeToken, obtenerNombreUsuario } from '../utils/jwt.util';

/**
 * Historia clínica de un paciente: se consulta y se imprime.
 *
 * Hallazgos H-15 a H-19 (02/12/2026): era una pantalla de carga ("Nueva
 * consulta" eligiendo un turno a mano), sin cabecera del paciente, con cada
 * consulta ocupando media pantalla y una impresión que copiaba la pantalla con
 * botones incluidos. Ahora la consulta se registra en la atención en curso y
 * acá se lee: cabecera con alertas, línea de tiempo compacta que se despliega
 * (con la receta de cada consulta) y un documento impreso foliado.
 *
 * Lo asentado no se edita desde acá (Ley 26.529, art. 13). Sí se agregan
 * alergias y antecedentes, que son datos que se suman. Cada apertura de la
 * historia queda registrada en la auditoría (lo hace el servidor).
 */
@Component({
  changeDetection: ChangeDetectionStrategy.Eager,
  selector: 'app-historia-clinica',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule, BuscadorPacienteComponent],
  templateUrl: './historia-clinica.html',
  styleUrls: ['./historia-clinica.css']
})
export class HistoriaClinicaComponent implements OnInit, OnDestroy {
  pacientes: Paciente[] = [];
  profesionales: Profesional[] = [];
  turnosDeHoy: Turno[] = [];

  paciente: Paciente | null = null;
  consultas: ConsultaMedica[] = [];
  recetas: Prescripcion[] = [];
  antecedentes: Antecedente[] = [];
  alergias: Alergia[] = [];
  cargandoHistoria = false;
  /** Con un paciente abierto, el buscador se esconde hasta que se pide "Cambiar paciente". */
  cambiandoPaciente = false;
  /** Quién abrió esta historia (Ley 26.529 art. 13 · Ley 27.706). */
  accesos: { usuario: string; fecha: string; que?: string[] }[] = [];
  verTodosLosAccesos = false;

  /** Consultas desplegadas en la línea de tiempo. */
  abiertas = new Set<number>();
  filtro = '';

  showAntecedenteModal = false;
  showAlergiaModal = false;
  antecedenteForm: CrearAntecedente = { pacienteId: 0, tipo: '', descripcion: '' };
  alergiaForm: CrearAlergia = { pacienteId: 0, sustancia: '', reaccion: '', severidad: '' };
  intentoGuardar = false;

  readonly emitidoPor: string;
  readonly ahora = new Date();
  private destroy$ = new Subject<void>();

  constructor(
    public archivos: ArchivosService,
    private consultaService: ConsultaMedicaService,
    private pacienteService: PacienteService,
    private turnoService: TurnoService,
    private prescripcionService: PrescripcionService,
    private profesionalService: ProfesionalService,
    private route: ActivatedRoute,
    private router: Router,
    private printService: PrintService,
    private toastService: ToastService,
    private cdr: ChangeDetectorRef,
    private migas: MigasService
  ) {
    const claims = decodeToken(localStorage.getItem('token') ?? '');
    this.emitidoPor = claims ? obtenerNombreUsuario(claims) : '';
  }

  ngOnInit() {
    forkJoin({
      pacientes: this.pacienteService.obtenerTodos(),
      turnos: this.turnoService.obtenerDeHoy(),
      profesionales: this.profesionalService.obtenerTodos()
    }).pipe(takeUntil(this.destroy$)).subscribe({
      next: ({ pacientes, turnos, profesionales }) => {
        this.pacientes = pacientes;
        this.profesionales = profesionales;
        this.turnosDeHoy = turnos
          .filter(t => esDelDiaLocal(t.fechaHora) && t.estado !== 'Cancelado')
          .sort((a, b) => +new Date(a.fechaHora) - +new Date(b.fechaHora));
        this.route.queryParams.pipe(takeUntil(this.destroy$)).subscribe(params => {
          const id = Number(params['pacienteId']);
          if (id && id !== this.paciente?.id) this.abrir(id);
        });
        this.cdr.detectChanges();
      },
      error: err => console.error('No se pudo cargar la lista de pacientes', err)
    });
  }

  ngOnDestroy() {
    this.destroy$.next();
    this.destroy$.complete();
  }

  /** Cambia la URL: la historia abierta se puede compartir o recargar. */
  /** La médica puede abrir la historia de cualquier paciente, no solo los de hoy. */
  buscarOtroPaciente() {
    this.cambiandoPaciente = true;
    this.cdr.detectChanges();
    setTimeout(() => (document.getElementById('hc-paciente') as HTMLInputElement | null)?.focus());
    window.scrollTo({ top: 0, behavior: 'smooth' });
  }

  elegirPaciente(p: Paciente | null) {
    this.cambiandoPaciente = false;
    this.migas.detalle.set(null);
    this.router.navigate([], { relativeTo: this.route, queryParams: { pacienteId: p?.id ?? null } });
    if (!p) { this.paciente = null; this.cdr.detectChanges(); }
  }

  private abrir(pacienteId: number) {
    this.cargandoHistoria = true;
    this.abiertas.clear();
    this.filtro = '';
    forkJoin({
      paciente: this.pacienteService.obtenerPorId(pacienteId),
      consultas: this.consultaService.obtenerPorPaciente(pacienteId),
      recetas: this.prescripcionService.obtenerPorPaciente(pacienteId),
      antecedentes: this.consultaService.obtenerAntecedentes(pacienteId),
      alergias: this.consultaService.obtenerAlergias(pacienteId)
    }).pipe(takeUntil(this.destroy$)).subscribe({
      next: d => {
        this.paciente = d.paciente;
        this.consultas = [...d.consultas].sort((a, b) => +new Date(b.fecha) - +new Date(a.fecha));
        this.recetas = d.recetas;
        this.antecedentes = d.antecedentes;
        this.alergias = d.alergias.filter(a => a.activa !== false)
          .sort((a, b) => nivelSeveridad(b.severidad) - nivelSeveridad(a.severidad));
        if (this.consultas.length) this.abiertas.add(this.consultas[0].id);
        this.cargandoHistoria = false;
        this.migas.detalle.set(`${d.paciente.apellido}, ${d.paciente.nombre}`);
        // Después de abrirla: así la apertura recién registrada ya figura.
        this.consultaService.obtenerAccesos(pacienteId).pipe(takeUntil(this.destroy$)).subscribe({
          next: a => { this.accesos = a; this.cdr.detectChanges(); },
          error: err => console.error('No se pudieron leer los accesos a la historia', err)
        });
        this.cdr.detectChanges();
      },
      error: err => {
        console.error('No se pudo abrir la historia clínica', err);
        this.cargandoHistoria = false;
        this.cdr.detectChanges();
      }
    });
  }

  // ---- datos derivados ---------------------------------------------------

  get edad(): number | null {
    if (!this.paciente) return null;
    const nac = new Date(this.paciente.fechaNacimiento);
    const hoy = new Date();
    let e = hoy.getFullYear() - nac.getFullYear();
    if (hoy.getMonth() < nac.getMonth() || (hoy.getMonth() === nac.getMonth() && hoy.getDate() < nac.getDate())) e--;
    return e;
  }

  get dni(): string { return formatearDni(this.paciente?.dni); }

  nivel(a: Alergia): 0 | 1 | 2 { return nivelSeveridad(a.severidad); }

  profesional(id: number): Profesional | undefined { return this.profesionales.find(p => p.id === id); }

  recetasDe(c: ConsultaMedica): Prescripcion[] { return this.recetas.filter(r => r.consultaMedicaId === c.id); }

  get consultasFiltradas(): ConsultaMedica[] {
    const f = normalizar(this.filtro);
    if (!f) return this.consultas;
    return this.consultas.filter(c => normalizar(
      [c.motivoConsulta, c.diagnostico, c.evolucion, c.indicaciones, c.profesionalNombre].join(' ')).includes(f));
  }

  /** Para el documento: orden cronológico (de la primera a la última) y foliado. */
  get consultasCronologicas(): ConsultaMedica[] {
    return [...this.consultas].sort((a, b) => +new Date(a.fecha) - +new Date(b.fecha));
  }

  get antecedentesPorTipo(): { tipo: string; items: Antecedente[] }[] {
    const grupos = new Map<string, Antecedente[]>();
    for (const a of this.antecedentes) grupos.set(a.tipo, [...(grupos.get(a.tipo) ?? []), a]);
    return [...grupos.entries()].map(([tipo, items]) => ({ tipo, items }));
  }

  get medicacionReciente(): { nombre: string; detalle: string; fecha: string }[] {
    const limite = Date.now() - 90 * 24 * 3600 * 1000;
    const vistos = new Set<string>();
    const lista: { nombre: string; detalle: string; fecha: string }[] = [];
    for (const r of [...this.recetas].sort((a, b) => +new Date(b.fecha) - +new Date(a.fecha))) {
      if (+new Date(r.fecha) < limite) break;
      for (const d of r.detalles) {
        if (vistos.has(d.medicamentoNombre)) continue;
        vistos.add(d.medicamentoNombre);
        lista.push({ nombre: d.medicamentoNombre, detalle: `${d.dosis}, ${d.frecuencia}`, fecha: r.fecha });
      }
    }
    return lista;
  }

  alternar(c: ConsultaMedica) {
    if (this.abiertas.has(c.id)) this.abiertas.delete(c.id); else this.abiertas.add(c.id);
  }

  desplegarTodo(abrir: boolean) {
    this.abiertas = new Set(abrir ? this.consultasFiltradas.map(c => c.id) : []);
  }

  // ---- alergias y antecedentes (se agregan, no se editan) --------------------

  abrirNuevoAntecedente() {
    this.antecedenteForm = { pacienteId: this.paciente!.id, tipo: 'Crónico', descripcion: '' };
    this.intentoGuardar = false;
    this.showAntecedenteModal = true;
  }

  guardarAntecedente() {
    this.intentoGuardar = true;
    if (!this.antecedenteForm.descripcion.trim() || !this.paciente) return;
    this.consultaService.crearAntecedente({ ...this.antecedenteForm, descripcion: this.antecedenteForm.descripcion.trim(), pacienteId: this.paciente.id }).subscribe({
      next: a => {
        this.antecedentes = [a, ...this.antecedentes];
        this.toastService.success('Antecedente registrado');
        this.showAntecedenteModal = false;
        this.cdr.detectChanges();
      },
      error: err => console.error('No se pudo guardar el antecedente', err)
    });
  }

  abrirNuevaAlergia() {
    this.alergiaForm = { pacienteId: this.paciente!.id, sustancia: '', reaccion: '', severidad: 'Moderada' };
    this.intentoGuardar = false;
    this.showAlergiaModal = true;
  }

  guardarAlergia() {
    this.intentoGuardar = true;
    if (!this.alergiaForm.sustancia.trim() || !this.paciente) return;
    this.consultaService.crearAlergia({ ...this.alergiaForm, sustancia: this.alergiaForm.sustancia.trim(), pacienteId: this.paciente.id }).subscribe({
      next: a => {
        this.alergias = [...this.alergias, a].sort((x, y) => nivelSeveridad(y.severidad) - nivelSeveridad(x.severidad));
        this.toastService.success('Alergia registrada');
        this.showAlergiaModal = false;
        this.cdr.detectChanges();
      },
      error: err => console.error('No se pudo guardar la alergia', err)
    });
  }

  cerrarModal() {
    this.showAntecedenteModal = false;
    this.showAlergiaModal = false;
  }

  /** Vista previa de la hoja antes de imprimir (como en Recetas). */
  vistaPrevia = false;

  imprimirHistoria() {
    if (!this.paciente) return;
    this.printService.imprimir('hc-documento', `Historia clínica · ${this.paciente.apellido}, ${this.paciente.nombre}`, true);
  }
}
