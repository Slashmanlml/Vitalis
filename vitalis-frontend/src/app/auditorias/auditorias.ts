import { Component, OnInit, OnDestroy, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { AuditoriaService, AuditoriaLog, ResumenSeguridad, EventoSeguridad } from '../services/auditoria.service';
import { PacienteService } from '../services/paciente.service';
import { Paciente } from '../models/paciente.model';
import { PaginadorComponent, paginar } from '../shared/paginador';
import { BuscadorPacienteComponent } from '../shared/buscador-paciente';
import { CambioLegible, cambiosLegibles, nombreUsuario } from '../utils/auditoria';

/** Nombres legibles de las tablas que audita el sistema. */
const NOMBRES_TABLA: Record<string, string> = {
  pacientes: 'Ficha del paciente', turnos: 'Turno', consultas_medicas: 'Consulta médica',
  prescripciones: 'Receta', prescripcion_detalles: 'Receta (medicamento)',
  facturas: 'Factura', factura_detalles: 'Factura (prestación)', pagos: 'Pago',
  liquidaciones: 'Liquidación', profesionales: 'Profesional', usuarios: 'Usuario',
  obras_sociales: 'Obra social', especialidades: 'Especialidad', medicamentos: 'Medicamento',
  prestaciones: 'Prestación', email_logs: 'Correo', bloqueos_agenda: 'Bloqueo de agenda',
  antecedentes_clinicos: 'Antecedente clínico', alergias: 'Alergia', roles: 'Rol',
  tokens_verificacion: 'Enlace de verificación'
};

const NOMBRES_ACCION: Record<string, string> = {
  CREAR: 'Alta', MODIFICAR: 'Cambio', ELIMINAR: 'Baja', CONSULTAR: 'Lectura de historia clínica'
};

/** Qué parte de la historia se leyó (Ley 26.529, art. 2 inc. d; 03/12). */
const LECTURAS: Record<string, string> = {
  consultas_medicas: 'Lectura de consultas', prescripciones: 'Lectura de recetas',
  alergias: 'Lectura de alergias', antecedentes_clinicos: 'Lectura de antecedentes'
};

interface LectorDeHc {
  usuario: string;
  veces: number;
  ultima: string;
}

/**
 * Trazabilidad (H-29): responde quién hizo qué, cuándo y sobre qué paciente.
 *
 * Es el control que piden la Ley 26.529 (art. 13: HC inalterable, accesos
 * restringidos) y la Ley 27.706 (autenticidad, responsabilidad, no repudio).
 * Lo clínico no se muestra: queda la constancia, no el contenido.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.Eager,
  selector: 'app-auditorias',
  standalone: true,
  imports: [CommonModule, FormsModule, PaginadorComponent, BuscadorPacienteComponent],
  templateUrl: './auditorias.html',
  styleUrls: ['./auditorias.css']
})
export class AuditoriasComponent implements OnInit, OnDestroy {
  logs: AuditoriaLog[] = [];
  total = 0;
  pagina = 1;
  readonly tamanioPagina = 25;
  cargando = false;

  pacientes: Paciente[] = [];
  pacienteId: number | null = null;
  pacienteNombre = '';
  /** Quiénes leyeron la HC del paciente elegido. */
  lectores: LectorDeHc[] = [];
  totalLecturas = 0;

  textoUsuario = '';
  accion = '';
  tabla = '';
  desde = '';
  hasta = '';
  tablas: string[] = [];

  seleccionado: AuditoriaLog | null = null;
  cambios: CambioLegible[] = [];
  /** Detalle de una lectura de historia clínica (texto, no JSON). */
  detalleLectura: string | null = null;

  readonly nombreUsuario = nombreUsuario;

  /** Pestaña: registro de cambios y lecturas, o seguridad de las cuentas. */
  vista: 'registro' | 'seguridad' = 'registro';
  seguridad: ResumenSeguridad | null = null;
  cargandoSeguridad = false;
  filtroTipoSeguridad = '';

  readonly NOMBRE_EVENTO: Record<EventoSeguridad['tipo'], string> = {
    Ingreso: 'Ingresó al sistema', IntentoFallido: 'Contraseña incorrecta', Bloqueo: 'Cuenta bloqueada por intentos',
    CambioDeContrasena: 'Cambió la contraseña', Desactivacion: 'Cuenta desactivada', Reactivacion: 'Cuenta reactivada',
    CambioDeRol: 'Cambio de rol', AltaDeCuenta: 'Cuenta creada'
  };

  /** Los eventos de seguridad se paginan de a 20 (antes era una lista de cientos). */
  paginaSeguridad = 1;
  readonly tamanioSeguridad = 20;
  get eventosSeguridadPagina(): EventoSeguridad[] {
    return paginar(this.eventosSeguridad, this.paginaSeguridad, this.tamanioSeguridad);
  }

  get eventosSeguridad(): EventoSeguridad[] {
    const e = this.seguridad?.eventos ?? [];
    return this.filtroTipoSeguridad ? e.filter(x => x.tipo === this.filtroTipoSeguridad) : e;
  }

  verSeguridad() {
    this.vista = 'seguridad';
    if (this.seguridad || this.cargandoSeguridad) return;
    this.cargandoSeguridad = true;
    this.auditoriaService.seguridad().subscribe({
      next: r => { this.seguridad = r; this.cargandoSeguridad = false; },
      error: err => { this.cargandoSeguridad = false; console.error('No se pudo cargar la auditoría de seguridad', err); }
    });
  }
  private esperaBusqueda?: ReturnType<typeof setTimeout>;

  constructor(
    private auditoriaService: AuditoriaService,
    private pacienteService: PacienteService
  ) {}

  ngOnInit() {
    this.cargarLogs();
    this.pacienteService.obtenerTodos().subscribe({
      next: (data) => this.pacientes = data ?? [],
      error: (err) => console.error('Error al cargar pacientes', err)
    });
  }

  ngOnDestroy() {
    clearTimeout(this.esperaBusqueda);
  }

  /** "facturacion@vitalis-salud.com" → ["facturacion", "@vitalis-salud.com"]: la cuenta se lee de un vistazo. */
  partesCorreo(u: string): [string, string] {
    const i = u.indexOf('@');
    return i > 0 ? [u.slice(0, i), u.slice(i)] : [u, ''];
  }

  nombreTabla(t: string): string { return NOMBRES_TABLA[t] ?? t; }
  nombreAccion(a: string, tabla?: string): string {
    if (a === 'CONSULTAR' && tabla && LECTURAS[tabla]) return LECTURAS[tabla];
    return NOMBRES_ACCION[a] ?? a;
  }

  get hayFiltros(): boolean {
    return !!(this.pacienteId || this.textoUsuario || this.accion || this.tabla || this.desde || this.hasta);
  }

  cargarLogs() {
    this.cargando = true;
    this.auditoriaService.obtenerPagina({
      texto: this.textoUsuario.trim(), accion: this.accion, tabla: this.tabla,
      pacienteId: this.pacienteId, desde: this.desde, hasta: this.hasta,
      pagina: this.pagina, tamanio: this.tamanioPagina
    }).subscribe({
      next: (data) => {
        this.logs = data.items;
        this.total = data.total;
        this.tablas = data.tablas;
        this.cargando = false;
      },
      error: (err) => {
        this.cargando = false;
        console.error('Error al cargar la trazabilidad', err);
      }
    });
  }

  /** Lecturas de la HC del paciente elegido, agrupadas por usuario. */
  private cargarLectores() {
    this.lectores = [];
    this.totalLecturas = 0;
    if (!this.pacienteId) return;
    this.auditoriaService.obtenerPagina({ accion: 'CONSULTAR', pacienteId: this.pacienteId, pagina: 1, tamanio: 200 }).subscribe({
      next: (data) => {
        const porUsuario = new Map<string, LectorDeHc>();
        for (const l of data.items) {
          const u = nombreUsuario(l.usuarioEmail);
          const actual = porUsuario.get(u);
          if (actual) actual.veces++;
          else porUsuario.set(u, { usuario: u, veces: 1, ultima: l.fecha }); // vienen de la más nueva a la más vieja
        }
        this.lectores = [...porUsuario.values()].sort((a, b) => b.veces - a.veces);
        this.totalLecturas = data.total;
      },
      error: (err) => console.error('Error al cargar los accesos a la historia clínica', err)
    });
  }

  elegirPaciente(p: Paciente | null) {
    this.pacienteId = p?.id ?? null;
    this.pacienteNombre = p ? `${p.apellido}, ${p.nombre}` : '';
    this.cargarLectores();
    this.filtrar();
  }

  /** Cambio de filtro: vuelve a la primera página. El texto espera a que se termine de escribir. */
  filtrar(conEspera = false) {
    clearTimeout(this.esperaBusqueda);
    const ejecutar = () => { this.pagina = 1; this.cargarLogs(); };
    if (conEspera) this.esperaBusqueda = setTimeout(ejecutar, 300);
    else ejecutar();
  }

  limpiarFiltros() {
    this.textoUsuario = '';
    this.accion = '';
    this.tabla = '';
    this.desde = '';
    this.hasta = '';
    this.elegirPaciente(null);
  }

  irAPagina(p: number) {
    this.pagina = p;
    this.cargarLogs();
  }

  verDetalle(log: AuditoriaLog) {
    this.auditoriaService.obtenerUno(log.id).subscribe({
      next: (detalle) => {
        this.seleccionado = detalle;
        this.detalleLectura = detalle.accion === 'CONSULTAR' ? (detalle.valoresNuevos ?? null) : null;
        this.cambios = detalle.accion === 'CONSULTAR' || detalle.contenidoClinicoOculto
          ? []
          : cambiosLegibles(detalle.accion, detalle.valoresAnteriores, detalle.valoresNuevos);
      },
      error: (err) => console.error('Error al abrir el registro', err)
    });
  }

  cerrarDetalle() {
    this.seleccionado = null;
    this.cambios = [];
    this.detalleLectura = null;
  }
}
