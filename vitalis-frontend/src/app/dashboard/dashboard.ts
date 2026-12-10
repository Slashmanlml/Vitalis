import { MigasComponent } from '../shared/migas';
import { Component, OnInit, HostListener, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router, RouterModule, NavigationEnd } from '@angular/router';
import { forkJoin, filter } from 'rxjs';
import { TurnoService } from '../services/turno.service';
import { FacturaService } from '../services/factura.service';
import { ProfesionalService } from '../services/profesional.service';
import { SearchService, SearchResults, SearchItem } from '../services/search.service';
import { ToastService } from '../services/toast.service';
import { decodeToken, obtenerNombreUsuario, obtenerRolUsuario, obtenerEmailUsuario } from '../utils/jwt.util';
import { Pantalla, rolPuedeVer } from '../utils/accesos';

@Component({
  // Angular 22 usa OnPush por defecto. Esta pantalla guarda lo que llega del
  // servidor en propiedades comunes (no signals), así que necesita la
  // detección de cambios "de siempre" para que se dibuje al llegar la respuesta.
  changeDetection: ChangeDetectionStrategy.Eager,
  selector: 'app-dashboard',
  standalone: true,
  imports: [CommonModule, RouterModule, FormsModule, MigasComponent],
  templateUrl: './dashboard.html',
  styleUrls: ['./dashboard.css']
})
export class DashboardComponent implements OnInit {
  nombreUsuario: string = 'Usuario Vitalis';
  /** El menú muestra cada pantalla con la misma tabla que usa el guard de rutas. */
  puede(pantalla: Pantalla): boolean {
    return rolPuedeVer(this.rolUsuario, pantalla);
  }

  esRutaRaiz: boolean = true;
  /** La médica ve solo lo de su ámbito: su jornada, sus pacientes, sus recetas. */
  get esMedico(): boolean { return this.rolUsuario === 'Medico'; }
  rolUsuario: string = 'Administrador';
  emailUsuario: string = '';

  /**
   * El panel dejó de mostrar totales históricos (cuántos pacientes hay en la
   * base) para mostrar la operación del día. Un recepcionista que abre el
   * sistema a la mañana no necesita saber cuántos pacientes existen: necesita
   * saber cuántos turnos hay hoy y cuáles faltan confirmar.
   */
  indicadores: Indicador[] = [];
  cargaHoy: CargaProfesional[] = [];
  proximos: TurnoProximo[] = [];
  turnosHoyTotal = 0;
  pendientesHoy = 0;
  atendidosHoy = 0;
  hoyTexto = '';
  private profesionalIdUsuario: number | null = null;

  cargando = true;
  /** Menú desplegado en pantallas chicas. */
  menuAbierto = false;
  searchQuery = '';
  searchResults: SearchResults | null = null;
  showSearch = false;
  searchTimer: any;

  constructor(
    private router: Router,
    private turnoService: TurnoService,
    private facturaService: FacturaService,
    private profesionalService: ProfesionalService,
    private searchService: SearchService,
    public toastService: ToastService
  ) {}

  @HostListener('document:click', ['$event'])
  onDocClick(e: MouseEvent) {
    const target = e.target as HTMLElement;
    if (!target.closest('.search-container')) this.showSearch = false;
  }

  onSearchInput() {
    clearTimeout(this.searchTimer);
    if (this.searchQuery.length < 2) { this.searchResults = null; this.showSearch = false; return; }
    this.searchTimer = setTimeout(() => {
      this.searchService.buscar(this.searchQuery).subscribe(r => {
        this.searchResults = r;
        this.showSearch = true;
      });
    }, 300);
  }

  irA(item: SearchItem) {
    this.showSearch = false;
    this.searchQuery = '';
    this.searchResults = null;
    this.router.navigate([item.ruta]);
  }

  ngOnInit() {
    const token = localStorage.getItem('token');
    if (token) {
      const claims = decodeToken(token);
      if (claims) {
        this.nombreUsuario = obtenerNombreUsuario(claims);
        this.rolUsuario = obtenerRolUsuario(claims);
        this.emailUsuario = obtenerEmailUsuario(claims);
      }
    }
    // El estado se fija PRIMERO con la URL actual y despues se mantiene con cada
    // navegacion terminada.
    //
    // Antes solo estaba la suscripcion. Al entrar directo a una URL —recargando
    // la pagina o pegando la direccion— el componente se crea, se suscribe a las
    // navegaciones futuras, y la navegacion en curso ya termino: nunca llegaba
    // ningun evento y esRutaRaiz se quedaba en su valor inicial (true). El
    // resumen del panel principal aparecia encima de todas las pantallas.
    //
    // Ademas se filtra por NavigationEnd: router.events emite varios eventos por
    // navegacion, y en los primeros router.url todavia es la direccion anterior.
    this.actualizarRutaRaiz();
    this.router.events
      .pipe(filter(evento => evento instanceof NavigationEnd))
      .subscribe(() => this.actualizarRutaRaiz());
    if (this.veAgenda) {
      this.cargarEstadisticas();
    } else {
      this.cargarResumenCobros();
    }
  }

  /**
   * Facturación no tiene acceso a la agenda (el backend responde 403). Antes el
   * inicio pedía los turnos igual: error en la consola y un panel vacío con un
   * enlace a una pantalla que no puede abrir. Ahora ve un resumen de cobros.
   */
  get veAgenda(): boolean {
    return ['Administrador', 'Recepcionista', 'Medico'].includes(this.rolUsuario);
  }

  /** Frase de la bajada cuando el inicio muestra cobros en vez de turnos. */
  bajadaCobros = '';
  /** Atenciones ya hechas que esperan su factura (las más viejas primero). */
  porFacturar: FilaCobro[] = [];
  porFacturarTotal = 0;
  /** Facturas con saldo, de la más antigua a la más nueva. */
  saldosAntiguos: FilaCobro[] = [];

  cargarResumenCobros() {
    this.cargando = true;
    this.hoyTexto = this.formatearFechaLarga(new Date());
    forkJoin({
      facturas: this.facturaService.obtenerTodas(),
      sinFacturar: this.facturaService.obtenerSinFacturar()
    }).subscribe({
      next: ({ facturas, sinFacturar }) => {
        const pagado = (f: { pagos: { importe: number }[] }) => f.pagos.reduce((s, p) => s + p.importe, 0);
        const conSaldo = facturas.filter(f => f.estado !== 'Pagada');
        const porCobrar = conSaldo.reduce((s, f) => s + (f.total - pagado(f)), 0);
        const ahora = new Date();
        const delMes = (fecha: string | Date) => {
          const d = new Date(fecha);
          return d.getFullYear() === ahora.getFullYear() && d.getMonth() === ahora.getMonth();
        };
        const cobradoMes = facturas
          .flatMap(f => f.pagos)
          .filter(p => delMes(p.fecha))
          .reduce((s, p) => s + p.importe, 0);
        const emitidasMes = facturas.filter(f => delMes(f.fecha)).length;
        const sinPagos = conSaldo.filter(f => pagado(f) === 0).length;

        this.indicadores = [
          { etiqueta: 'Facturas por cobrar', valor: conSaldo.length, tono: 'warning',
            detalle: sinPagos ? `${sinPagos} sin ningún pago` : '' },
          { etiqueta: 'Saldo por cobrar', valor: porCobrar, texto: this.moneda(porCobrar), tono: 'danger' },
          { etiqueta: 'Cobrado este mes', valor: cobradoMes, texto: this.moneda(cobradoMes), tono: 'success' },
          { etiqueta: 'Facturas del mes', valor: emitidasMes, tono: 'neutro' }
        ];
        const diaMes = (fecha: string) =>
          new Date(fecha).toLocaleDateString('es-AR', { day: '2-digit', month: '2-digit' });
        const viejoPrimero = (a: string, b: string) => new Date(a).getTime() - new Date(b).getTime();
        this.porFacturarTotal = sinFacturar.length;
        this.porFacturar = [...sinFacturar]
          .sort((a, b) => viejoPrimero(a.fechaHora, b.fechaHora))
          .slice(0, 5)
          .map(t => ({
            fecha: diaMes(t.fechaHora),
            paciente: t.pacienteNombre,
            detalle: [t.especialidadNombre ?? t.profesionalNombre, t.obraSocialNombre].filter(Boolean).join(', ')
          }));
        this.saldosAntiguos = [...conSaldo]
          .sort((a, b) => viejoPrimero(a.fecha, b.fecha))
          .slice(0, 5)
          .map(f => ({
            fecha: diaMes(f.fecha),
            paciente: f.pacienteNombre,
            detalle: `Factura ${f.id}${f.obraSocialNombre ? ', ' + f.obraSocialNombre : ''}`,
            importe: this.moneda(f.total - pagado(f))
          }));
        this.bajadaCobros = conSaldo.length === 0
          ? 'No hay facturas con saldo pendiente.'
          : `${conSaldo.length} factura${conSaldo.length === 1 ? '' : 's'} con saldo: ${this.moneda(porCobrar)} por cobrar.`;
        this.cargando = false;
      },
      // El ErrorInterceptor global ya notifica.
      error: () => { this.cargando = false; }
    });
  }

  private moneda(valor: number): string {
    return valor.toLocaleString('es-AR', { style: 'currency', currency: 'ARS', maximumFractionDigits: 0 });
  }


  /** Iniciales para el avatar del pie del menú. */
  get iniciales(): string {
    return this.nombreUsuario
      .split(' ')
      .filter(Boolean)
      .slice(0, 2)
      .map(p => p.charAt(0).toUpperCase())
      .join('');
  }

  /** El rol tal como lo dice una persona, no como viaja en el token. */
  get rolLegible(): string {
    const nombres: Record<string, string> = {
      Administrador: 'Administración',
      Medico: 'Médico',
      Recepcionista: 'Recepción',
      Facturacion: 'Facturación'
    };
    return nombres[this.rolUsuario] ?? this.rolUsuario;
  }

  get primerNombre(): string {
    return this.nombreUsuario.split(' ')[0] || this.nombreUsuario;
  }

  get saludo(): string {
    const hora = new Date().getHours();
    if (hora < 13) return 'Buen día';
    if (hora < 20) return 'Buenas tardes';
    return 'Buenas noches';
  }

  /** Una sola frase con lo importante del día, en vez de un "bienvenido". */
  get bajada(): string {
    if (this.cargando) return 'Cargando la actividad del día.';
    if (!this.veAgenda) return this.bajadaCobros;
    if (this.turnosHoyTotal === 0) return 'Hoy no hay turnos agendados.';
    const turnos = `${this.turnosHoyTotal} turno${this.turnosHoyTotal === 1 ? '' : 's'} hoy`;
    // Decir el estado real del día: a la noche, "todos confirmados" de turnos ya
    // atendidos no informa nada.
    if (this.atendidosHoy === this.turnosHoyTotal) return `${turnos}, todos atendidos.`;
    const partes: string[] = [];
    if (this.atendidosHoy > 0) partes.push(`${this.atendidosHoy} atendido${this.atendidosHoy === 1 ? '' : 's'}`);
    const porAtender = this.turnosHoyTotal - this.atendidosHoy;
    partes.push(`${porAtender} por atender`);
    if (this.pendientesHoy > 0) partes.push(`${this.pendientesHoy} sin confirmar`);
    return `${turnos}: ${partes.join(', ')}.`;
  }

  private actualizarRutaRaiz(): void {
    this.menuAbierto = false;
    this.esRutaRaiz = this.router.url === '/dashboard';
  }

  cargarEstadisticas() {
    this.cargando = true;
    forkJoin({
      profesionales: this.profesionalService.obtenerTodos(),
      // Solo los de hoy: antes bajaba la agenda histórica entera para contar un día.
      turnos: this.turnoService.obtenerDeHoy()
    }).subscribe({
      next: ({ profesionales, turnos }) => {
        this.resolverProfesionalDelUsuario(profesionales);

        const ahora = new Date();
        this.hoyTexto = this.formatearFechaLarga(ahora);

        let turnosHoy = turnos.filter(t => this.esMismoDia(new Date(t.fechaHora), ahora));

        // Un médico ve su propia jornada, no la de toda la clínica.
        if (this.rolUsuario === 'Medico' && this.profesionalIdUsuario) {
          turnosHoy = turnosHoy.filter(t => t.profesionalId === this.profesionalIdUsuario);
        }

        const vigentes = turnosHoy.filter(t => t.estado !== 'Cancelado');
        const confirmados = vigentes.filter(t => t.confirmado).length;
        const atendidos = turnosHoy.filter(t => t.estado === 'Atendido').length;
        const cancelados = turnosHoy.filter(t => t.estado === 'Cancelado').length;
        const pendientes = vigentes.filter(t => !t.confirmado).length;

        this.turnosHoyTotal = vigentes.length;
        this.pendientesHoy = pendientes;
        this.atendidosHoy = atendidos;

        if (this.esMedico) {
          // La médica ve SU jornada clínica, no la gestión de la agenda (03/12).
          const enSala = vigentes.filter(t => t.estado === 'En Espera').length;
          const porAtender = vigentes.filter(t => !['Atendido', 'Ausente'].includes(t.estado)).length;
          this.indicadores = [
            { etiqueta: 'Mis turnos de hoy', valor: vigentes.length, tono: 'neutro', detalle: '' },
            { etiqueta: 'En sala ahora', valor: enSala, tono: 'warning', detalle: enSala ? 'Te están esperando' : 'Nadie esperando' },
            { etiqueta: 'Por atender', valor: porAtender, tono: 'primary', detalle: '' },
            { etiqueta: 'Ya atendidos', valor: atendidos, tono: 'success', detalle: this.porcentaje(atendidos, vigentes.length) }
          ];
          this.proximos = vigentes
            .filter(t => !['Atendido', 'Ausente'].includes(t.estado))
            .sort((a, b) => +new Date(a.fechaHora) - +new Date(b.fechaHora))
            .slice(0, 6)
            .map(t => ({
              id: t.id,
              hora: this.formatearHora(new Date(t.fechaHora)),
              paciente: t.pacienteNombre,
              profesional: t.obraSocialNombre,
              estado: t.estado === 'En Espera' ? 'En sala' : t.estado === 'En Atencion' ? 'En consulta' : 'Todavía no llegó',
              clase: t.estado === 'En Espera' ? 'estado-pendiente' : t.estado === 'En Atencion' ? 'estado-confirmado' : 'estado-atendido',
              atendible: t.estado === 'En Espera' || t.estado === 'En Atencion'
            }));
          this.cargaHoy = [];
          this.cargando = false;
          return;
        }

        this.indicadores = [
          { etiqueta: 'Turnos de hoy', valor: vigentes.length, tono: 'neutro',
            detalle: cancelados > 0 ? cancelados + ' cancelado' + (cancelados === 1 ? '' : 's') : '' },
          { etiqueta: 'Confirmados', valor: confirmados, tono: 'primary',
            detalle: this.porcentaje(confirmados, vigentes.length) },
          { etiqueta: 'Sin confirmar', valor: pendientes, tono: 'warning',
            detalle: this.porcentaje(pendientes, vigentes.length) },
          { etiqueta: 'Ya atendidos', valor: atendidos, tono: 'success',
            detalle: this.porcentaje(atendidos, vigentes.length) }
        ];

        this.proximos = vigentes
          .filter(t => new Date(t.fechaHora).getTime() >= ahora.getTime())
          .sort((a, b) => new Date(a.fechaHora).getTime() - new Date(b.fechaHora).getTime())
          .slice(0, 6)
          .map(t => ({
            hora: this.formatearHora(new Date(t.fechaHora)),
            paciente: t.pacienteNombre,
            profesional: t.profesionalNombre,
            estado: t.estado === 'Atendido' ? 'Atendido' : (t.confirmado ? 'Confirmado' : 'Sin confirmar'),
            clase: t.estado === 'Atendido' ? 'estado-atendido'
                 : (t.confirmado ? 'estado-confirmado' : 'estado-pendiente')
          }));

        this.cargaHoy = this.calcularCarga(vigentes);
        this.cargando = false;
      },
      // El ErrorInterceptor global ya notifica: un toast propio acá duplicaba el aviso.
      error: (err) => {
        console.error('Error cargando el panel', err);
        this.cargando = false;
      }
    });
  }

  private resolverProfesionalDelUsuario(profesionales: { id: number; email: string }[]) {
    if (this.rolUsuario !== 'Medico' || !this.emailUsuario) return;
    const doc = profesionales.find(
      p => (p.email || '').toLowerCase() === this.emailUsuario.toLowerCase());
    this.profesionalIdUsuario = doc ? doc.id : null;
  }

  /** Carga de la jornada por profesional, de mayor a menor. */
  private calcularCarga(turnos: { profesionalNombre: string }[]): CargaProfesional[] {
    const conteo: { [nombre: string]: number } = {};
    turnos.forEach(t => conteo[t.profesionalNombre] = (conteo[t.profesionalNombre] || 0) + 1);
    const max = Math.max(...Object.values(conteo), 1);
    return Object.keys(conteo)
      .map(nombre => ({
        nombre,
        cantidad: conteo[nombre],
        porcentaje: Math.round((conteo[nombre] / max) * 100)
      }))
      .sort((a, b) => b.cantidad - a.cantidad)
      .slice(0, 6);
  }

  private porcentaje(parte: number, total: number): string {
    return total > 0 ? Math.round((parte / total) * 100) + '% del día' : '';
  }

  private esMismoDia(a: Date, b: Date): boolean {
    return a.getDate() === b.getDate()
        && a.getMonth() === b.getMonth()
        && a.getFullYear() === b.getFullYear();
  }

  private formatearHora(d: Date): string {
    const dd = (n: number) => n < 10 ? '0' + n : '' + n;
    return dd(d.getHours()) + ':' + dd(d.getMinutes());
  }

  private formatearFechaLarga(d: Date): string {
    const dias = ['domingo', 'lunes', 'martes', 'miércoles', 'jueves', 'viernes', 'sábado'];
    const meses = ['enero', 'febrero', 'marzo', 'abril', 'mayo', 'junio',
                   'julio', 'agosto', 'septiembre', 'octubre', 'noviembre', 'diciembre'];
    const texto = dias[d.getDay()] + ' ' + d.getDate() + ' de ' + meses[d.getMonth()];
    // Sólo la inicial en mayúscula. Dejárselo a text-transform: capitalize
    // producía "Miércoles 26 De Agosto", con la preposición en mayúscula.
    return texto.charAt(0).toUpperCase() + texto.slice(1);
  }

  logout() {
    localStorage.removeItem('token');
    this.router.navigate(['/login']);
  }
}

export interface Indicador {
  etiqueta: string;
  valor: number;
  /** Valor ya formateado (por ejemplo, un importe); si falta se muestra `valor`. */
  texto?: string;
  detalle?: string;
  tono: 'neutro' | 'primary' | 'warning' | 'success' | 'danger';
}

export interface CargaProfesional {
  nombre: string;
  cantidad: number;
  porcentaje: number;
}

export interface TurnoProximo {
  id?: number;
  /** La médica puede abrir la atención desde el inicio (paciente en sala o en consulta). */
  atendible?: boolean;
  hora: string;
  paciente: string;
  profesional: string;
  estado: string;
  clase: string;
}

/** Una fila de las listas del inicio de Facturación. */
interface FilaCobro {
  fecha: string;
  paciente: string;
  detalle: string;
  importe?: string;
}
