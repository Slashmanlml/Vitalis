import { MigasService } from '../shared/migas';
import { ChangeDetectionStrategy, ChangeDetectorRef, Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterModule } from '@angular/router';
import { forkJoin } from 'rxjs';
import { TurnoService } from '../services/turno.service';
import { PacienteService } from '../services/paciente.service';
import { ConsultaMedicaService } from '../services/consulta-medica.service';
import { PrescripcionService } from '../services/prescripcion.service';
import { MedicamentoService } from '../services/medicamento.service';
import { ToastService } from '../services/toast.service';
import { Turno, EditarTurno } from '../models/turno.model';
import { Paciente } from '../models/paciente.model';
import { Alergia, Antecedente, ConsultaMedica, CrearConsulta } from '../models/consulta.model';
import { Prescripcion } from '../models/prescripcion.model';
import { Medicamento } from '../models/medicamento.model';
import { alergiasQueCoinciden, nivelSeveridad } from '../utils/alergias';
import { formatearDni } from '../utils/busqueda';

interface ItemReceta {
  medicamentoId: number;
  dosis: string;
  frecuencia: string;
  duracion: string;
  cantidad: number;
  indicaciones: string;
}

/**
 * Atención en curso: el lugar donde la médica atiende a un paciente.
 *
 * Hallazgo H-15 (02/12/2026): la sala de espera finalizaba el turno con un
 * botón y la consulta se cargaba en otra pantalla, eligiendo el turno a mano;
 * nada obligaba a que coincidieran. Ahora "Llamar a consulta" trae acá, con la
 * ficha del paciente, sus alergias a la vista y su historia resumida, y
 * "Finalizar atención" guarda consulta, receta y cierre del turno en una sola
 * transacción del servidor (POST /api/ConsultasMedicas).
 */
@Component({
  selector: 'app-atencion',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule],
  changeDetection: ChangeDetectionStrategy.Eager,
  templateUrl: './atencion.html',
  styleUrls: ['./atencion.css']
})
export class AtencionComponent implements OnInit {
  turno: Turno | null = null;
  paciente: Paciente | null = null;
  alergias: Alergia[] = [];
  antecedentes: Antecedente[] = [];
  consultas: ConsultaMedica[] = [];
  recetas: Prescripcion[] = [];
  medicamentos: Medicamento[] = [];

  cargando = true;
  guardando = false;
  error = '';

  form = { motivoConsulta: '', diagnostico: '', evolucion: '', indicaciones: '', observaciones: '' };
  conReceta = false;
  receta: ItemReceta[] = [];
  observacionesReceta = '';
  confirmoAlergias = false;
  intentoFinalizar = false;

  constructor(
    private route: ActivatedRoute,
    private router: Router,
    private turnoService: TurnoService,
    private pacienteService: PacienteService,
    private consultaService: ConsultaMedicaService,
    private prescripcionService: PrescripcionService,
    private medicamentoService: MedicamentoService,
    private toast: ToastService,
    private cdr: ChangeDetectorRef,
    private migas: MigasService
  ) {}

  ngOnInit() {
    const turnoId = Number(this.route.snapshot.paramMap.get('turnoId'));
    this.turnoService.obtenerPorId(turnoId).subscribe({
      next: t => {
        this.turno = t;
        this.cargarPaciente(t.pacienteId);
        // La médica abre la atención de quien está en la sala: pasa al consultorio.
        if (t.estado === 'En Espera') this.pasarAlConsultorio(t);
      },
      error: err => {
        console.error('No se pudo abrir el turno', err);
        this.error = 'No se encontró el turno, o pertenece a otro profesional.';
        this.cargando = false;
        this.cdr.detectChanges();
      }
    });
  }

  private cargarPaciente(pacienteId: number) {
    forkJoin({
      paciente: this.pacienteService.obtenerPorId(pacienteId),
      alergias: this.consultaService.obtenerAlergias(pacienteId),
      antecedentes: this.consultaService.obtenerAntecedentes(pacienteId),
      consultas: this.consultaService.obtenerPorPaciente(pacienteId),
      recetas: this.prescripcionService.obtenerPorPaciente(pacienteId),
      medicamentos: this.medicamentoService.obtenerTodos()
    }).subscribe({
      next: d => {
        this.paciente = d.paciente;
        this.migas.detalle.set(`${d.paciente.apellido}, ${d.paciente.nombre}`);
        this.alergias = d.alergias
          .filter(a => a.activa !== false)
          .sort((a, b) => nivelSeveridad(b.severidad) - nivelSeveridad(a.severidad));
        this.antecedentes = d.antecedentes;
        this.consultas = [...d.consultas].sort((a, b) => +new Date(b.fecha) - +new Date(a.fecha));
        this.recetas = [...d.recetas].sort((a, b) => +new Date(b.fecha) - +new Date(a.fecha));
        this.medicamentos = d.medicamentos.filter(m => m.activo).sort((a, b) => a.nombre.localeCompare(b.nombre, 'es'));
        this.cargando = false;
        this.cdr.detectChanges();
      },
      error: err => {
        console.error('No se pudo cargar la ficha del paciente', err);
        this.error = 'No se pudo cargar la ficha del paciente.';
        this.cargando = false;
        this.cdr.detectChanges();
      }
    });
  }

  private pasarAlConsultorio(t: Turno) {
    const dto: EditarTurno = {
      pacienteId: t.pacienteId, profesionalId: t.profesionalId, obraSocialId: t.obraSocialId,
      fechaHora: t.fechaHora, confirmado: true, estado: 'En Atencion'
    };
    this.turnoService.editar(t.id, dto).subscribe({
      next: r => { this.turno = r; this.cdr.detectChanges(); },
      error: err => console.error('No se pudo pasar el turno a En Atencion', err)
    });
  }

  // ---- estado de la pantalla ----------------------------------------------

  /** Solo se registra la atención de quien está en la sala o en el consultorio. */
  get puedeAtender(): boolean {
    return this.turno?.estado === 'En Atencion' || this.turno?.estado === 'En Espera';
  }

  get motivoNoAtendible(): string {
    switch (this.turno?.estado) {
      case 'Atendido': return 'Este turno ya tiene su atención registrada. La podés ver en la historia clínica.';
      case 'Cancelado': return 'El turno está cancelado.';
      default: return 'El paciente todavía no llegó. Marcalo "en sala" desde la sala de espera.';
    }
  }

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

  get ultimasConsultas(): ConsultaMedica[] { return this.consultas.slice(0, 5); }

  /** Medicamentos de las recetas de los últimos 90 días, sin repetir. */
  get medicacionReciente(): { nombre: string; detalle: string; fecha: string }[] {
    const limite = Date.now() - 90 * 24 * 3600 * 1000;
    const vistos = new Set<string>();
    const lista: { nombre: string; detalle: string; fecha: string }[] = [];
    for (const r of this.recetas) {
      if (+new Date(r.fecha) < limite) break;
      for (const d of r.detalles) {
        if (vistos.has(d.medicamentoNombre)) continue;
        vistos.add(d.medicamentoNombre);
        lista.push({ nombre: d.medicamentoNombre, detalle: `${d.dosis}, ${d.frecuencia}`, fecha: r.fecha });
      }
    }
    return lista;
  }

  get antecedentesPorTipo(): { tipo: string; items: Antecedente[] }[] {
    const grupos = new Map<string, Antecedente[]>();
    for (const a of this.antecedentes) grupos.set(a.tipo, [...(grupos.get(a.tipo) ?? []), a]);
    return [...grupos.entries()].map(([tipo, items]) => ({ tipo, items }));
  }

  // ---- receta -------------------------------------------------------------

  agregarItem() {
    this.conReceta = true;
    this.receta.push({ medicamentoId: 0, dosis: '', frecuencia: '', duracion: '', cantidad: 1, indicaciones: '' });
  }

  quitarItem(i: number) {
    this.receta.splice(i, 1);
    if (this.receta.length === 0) this.conReceta = false;
  }

  medicamento(id: number): Medicamento | undefined { return this.medicamentos.find(m => m.id === id); }

  alergiasDelItem(item: ItemReceta): Alergia[] {
    const m = this.medicamento(item.medicamentoId);
    return m ? alergiasQueCoinciden(this.alergias, m.nombre) : [];
  }

  get hayAlertaDeAlergia(): boolean {
    return this.receta.some(i => this.alergiasDelItem(i).length > 0);
  }

  itemCompleto(i: ItemReceta): boolean {
    return i.medicamentoId > 0 && !!i.dosis.trim() && !!i.frecuencia.trim() && !!i.duracion.trim() && i.cantidad >= 1 && i.cantidad <= 99;
  }

  // ---- finalizar ------------------------------------------------------------

  get faltante(): string {
    if (!this.form.motivoConsulta.trim()) return 'Falta el motivo de consulta.';
    if (this.receta.some(i => !this.itemCompleto(i))) return 'Completá medicamento, dosis, frecuencia, duración y cantidad de cada ítem de la receta.';
    if (this.hayAlertaDeAlergia && !this.confirmoAlergias) return 'Confirmá que revisaste la alergia antes de recetar.';
    return '';
  }

  get hayCambios(): boolean {
    return Object.values(this.form).some(v => !!v.trim()) || this.receta.length > 0;
  }

  finalizar() {
    this.intentoFinalizar = true;
    if (!this.turno || this.faltante || this.guardando) {
      // Llevar a la médica al primer dato que falta, en vez de solo pintarlo de rojo.
      setTimeout(() => (document.querySelector('.input-invalid') as HTMLElement | null)?.focus());
      return;
    }
    this.guardando = true;
    const dto: CrearConsulta = {
      turnoId: this.turno.id,
      pacienteId: this.turno.pacienteId,
      profesionalId: this.turno.profesionalId,
      motivoConsulta: this.form.motivoConsulta.trim(),
      diagnostico: this.form.diagnostico.trim() || undefined,
      evolucion: this.form.evolucion.trim() || undefined,
      indicaciones: this.form.indicaciones.trim() || undefined,
      observaciones: this.form.observaciones.trim() || undefined,
      receta: this.receta.length ? {
        observaciones: this.observacionesReceta.trim() || undefined,
        detalles: this.receta.map(i => ({
          medicamentoId: i.medicamentoId, dosis: i.dosis.trim(), frecuencia: i.frecuencia.trim(),
          duracion: i.duracion.trim(), cantidad: i.cantidad, indicaciones: i.indicaciones.trim() || undefined
        }))
      } : undefined
    };
    this.consultaService.crear(dto).subscribe({
      next: () => {
        this.toast.success(this.receta.length ? 'Atención y receta registradas' : 'Atención registrada');
        this.router.navigate(['/dashboard/sala-espera']);
      },
      error: err => {
        // El ErrorInterceptor ya muestra el mensaje del servidor.
        console.error('No se pudo registrar la atención', err);
        this.guardando = false;
        this.cdr.detectChanges();
      }
    });
  }

  volver() {
    if (this.hayCambios && !confirm('Hay datos sin guardar en esta atención. ¿Salir igual? El paciente sigue en el consultorio y podés retomar desde "Continuar atención".')) return;
    this.router.navigate(['/dashboard/sala-espera']);
  }

  /** Se puede devolver a la sala a quien está en el consultorio sin atención registrada. */
  get puedeDevolverASala(): boolean {
    return this.turno?.estado === 'En Atencion' && !this.guardando;
  }

  /**
   * H-85 (10/12): si se llamó al paciente por error, o salió antes de ser
   * atendido, el turno quedaba trabado "En consulta". El servidor ya permitía
   * a la médica pasar En atención → En espera; faltaba el botón.
   */
  devolverASala() {
    if (!this.turno || !this.puedeDevolverASala) return;
    const nombre = this.paciente ? `${this.paciente.nombre} ${this.paciente.apellido}` : 'el paciente';
    const aviso = this.hayCambios ? ' Lo que escribiste en esta atención no se guarda.' : '';
    if (!confirm(`¿Devolver a ${nombre} a la sala de espera? La atención no se registra y el turno vuelve a "En sala".${aviso}`)) return;
    const t = this.turno;
    const dto: EditarTurno = {
      pacienteId: t.pacienteId, profesionalId: t.profesionalId, obraSocialId: t.obraSocialId,
      fechaHora: t.fechaHora, confirmado: true, estado: 'En Espera'
    };
    this.guardando = true;
    this.turnoService.editar(t.id, dto).subscribe({
      next: () => {
        this.toast.info(`${nombre} volvió a la sala de espera.`);
        this.router.navigate(['/dashboard/sala-espera']);
      },
      error: err => {
        console.error('No se pudo devolver el turno a la sala', err);
        this.guardando = false;
        this.cdr.detectChanges();
      }
    });
  }
}
