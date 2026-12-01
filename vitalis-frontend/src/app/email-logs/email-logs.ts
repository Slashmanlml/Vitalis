import { PaginadorComponent, paginar } from '../shared/paginador';
import { Component, OnInit, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { EmailService, EmailLog, SimularEmailDto, SectorCorreo } from '../services/email.service';
import { PacienteService } from '../services/paciente.service';
import { ToastService } from '../services/toast.service';
import { Paciente } from '../models/paciente.model';
import { decodeToken, obtenerRolUsuario } from '../utils/jwt.util';

interface TipoNotificacion {
  valor: string;
  label: string;
  sector: SectorCorreo;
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

@Component({
  // Angular 22 usa OnPush por defecto. Esta pantalla guarda lo que llega del
  // servidor en propiedades comunes (no signals), así que necesita la
  // detección de cambios "de siempre" para que se dibuje al llegar la respuesta.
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
  selectedEmail: EmailLog | null = null;
  /** HTML del correo elegido: se pide aparte, la lista no lo trae. */
  cuerpoSeleccionado: string | null = null;
  cargandoCuerpo = false;
  emailsPagina: EmailLog[] = [];
  pagina = 1;
  readonly tamanioPagina = 30;
  pacientes: Paciente[] = [];

  cargando = false;
  simulando = false;
  showSimularModal = false;

  /** Rol del token. Decide qué se muestra; lo que se puede VER lo decide el backend. */
  rol = '';

  // Filtros
  filtroTexto = '';
  filtroOrigen = '';
  filtroEstado = '';
  filtroEvento = '';
  filtroSector = '';

  simulacionForm: SimularEmailDto = {
    destinatario: '',
    tipoNotificacion: 'TurnoConfirmado',
    asunto: '',
    cuerpo: ''
  };

  /** Todos los correos que manda Vitalis, con el sector al que pertenecen. */
  tiposNotificacion: TipoNotificacion[] = [
    { valor: 'TurnoCreado', label: 'Reserva de turno', sector: 'Recepcion' },
    { valor: 'TurnoConfirmado', label: 'Turno confirmado', sector: 'Recepcion' },
    { valor: 'RecordatorioTurno', label: 'Recordatorio (24 h antes)', sector: 'Recepcion' },
    { valor: 'TurnoReprogramado', label: 'Turno reprogramado', sector: 'Recepcion' },
    { valor: 'TurnoCancelado', label: 'Turno cancelado', sector: 'Recepcion' },
    { valor: 'ResumenConsulta', label: 'Aviso de consulta registrada', sector: 'Medicos' },
    { valor: 'NuevaPrescripcion', label: 'Aviso de receta nueva', sector: 'Medicos' },
    { valor: 'ConfirmacionEmail', label: 'Confirmación de correo', sector: 'Sistema' },
    { valor: 'BienvenidaPaciente', label: 'Bienvenida al portal', sector: 'Sistema' },
    { valor: 'RecuperarPassword', label: 'Recuperar contraseña', sector: 'Sistema' },
    { valor: 'PasswordCambiada', label: 'Contraseña cambiada', sector: 'Sistema' },
    { valor: 'Personalizado', label: 'Notificación manual', sector: 'Sistema' }
  ];

  sectores: SectorCorreo[] = ['Recepcion', 'Medicos', 'Sistema'];

  constructor(
    private emailService: EmailService,
    private pacienteService: PacienteService,
    private toastService: ToastService
  ) {}

  ngOnInit() {
    const claims = decodeToken(localStorage.getItem('token') ?? '');
    this.rol = claims ? obtenerRolUsuario(claims) : '';
    this.cargarEmails();
    // La lista de pacientes solo sirve para simular, y simular es del Administrador.
    if (this.esAdmin) this.cargarPacientes();
  }

  get esAdmin(): boolean {
    return this.rol === 'Administrador';
  }

  /** Sector propio del rol; null para el Administrador, que ve todos. */
  get sectorPropio(): SectorCorreo | null {
    return SECTOR_DEL_ROL[this.rol] ?? null;
  }

  get descripcion(): string {
    switch (this.sectorPropio) {
      case 'Recepcion':
        return 'Los correos de turnos que el sistema envió a los pacientes. Salen de la casilla de recepción.';
      case 'Medicos':
        return 'Los avisos de consultas y recetas de tus pacientes. Salen de la casilla de los médicos y no llevan datos de salud.';
      default:
        return 'Todos los correos del sistema, por sector: turnos (recepción), consultas y recetas (médicos), y cuenta y seguridad.';
    }
  }

  /** Los tipos de correo que tiene sentido filtrar con este rol. */
  get eventosDisponibles(): TipoNotificacion[] {
    const sector = this.sectorPropio;
    return sector ? this.tiposNotificacion.filter(t => t.sector === sector) : this.tiposNotificacion;
  }

  nombreSector(sector?: SectorCorreo | string | null): string {
    return sector ? NOMBRE_SECTOR[sector as SectorCorreo] ?? sector : '';
  }

  cargarEmails() {
    this.cargando = true;
    this.emailService.obtenerTodos(
      this.filtroOrigen || undefined,
      this.filtroEvento || undefined,
      this.filtroEstado || undefined
    ).subscribe({
      next: (data) => {
        this.emails = data || [];
        this.aplicarFiltro();
        if (this.filteredEmails.length > 0 && (!this.selectedEmail || !this.filteredEmails.some(e => e.id === this.selectedEmail?.id))) {
          this.seleccionar(this.filteredEmails[0]);
        } else if (this.filteredEmails.length === 0) {
          this.seleccionar(null);
        }
        this.cargando = false;
      },
      // El interceptor ya muestra el error; acá solo se corta la carga.
      error: () => {
        this.cargando = false;
      }
    });
  }

  cargarPacientes() {
    this.pacienteService.obtenerTodos().subscribe({
      next: (data) => {
        this.pacientes = (data || []).filter(p => !!p.email);
        if (this.pacientes.length > 0 && !this.simulacionForm.destinatario) {
          this.simulacionForm.destinatario = this.pacientes[0].email || '';
        }
      },
      error: (err) => console.error('Error al cargar pacientes:', err)
    });
  }

  aplicarFiltro() {
    let resultado = [...this.emails];

    if (this.filtroOrigen) {
      resultado = resultado.filter(e => e.origen === this.filtroOrigen);
    }

    if (this.filtroEstado) {
      resultado = resultado.filter(e => e.estado === this.filtroEstado);
    }

    if (this.filtroEvento) {
      resultado = resultado.filter(e => e.evento === this.filtroEvento);
    }

    if (this.filtroSector) {
      resultado = resultado.filter(e => e.sector === this.filtroSector);
    }

    if (this.filtroTexto.trim()) {
      const q = this.filtroTexto.toLowerCase();
      resultado = resultado.filter(e =>
        e.destinatario.toLowerCase().includes(q) ||
        e.asunto.toLowerCase().includes(q) ||
        (e.evento && e.evento.toLowerCase().includes(q))
      );
    }

    this.filteredEmails = resultado;
    this.irAPagina(1);

    if (this.selectedEmail && !this.filteredEmails.some(e => e.id === this.selectedEmail?.id)) {
      this.seleccionar(this.filteredEmails.length > 0 ? this.filteredEmails[0] : null);
    }
  }

  seleccionarEmail(email: EmailLog) {
    this.seleccionar(email);
  }

  /** Elige un correo y pide su contenido (solo si cambió). */
  seleccionar(email: EmailLog | null) {
    if (email?.id === this.selectedEmail?.id && this.cuerpoSeleccionado !== null) return;
    this.selectedEmail = email;
    this.cuerpoSeleccionado = null;
    if (!email) return;
    this.cargandoCuerpo = true;
    this.emailService.obtenerUno(email.id).subscribe({
      next: (detalle) => {
        if (this.selectedEmail?.id !== detalle.id) return;
        this.cuerpoSeleccionado = detalle.cuerpo ?? '';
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

  abrirModalSimulacion() {
    if (this.pacientes.length > 0 && !this.simulacionForm.destinatario) {
      this.simulacionForm.destinatario = this.pacientes[0].email || '';
    }
    this.showSimularModal = true;
  }

  cerrarModal() {
    this.showSimularModal = false;
  }

  onPacienteSelect(event: any) {
    const id = Number(event.target.value);
    const pac = this.pacientes.find(p => p.id === id);
    if (pac && pac.email) {
      this.simulacionForm.destinatario = pac.email;
    }
  }

  enviarSimulacion() {
    if (!this.simulacionForm.destinatario) {
      this.toastService.error('Escribí el correo del destinatario');
      return;
    }

    this.simulando = true;
    this.emailService.simularEnvio(this.simulacionForm).subscribe({
      next: (logCreado) => {
        this.toastService.success(`Notificación simulada para ${logCreado.destinatario}`);
        this.simulando = false;
        this.showSimularModal = false;
        // La simulación devuelve el registro tal cual; el sector se completa acá.
        const conSector: EmailLog = {
          ...logCreado,
          sector: this.tiposNotificacion.find(t => t.valor === logCreado.evento)?.sector ?? 'Sistema'
        };
        this.emails.unshift(conSector);
        this.aplicarFiltro();
        this.seleccionar(conSector);
      },
      error: () => {
        this.simulando = false;
      }
    });
  }

  eliminarLog(email: EmailLog, event: Event) {
    event.stopPropagation();
    if (email.origen === 'Sistema') {
      this.toastService.error('No se pueden eliminar notificaciones auditadas del sistema.');
      return;
    }

    if (!confirm('¿Eliminás este correo de prueba?')) return;

    this.emailService.eliminar(email.id).subscribe({
      next: () => {
        this.toastService.success('Registro de prueba eliminado');
        this.emails = this.emails.filter(e => e.id !== email.id);
        this.aplicarFiltro();
        if (this.selectedEmail?.id === email.id) {
          this.seleccionar(this.filteredEmails.length > 0 ? this.filteredEmails[0] : null);
        }
      },
      error: () => {}
    });
  }

  getEventoLabel(evento: string): string {
    return this.tiposNotificacion.find(t => t.valor === evento)?.label ?? (evento || 'Notificación');
  }
}
