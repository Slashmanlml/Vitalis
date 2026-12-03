import { PaginadorComponent, paginar } from '../shared/paginador';
import { Component, OnInit, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';
import { EmailService, EmailLog, SectorCorreo } from '../services/email.service';
import { decodeToken, obtenerRolUsuario } from '../utils/jwt.util';
import { normalizar } from '../utils/busqueda';

interface TipoCorreo {
  valor: string;
  label: string;
  sector: SectorCorreo;
  /** Qué lo dispara, en palabras del consultorio. */
  cuando: string;
}

/** El sector cuyos correos ve cada rol. El Administrador ve todos. */
const SECTOR_DEL_ROL: Record<string, SectorCorreo> = {
  Recepcionista: 'Recepcion',
  Medico: 'Medicos'
};

const NOMBRE_SECTOR: Record<SectorCorreo, string> = {
  Sistema: 'Cuenta y seguridad',
  Recepcion: 'Recepción',
  Medicos: 'Médicos'
};

/** Estados tal como los guarda el backend, dichos para el usuario. */
const NOMBRE_ESTADO: Record<string, string> = {
  Enviado: 'Entregado al servidor de correo',
  Fallido: 'No se pudo enviar',
  Simulado: 'No enviado (modo prueba)'
};

export type Periodo = '7' | '30' | 'todo';

/**
 * Bitácora de correos (pantalla "Notificaciones", H-26).
 *
 * Es un REGISTRO de lo que el sistema avisó: no se agregan ni se borran
 * correos a mano. Responde qué se avisó, a quién, desde qué casilla, cuándo y
 * si salió. El backend decide qué ve cada rol (sector y, para el médico, solo
 * sus pacientes); esta pantalla no filtra por permisos.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.Eager,
  selector: 'app-email-logs',
  standalone: true,
  imports: [CommonModule, FormsModule, PaginadorComponent],
  templateUrl: './email-logs.html',
  styleUrls: ['./email-logs.css']
})
export class EmailLogsComponent implements OnInit {
  emails: EmailLog[] = [];
  filteredEmails: EmailLog[] = [];
  emailsPagina: EmailLog[] = [];
  selectedEmail: EmailLog | null = null;
  /** HTML del correo elegido, para el visor aislado (iframe sin scripts). */
  cuerpoSeguro: SafeHtml | null = null;
  cargandoCuerpo = false;
  pagina = 1;
  readonly tamanioPagina = 30;
  cargando = false;

  rol = '';

  filtroTexto = '';
  filtroEstado = '';
  filtroEvento = '';
  filtroSector = '';
  periodo: Periodo = '30';

  readonly tiposCorreo: TipoCorreo[] = [
    { valor: 'TurnoCreado', label: 'Turno solicitado', sector: 'Recepcion', cuando: 'al dar un turno' },
    { valor: 'TurnoConfirmado', label: 'Turno confirmado', sector: 'Recepcion', cuando: 'al confirmar el turno' },
    { valor: 'RecordatorioTurno', label: 'Recordatorio', sector: 'Recepcion', cuando: '24 h antes del turno' },
    { valor: 'TurnoReprogramado', label: 'Turno reprogramado', sector: 'Recepcion', cuando: 'al cambiar el horario' },
    { valor: 'TurnoCancelado', label: 'Turno cancelado', sector: 'Recepcion', cuando: 'al cancelar o bloquear la agenda' },
    { valor: 'ResumenConsulta', label: 'Consulta registrada', sector: 'Medicos', cuando: 'al finalizar la atención' },
    { valor: 'NuevaPrescripcion', label: 'Receta nueva', sector: 'Medicos', cuando: 'al emitir una receta' },
    { valor: 'ConfirmacionEmail', label: 'Confirmación de correo', sector: 'Sistema', cuando: 'al registrarse en el portal' },
    { valor: 'BienvenidaPaciente', label: 'Bienvenida al portal', sector: 'Sistema', cuando: 'al activar la cuenta' },
    { valor: 'RecuperarPassword', label: 'Recuperar contraseña', sector: 'Sistema', cuando: 'al pedir una contraseña nueva' },
    { valor: 'PasswordCambiada', label: 'Contraseña cambiada', sector: 'Sistema', cuando: 'al cambiar la contraseña' },
    { valor: 'Personalizado', label: 'Aviso manual (registro anterior)', sector: 'Sistema', cuando: 'ya no se genera' }
  ];

  readonly sectores: SectorCorreo[] = ['Recepcion', 'Medicos', 'Sistema'];

  constructor(
    private emailService: EmailService,
    private sanitizer: DomSanitizer
  ) {}

  ngOnInit() {
    const claims = decodeToken(localStorage.getItem('token') ?? '');
    this.rol = claims ? obtenerRolUsuario(claims) : '';
    this.cargarEmails();
  }

  get esAdmin(): boolean {
    return this.rol === 'Administrador';
  }

  get sectorPropio(): SectorCorreo | null {
    return SECTOR_DEL_ROL[this.rol] ?? null;
  }

  get descripcion(): string {
    switch (this.sectorPropio) {
      case 'Recepcion':
        return 'Registro de los avisos de turnos que el sistema mandó a los pacientes desde la casilla de recepción.';
      case 'Medicos':
        return 'Registro de los avisos de consultas y recetas de tus pacientes. No llevan datos de salud: el paciente los ve en el portal.';
      default:
        return 'Registro de todos los correos que mandó el sistema, por sector. No se agregan ni se borran a mano.';
    }
  }

  /** Los tipos de correo de este rol (para el filtro y la referencia). */
  get tiposDelRol(): TipoCorreo[] {
    const sector = this.sectorPropio;
    return this.tiposCorreo.filter(t => t.valor !== 'Personalizado' && (!sector || t.sector === sector));
  }

  /** Conteo del período elegido, antes de los demás filtros. */
  get resumen(): { total: number; enviados: number; fallidos: number; noEnviados: number } {
    const delPeriodo = this.emails.filter(e => this.dentroDelPeriodo(e));
    return {
      total: delPeriodo.length,
      enviados: delPeriodo.filter(e => e.estado === 'Enviado').length,
      fallidos: delPeriodo.filter(e => e.estado === 'Fallido').length,
      noEnviados: delPeriodo.filter(e => e.estado === 'Simulado').length
    };
  }

  nombreSector(sector?: SectorCorreo | string | null): string {
    return sector ? NOMBRE_SECTOR[sector as SectorCorreo] ?? sector : '';
  }

  nombreEstado(estado: string): string {
    return NOMBRE_ESTADO[estado] ?? estado;
  }

  getEventoLabel(evento: string): string {
    return this.tiposCorreo.find(t => t.valor === evento)?.label ?? (evento || 'Correo');
  }

  verFallidos() {
    this.filtroEstado = 'Fallido';
    this.aplicarFiltro();
  }

  cargarEmails() {
    this.cargando = true;
    this.emailService.obtenerTodos().subscribe({
      next: (data) => {
        this.emails = data || [];
        this.cargando = false;
        this.aplicarFiltro();
      },
      // El interceptor ya avisa del error; acá solo se corta la carga.
      error: (err) => {
        this.cargando = false;
        console.error('Error al cargar la bitácora de correos', err);
      }
    });
  }

  private dentroDelPeriodo(e: EmailLog): boolean {
    if (this.periodo === 'todo') return true;
    const desde = Date.now() - Number(this.periodo) * 24 * 60 * 60 * 1000;
    return new Date(e.fechaEnvio).getTime() >= desde;
  }

  aplicarFiltro() {
    const q = normalizar(this.filtroTexto.trim());
    this.filteredEmails = this.emails.filter(e =>
      this.dentroDelPeriodo(e) &&
      (!this.filtroEstado || e.estado === this.filtroEstado) &&
      (!this.filtroEvento || e.evento === this.filtroEvento) &&
      (!this.filtroSector || e.sector === this.filtroSector) &&
      (!q || normalizar(e.destinatario).includes(q) || normalizar(e.asunto).includes(q))
    );
    this.irAPagina(1);

    const sigueVisible = this.selectedEmail && this.filteredEmails.some(e => e.id === this.selectedEmail!.id);
    if (!sigueVisible) this.seleccionar(this.filteredEmails[0] ?? null);
  }

  limpiarFiltros() {
    this.filtroTexto = '';
    this.filtroEstado = '';
    this.filtroEvento = '';
    this.filtroSector = '';
    this.periodo = 'todo';
    this.aplicarFiltro();
  }

  get hayFiltros(): boolean {
    return !!(this.filtroTexto || this.filtroEstado || this.filtroEvento || this.filtroSector || this.periodo !== 'todo');
  }

  /** Elige un correo y pide su contenido (la lista no lo trae). */
  seleccionar(email: EmailLog | null) {
    if (email && email.id === this.selectedEmail?.id && this.cuerpoSeguro !== null) return;
    this.selectedEmail = email;
    this.cuerpoSeguro = null;
    if (!email) return;
    this.cargandoCuerpo = true;
    this.emailService.obtenerUno(email.id).subscribe({
      next: (detalle) => {
        if (this.selectedEmail?.id !== detalle.id) return;
        // El HTML lo arma el servidor con los datos codificados, y se muestra
        // en un iframe con sandbox vacío: sin scripts, sin formularios y con
        // origen propio. Así el correo conserva su diseño sin tocar la app.
        this.cuerpoSeguro = this.sanitizer.bypassSecurityTrustHtml(detalle.cuerpo ?? '');
        this.cargandoCuerpo = false;
      },
      error: (err) => {
        this.cargandoCuerpo = false;
        console.error('Error al abrir el correo', err);
      }
    });
  }

  irAPagina(p: number) {
    this.pagina = p;
    this.emailsPagina = paginar(this.filteredEmails, p, this.tamanioPagina);
  }
}
